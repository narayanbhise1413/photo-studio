using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Application.Features.Leaves;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.Attendances;

public record AttendanceDto(int Id, int EmployeeId, string EmployeeCode, string EmployeeName, string? DepartmentName,
    DateOnly Date, DateTime CheckInAt, DateTime? CheckOutAt, string? Note, bool IsLate,
    AttendanceStatus Status, string? AdminRemark, DateTime? ReviewedAt,
    double? Latitude, double? Longitude, int? DistanceMeters, bool AtShoot, bool HasSelfie)
{
    public TimeSpan? Worked => CheckOutAt - CheckInAt;

    public static readonly Expression<Func<Attendance, AttendanceDto>> Projection = a => new AttendanceDto(
        a.Id, a.EmployeeId, a.Employee.EmployeeCode, a.Employee.FullName,
        a.Employee.Department != null ? a.Employee.Department.Name : null,
        a.Date, a.CheckInAt, a.CheckOutAt, a.Note, a.IsLate, a.Status, a.AdminRemark, a.ReviewedAt,
        a.Latitude, a.Longitude, a.DistanceMeters, a.AtShoot, a.SelfieKey != null);
}

/// <summary>What a single day looks like for one employee (calendar colours and report columns).</summary>
public enum DayKind
{
    Present,
    Late,
    Pending,
    Rejected,
    Leave,
    Absent,
    NotMarked,
    WeeklyOff,
    Upcoming,
    NotJoined
}

public record CalendarDayDto(DateOnly Date, DayKind Kind, AttendanceDto? Attendance, LeaveType? LeaveType);

public record MonthSummaryDto(int WorkingDays, int Present, int Late, int Pending, int Leave, int Absent, double Hours)
{
    public int AttendancePercent => WorkingDays == 0 ? 0 : (int)Math.Round(100.0 * Present / WorkingDays);
}

public record CalendarDto(int Year, int Month, List<CalendarDayDto> Days, MonthSummaryDto Summary);

public static class AttendanceRules
{
    /// <summary>Minutes after shift start before a check-in counts as late.</summary>
    public const int GraceMinutes = 15;

    public static bool IsWeeklyOff(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday;

    public static DayKind Resolve(DateOnly date, DateOnly today, DateOnly joiningDate, AttendanceDto? attendance, bool onLeave)
    {
        if (attendance != null)
            return attendance.Status switch
            {
                AttendanceStatus.Approved => attendance.IsLate ? DayKind.Late : DayKind.Present,
                AttendanceStatus.Rejected => DayKind.Rejected,
                _ => DayKind.Pending
            };
        if (onLeave) return DayKind.Leave;
        if (date > today) return DayKind.Upcoming;
        if (date < joiningDate) return DayKind.NotJoined;
        if (IsWeeklyOff(date)) return DayKind.WeeklyOff;
        return date == today ? DayKind.NotMarked : DayKind.Absent;
    }

    /// <summary>Builds every day of a month for one employee from their attendance and approved leaves.</summary>
    public static List<CalendarDayDto> BuildMonth(int year, int month, DateOnly joiningDate, IEnumerable<AttendanceDto> attendance, IEnumerable<LeaveDto> approvedLeaves)
    {
        var today = StudioClock.Today;
        var byDate = attendance.GroupBy(a => a.Date).ToDictionary(g => g.Key, g => g.First());
        var leaves = approvedLeaves.ToList();

        return Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(d =>
        {
            var date = new DateOnly(year, month, d);
            var leave = leaves.FirstOrDefault(l => l.FromDate <= date && date <= l.ToDate);
            var att = byDate.GetValueOrDefault(date);
            return new CalendarDayDto(date, Resolve(date, today, joiningDate, att, leave != null), att, leave?.Type);
        }).ToList();
    }

    /// <summary>Totals for the month so far – future days (e.g. planned leave) are not counted.</summary>
    public static MonthSummaryDto Summarise(IReadOnlyCollection<CalendarDayDto> days)
    {
        var today = StudioClock.Today;
        days = days.Where(d => d.Date <= today).ToList();
        int Count(params DayKind[] kinds) => days.Count(d => kinds.Contains(d.Kind));
        var present = Count(DayKind.Present, DayKind.Late);
        var hours = days.Where(d => d.Kind is DayKind.Present or DayKind.Late && d.Attendance?.Worked != null)
            .Sum(d => d.Attendance!.Worked!.Value.TotalHours);

        return new MonthSummaryDto(
            WorkingDays: present + Count(DayKind.Pending, DayKind.Rejected, DayKind.Leave, DayKind.Absent),
            Present: present,
            Late: Count(DayKind.Late),
            Pending: Count(DayKind.Pending),
            Leave: Count(DayKind.Leave),
            Absent: Count(DayKind.Absent, DayKind.Rejected),
            Hours: Math.Round(hours, 1));
    }

    internal static (DateOnly From, DateOnly To) MonthRange(int year, int month) =>
        (new DateOnly(year, month, 1), new DateOnly(year, month, DateTime.DaysInMonth(year, month)));

    internal static IQueryable<LeaveRequest> ApprovedOverlapping(this IQueryable<LeaveRequest> q, DateOnly from, DateOnly to) =>
        q.Where(l => l.Status == LeaveStatus.Approved && l.FromDate <= to && l.ToDate >= from);
}

// ───────────── Employee: check in / out ─────────────

/// <param name="Accuracy">GPS accuracy in meters, as reported by the phone.</param>
public record CheckInCommand(string? Note, double? Latitude = null, double? Longitude = null, double? Accuracy = null, FileUpload? Selfie = null) : IRequest<Result>;

public class CheckInCommandValidator : AbstractValidator<CheckInCommand>
{
    public CheckInCommandValidator() => RuleFor(x => x.Note).MaximumLength(300);
}

public class CheckInCommandHandler(IApplicationDbContext db, ICurrentUserService user, IPrivateFileStore files) : IRequestHandler<CheckInCommand, Result>
{
    public async Task<Result> Handle(CheckInCommand r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);
        var now = StudioClock.Now;
        var today = DateOnly.FromDateTime(now);

        if (await db.Attendances.AnyAsync(a => a.EmployeeId == employee.Id && a.Date == today, ct))
            return Result.Failure("You have already checked in today.");

        var rules = await db.AttendanceSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AttendanceSetting();
        if (rules.RequireSelfie && r.Selfie is null) return Result.Failure("Please take a selfie to check in.");

        var located = r.Latitude is >= -90 and <= 90 && r.Longitude is >= -180 and <= 180;
        if (rules.RequireLocation && !located) return Result.Failure("Please allow location access to check in.");

        int? distance = located && rules.Latitude is { } lat && rules.Longitude is { } lng
            ? (int)Geo.Distance(lat, lng, r.Latitude!.Value, r.Longitude!.Value) : null;
        // Phones are often a few meters off indoors, so up to 100 m of reported inaccuracy is forgiven.
        var away = distance - Math.Clamp(r.Accuracy ?? 0, 0, 100) > rules.RadiusMeters;
        var atShoot = away && await db.ShootAssignments.AnyAsync(a => a.EmployeeId == employee.Id && !a.Shoot.IsCancelled
            && a.Shoot.Date <= today && a.Shoot.EndDate >= today, ct);
        if (rules.RequireLocation && away && !atShoot)
            return Result.Failure($"You are {distance} m away from the studio. Please check in at the studio.");

        db.Attendances.Add(new Attendance
        {
            Latitude = located ? r.Latitude : null,
            Longitude = located ? r.Longitude : null,
            DistanceMeters = distance,
            AtShoot = atShoot,
            SelfieKey = r.Selfie is null ? null : await files.SaveImageAsync(r.Selfie, "selfies", ct),
            EmployeeId = employee.Id,
            Date = today,
            CheckInAt = DateTime.UtcNow,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            IsLate = TimeOnly.FromDateTime(now) > employee.ShiftStart.AddMinutes(AttendanceRules.GraceMinutes)
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public record CheckOutCommand : IRequest<Result>;

public class CheckOutCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<CheckOutCommand, Result>
{
    public async Task<Result> Handle(CheckOutCommand r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);
        var today = StudioClock.Today;
        var attendance = await db.Attendances.FirstOrDefaultAsync(a => a.EmployeeId == employee.Id && a.Date == today, ct);

        if (attendance is null) return Result.Failure("Please check in first.");
        if (attendance.CheckOutAt != null) return Result.Failure("You have already checked out today.");

        attendance.CheckOutAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ───────────── Employee: dashboard, history, calendar ─────────────

public record EmployeeDashboardDto(EmployeeDto Employee, AttendanceDto? Today, LeaveType? OnLeaveToday, MonthSummaryDto Month,
    List<AttendanceDto> Recent, int PendingLeaves, LeaveDto? NextLeave);

public record GetEmployeeDashboardQuery : IRequest<EmployeeDashboardDto>;

public class GetEmployeeDashboardQueryHandler(IApplicationDbContext db, ISender mediator) : IRequestHandler<GetEmployeeDashboardQuery, EmployeeDashboardDto>
{
    public async Task<EmployeeDashboardDto> Handle(GetEmployeeDashboardQuery r, CancellationToken ct)
    {
        var employee = await mediator.Send(new GetMyEmployeeProfileQuery(), ct);
        var today = StudioClock.Today;
        var calendar = await mediator.Send(new GetMyCalendarQuery(today.Year, today.Month), ct);

        var recent = await db.Attendances.AsNoTracking().Where(a => a.EmployeeId == employee.Id)
            .OrderByDescending(a => a.Date).Take(5).Select(AttendanceDto.Projection).ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == employee.Id && l.ToDate >= today && (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved))
            .OrderBy(l => l.FromDate).Select(LeaveDto.Projection).ToListAsync(ct);

        var todayLeave = leaves.FirstOrDefault(l => l.Status == LeaveStatus.Approved && l.FromDate <= today);
        return new EmployeeDashboardDto(
            employee,
            recent.FirstOrDefault(a => a.Date == today),
            todayLeave?.Type,
            calendar.Summary,
            recent,
            leaves.Count(l => l.Status == LeaveStatus.Pending),
            leaves.FirstOrDefault(l => l.Status == LeaveStatus.Approved && l.FromDate > today));
    }
}

public record GetMyAttendanceQuery(int Year, int Month) : IRequest<List<AttendanceDto>>;

public class GetMyAttendanceQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyAttendanceQuery, List<AttendanceDto>>
{
    public async Task<List<AttendanceDto>> Handle(GetMyAttendanceQuery r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);
        var (from, to) = AttendanceRules.MonthRange(r.Year, r.Month);
        return await db.Attendances.AsNoTracking()
            .Where(a => a.EmployeeId == employee.Id && a.Date >= from && a.Date <= to)
            .OrderByDescending(a => a.Date).Select(AttendanceDto.Projection).ToListAsync(ct);
    }
}

public record GetMyCalendarQuery(int Year, int Month) : IRequest<CalendarDto>;

public class GetMyCalendarQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyCalendarQuery, CalendarDto>
{
    public async Task<CalendarDto> Handle(GetMyCalendarQuery r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);
        var (from, to) = AttendanceRules.MonthRange(r.Year, r.Month);

        var attendance = await db.Attendances.AsNoTracking()
            .Where(a => a.EmployeeId == employee.Id && a.Date >= from && a.Date <= to).Select(AttendanceDto.Projection).ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking().Where(l => l.EmployeeId == employee.Id)
            .ApprovedOverlapping(from, to).Select(LeaveDto.Projection).ToListAsync(ct);

        var days = AttendanceRules.BuildMonth(r.Year, r.Month, employee.JoiningDate, attendance, leaves);
        return new CalendarDto(r.Year, r.Month, days, AttendanceRules.Summarise(days));
    }
}

// ───────────── Admin: approval ─────────────

public record GetAttendancesQuery(DateOnly? From = null, DateOnly? To = null, int? EmployeeId = null, AttendanceStatus? Status = null,
    int Page = 1, int PageSize = 20) : IRequest<PaginatedList<AttendanceDto>>;

public class GetAttendancesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetAttendancesQuery, PaginatedList<AttendanceDto>>
{
    public Task<PaginatedList<AttendanceDto>> Handle(GetAttendancesQuery r, CancellationToken ct)
    {
        var q = db.Attendances.AsNoTracking().AsQueryable();
        if (r.From.HasValue) q = q.Where(a => a.Date >= r.From);
        if (r.To.HasValue) q = q.Where(a => a.Date <= r.To);
        if (r.EmployeeId.HasValue) q = q.Where(a => a.EmployeeId == r.EmployeeId);
        if (r.Status.HasValue) q = q.Where(a => a.Status == r.Status);

        return PaginatedList<AttendanceDto>.CreateAsync(
            q.OrderByDescending(a => a.Date).ThenBy(a => a.Employee.FullName).Select(AttendanceDto.Projection), r.Page, r.PageSize, ct);
    }
}

public record ReviewAttendanceCommand(int Id, bool Approve, string? Remark) : IRequest;

public class ReviewAttendanceCommandValidator : AbstractValidator<ReviewAttendanceCommand>
{
    public ReviewAttendanceCommandValidator() => RuleFor(x => x.Remark).MaximumLength(300);
}

public class ReviewAttendanceCommandHandler(IApplicationDbContext db) : IRequestHandler<ReviewAttendanceCommand>
{
    public async Task Handle(ReviewAttendanceCommand r, CancellationToken ct)
    {
        var a = await db.Attendances.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Attendance), r.Id);
        a.Status = r.Approve ? AttendanceStatus.Approved : AttendanceStatus.Rejected;
        a.AdminRemark = string.IsNullOrWhiteSpace(r.Remark) ? null : r.Remark.Trim();
        a.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Approves many pending check-ins at once. Returns how many were approved.</summary>
public record ApproveAttendancesCommand(List<int> Ids) : IRequest<int>;

public class ApproveAttendancesCommandHandler(IApplicationDbContext db) : IRequestHandler<ApproveAttendancesCommand, int>
{
    public async Task<int> Handle(ApproveAttendancesCommand r, CancellationToken ct)
    {
        var items = await db.Attendances.Where(a => r.Ids.Contains(a.Id) && a.Status == AttendanceStatus.Pending).ToListAsync(ct);
        foreach (var a in items)
        {
            a.Status = AttendanceStatus.Approved;
            a.ReviewedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return items.Count;
    }
}

public record DeleteAttendanceCommand(int Id) : IRequest;

public class DeleteAttendanceCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteAttendanceCommand>
{
    public async Task Handle(DeleteAttendanceCommand r, CancellationToken ct)
    {
        var a = await db.Attendances.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Attendance), r.Id);
        db.Attendances.Remove(a);
        await db.SaveChangesAsync(ct);
    }
}

// ───────────── Admin: reports ─────────────

public record DailyReportRow(EmployeeDto Employee, DayKind Kind, AttendanceDto? Attendance, LeaveType? LeaveType);

public record DailyReportDto(DateOnly Date, List<DailyReportRow> Rows)
{
    public int Count(params DayKind[] kinds) => Rows.Count(r => kinds.Contains(r.Kind));
}

public record GetDailyReportQuery(DateOnly Date) : IRequest<DailyReportDto>;

public class GetDailyReportQueryHandler(IApplicationDbContext db) : IRequestHandler<GetDailyReportQuery, DailyReportDto>
{
    public async Task<DailyReportDto> Handle(GetDailyReportQuery r, CancellationToken ct)
    {
        var employees = await db.Employees.AsNoTracking().Where(e => e.IsActive && e.JoiningDate <= r.Date)
            .OrderBy(e => e.FullName).Select(EmployeeDto.Projection).ToListAsync(ct);
        var attendance = await db.Attendances.AsNoTracking().Where(a => a.Date == r.Date).Select(AttendanceDto.Projection).ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking().ApprovedOverlapping(r.Date, r.Date).Select(LeaveDto.Projection).ToListAsync(ct);

        var today = StudioClock.Today;
        var rows = employees.Select(e =>
        {
            var att = attendance.FirstOrDefault(a => a.EmployeeId == e.Id);
            var leave = leaves.FirstOrDefault(l => l.EmployeeId == e.Id);
            return new DailyReportRow(e, AttendanceRules.Resolve(r.Date, today, e.JoiningDate, att, leave != null), att, leave?.Type);
        }).ToList();

        return new DailyReportDto(r.Date, rows);
    }
}

public record MonthlyReportRow(EmployeeDto Employee, MonthSummaryDto Summary);

public record MonthlyReportDto(int Year, int Month, List<MonthlyReportRow> Rows);

public record GetMonthlyReportQuery(int Year, int Month) : IRequest<MonthlyReportDto>;

public class GetMonthlyReportQueryHandler(IApplicationDbContext db) : IRequestHandler<GetMonthlyReportQuery, MonthlyReportDto>
{
    public async Task<MonthlyReportDto> Handle(GetMonthlyReportQuery r, CancellationToken ct)
    {
        var (from, to) = AttendanceRules.MonthRange(r.Year, r.Month);
        var employees = await db.Employees.AsNoTracking().Where(e => e.IsActive && e.JoiningDate <= to)
            .OrderBy(e => e.FullName).Select(EmployeeDto.Projection).ToListAsync(ct);
        var attendance = await db.Attendances.AsNoTracking().Where(a => a.Date >= from && a.Date <= to).Select(AttendanceDto.Projection).ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking().ApprovedOverlapping(from, to).Select(LeaveDto.Projection).ToListAsync(ct);

        var rows = employees.Select(e =>
        {
            var days = AttendanceRules.BuildMonth(r.Year, r.Month, e.JoiningDate,
                attendance.Where(a => a.EmployeeId == e.Id), leaves.Where(l => l.EmployeeId == e.Id));
            return new MonthlyReportRow(e, AttendanceRules.Summarise(days));
        }).ToList();

        return new MonthlyReportDto(r.Year, r.Month, rows);
    }
}
