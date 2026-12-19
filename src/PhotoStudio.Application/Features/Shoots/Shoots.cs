using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Application.Features.Messaging;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;
using ValidationException = PhotoStudio.Application.Common.Exceptions.ValidationException;

namespace PhotoStudio.Application.Features.Shoots;

public record ShootTeamDto(int Id, int EmployeeId, string Name, string Job, decimal Fee, bool FeeAdded);

public record ShootDto(int Id, string Title, string? CustomerId, string CustomerName, string MobileNumber, int? InquiryId,
    DateOnly Date, DateOnly EndDate, TimeOnly? StartTime, string? Location, string? Note, WorkStage Stage, DateOnly? DeliveredOn,
    bool IsCancelled, List<ShootTeamDto> Team)
{
    public static readonly Expression<Func<Shoot, ShootDto>> Projection = s => new ShootDto(
        s.Id, s.Title, s.CustomerId, s.CustomerName, s.MobileNumber, s.InquiryId, s.Date, s.EndDate, s.StartTime, s.Location, s.Note,
        s.Stage, s.DeliveredOn, s.IsCancelled,
        s.Assignments.OrderBy(a => a.Id).Select(a => new ShootTeamDto(a.Id, a.EmployeeId, a.Employee.FullName, a.Job, a.Fee, a.FeeAdded)).ToList());
}

/// <param name="Busy">Why the employee is not free on these dates; null when free.</param>
public record EmployeeOptionDto(int Id, string Name, string? Busy);

public record ShootDetailsDto(ShootDto Shoot, List<ShootDto> Clashes, List<EmployeeOptionDto> Employees);

internal static class ShootRules
{
    public static IQueryable<Shoot> Overlapping(this IQueryable<Shoot> q, DateOnly from, DateOnly to, int exceptId) =>
        q.Where(s => !s.IsCancelled && s.Id != exceptId && s.Date <= to && s.EndDate >= from);

    /// <summary>Only the admin sees other people's fees.</summary>
    public static ShootDto WithoutFees(this ShootDto s, int? keepEmployeeId = null) =>
        s with { Team = s.Team.Select(t => t.EmployeeId == keepEmployeeId ? t : t with { Fee = 0 }).ToList() };

    /// <summary>Once the shoot is done the fees go to the salary accounts, each only once.</summary>
    public static void AddFees(IApplicationDbContext db, Shoot shoot)
    {
        if (shoot.IsCancelled || shoot.Stage < WorkStage.Editing) return;
        foreach (var a in shoot.Assignments.Where(a => a.Fee > 0 && !a.FeeAdded))
        {
            a.FeeAdded = true;
            db.EmployeeTransactions.Add(new EmployeeTransaction
            {
                EmployeeId = a.EmployeeId, Date = StudioClock.Today, Type = TransactionType.ShootFee, Amount = a.Fee,
                Note = $"{shoot.Title} – {shoot.Date:dd MMM yyyy}"
            });
        }
    }

    public static async Task<string?> BusyAsync(IApplicationDbContext db, int employeeId, Shoot shoot, CancellationToken ct)
    {
        var other = await db.Shoots.Overlapping(shoot.Date, shoot.EndDate, shoot.Id).Where(s => s.Assignments.Any(a => a.EmployeeId == employeeId))
            .Select(s => s.Title).FirstOrDefaultAsync(ct);
        if (other != null) return $"on \"{other}\"";
        var leave = await db.LeaveRequests.AnyAsync(l => l.EmployeeId == employeeId && l.Status == LeaveStatus.Approved
            && l.FromDate <= shoot.EndDate && l.ToDate >= shoot.Date, ct);
        return leave ? "on leave" : null;
    }
}

// ───────────── Queries ─────────────

public record GetShootsQuery(DateOnly From, DateOnly To) : IRequest<List<ShootDto>>;

public class GetShootsQueryHandler(IApplicationDbContext db) : IRequestHandler<GetShootsQuery, List<ShootDto>>
{
    public async Task<List<ShootDto>> Handle(GetShootsQuery r, CancellationToken ct) =>
        (await db.Shoots.AsNoTracking().Where(s => s.Date <= r.To && s.EndDate >= r.From)
            .OrderBy(s => s.Date).ThenBy(s => s.StartTime).Select(ShootDto.Projection).ToListAsync(ct)).Select(s => s.WithoutFees()).ToList();
}

public record GetShootQuery(int Id) : IRequest<ShootDetailsDto>;

public class GetShootQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetShootQuery, ShootDetailsDto>
{
    public async Task<ShootDetailsDto> Handle(GetShootQuery r, CancellationToken ct)
    {
        var entity = await db.Shoots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == r.Id, ct) ?? throw new NotFoundException(nameof(Shoot), r.Id);
        var shoot = await db.Shoots.AsNoTracking().Where(s => s.Id == r.Id).Select(ShootDto.Projection).FirstAsync(ct);
        var clashes = entity.IsCancelled ? [] : await db.Shoots.AsNoTracking().Overlapping(entity.Date, entity.EndDate, r.Id).Select(ShootDto.Projection).ToListAsync(ct);

        var team = shoot.Team.Select(t => t.EmployeeId).ToList();
        var options = new List<EmployeeOptionDto>();
        foreach (var e in await db.Employees.AsNoTracking().Where(e => e.IsActive && !team.Contains(e.Id)).OrderBy(e => e.FullName).ToListAsync(ct))
            options.Add(new EmployeeOptionDto(e.Id, e.FullName, await ShootRules.BusyAsync(db, e.Id, entity, ct)));

        return new ShootDetailsDto(user.IsAdmin ? shoot : shoot.WithoutFees(), clashes, options);
    }
}

/// <summary>Shoots of the signed-in employee, upcoming first.</summary>
public record GetMyShootsQuery : IRequest<List<ShootDto>>;

public class GetMyShootsQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyShootsQuery, List<ShootDto>>
{
    public async Task<List<ShootDto>> Handle(GetMyShootsQuery r, CancellationToken ct)
    {
        var e = await db.CurrentEmployeeAsync(user, ct);
        var since = StudioClock.Today.AddMonths(-3);
        return (await db.Shoots.AsNoTracking().Where(s => !s.IsCancelled && s.EndDate >= since && s.Assignments.Any(a => a.EmployeeId == e.Id))
            .OrderByDescending(s => s.Date).Select(ShootDto.Projection).ToListAsync(ct)).Select(s => s.WithoutFees(e.Id)).ToList();
    }
}

/// <param name="GalleryToken">Link of the ready photo gallery, when there is one.</param>
public record MyWorkDto(string Title, DateOnly Date, string? Location, WorkStage Stage, string? GalleryToken);

/// <summary>Progress of the signed-in customer's bookings.</summary>
public record GetMyWorkQuery : IRequest<List<MyWorkDto>>;

public class GetMyWorkQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyWorkQuery, List<MyWorkDto>>
{
    public async Task<List<MyWorkDto>> Handle(GetMyWorkQuery r, CancellationToken ct)
    {
        var userId = user.UserId ?? throw new ForbiddenAccessException();
        var today = StudioClock.Today;
        return await db.Shoots.AsNoTracking().Where(s => s.CustomerId == userId && !s.IsCancelled).OrderByDescending(s => s.Date)
            .Select(s => new MyWorkDto(s.Title, s.Date, s.Location, s.Stage,
                db.ClientGalleries.Where(g => g.ShootId == s.Id && g.IsActive && (g.ExpiresOn == null || g.ExpiresOn >= today)).Select(g => g.Token).FirstOrDefault()))
            .ToListAsync(ct);
    }
}

// ───────────── Commands ─────────────

/// <param name="AllowClash">Save even though another shoot is on the same date.</param>
public record SaveShootCommand(int? Id, string Title, string? CustomerId, string CustomerName, string MobileNumber, int? InquiryId,
    DateOnly Date, DateOnly? EndDate, TimeOnly? StartTime, string? Location, string? Note, bool AllowClash) : IRequest<Result<int>>;

public class SaveShootCommandValidator : AbstractValidator<SaveShootCommand>
{
    public SaveShootCommandValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.Date).GreaterThan(new DateOnly(2000, 1, 1)).WithMessage("Please choose the date.");
        RuleFor(x => x.EndDate).Must((x, end) => end == null || (end >= x.Date && end.Value.DayNumber - x.Date.DayNumber <= 31))
            .WithMessage("The last day must be within 31 days after the first day.");
        RuleFor(x => x.Location).MaximumLength(200);
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

public class SaveShootCommandHandler(IApplicationDbContext db, IIdentityService identity, IOptions<StudioSettings> studio) : IRequestHandler<SaveShootCommand, Result<int>>
{
    public async Task<Result<int>> Handle(SaveShootCommand r, CancellationToken ct)
    {
        var end = r.EndDate ?? r.Date;
        var clash = r.AllowClash ? null : await db.Shoots.Overlapping(r.Date, end, r.Id ?? 0).Select(s => s.Title + " (" + s.CustomerName + ")").FirstOrDefaultAsync(ct);
        if (clash != null) return Result<int>.Failure($"⚠ Already booked on this date: {clash}. Tick \"Book anyway\" to continue.");

        var isNew = r.Id is null;
        var shoot = isNew ? db.Shoots.Add(new Shoot { InquiryId = r.InquiryId }).Entity
            : await db.Shoots.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Shoot), r.Id!);

        var customerId = string.IsNullOrWhiteSpace(r.CustomerId) ? null : r.CustomerId;
        if (customerId != null && customerId != shoot.CustomerId && await identity.GetUserAsync(customerId) is null)
            return Result<int>.Failure("The selected customer account was not found.");

        if (!isNew && shoot.Date != r.Date) await CancelShootCommandHandler.CancelRemindersAsync(db, shoot.Id, ct);

        shoot.Title = r.Title.Trim();
        shoot.CustomerId = customerId;
        shoot.CustomerName = r.CustomerName.Trim();
        shoot.MobileNumber = r.MobileNumber.Trim();
        shoot.Date = r.Date;
        shoot.EndDate = end;
        shoot.StartTime = r.StartTime;
        shoot.Location = string.IsNullOrWhiteSpace(r.Location) ? null : r.Location.Trim();
        shoot.Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();

        if (isNew && r.InquiryId != null && await db.Inquiries.FindAsync([r.InquiryId], ct) is { Status: InquiryStatus.New or InquiryStatus.Contacted } inquiry)
            inquiry.Status = InquiryStatus.Confirmed;
        await db.SaveChangesAsync(ct);

        if (isNew && end >= StudioClock.Today)
        {
            db.OutgoingMessages.Add(MessageFactory.Booking(shoot, studio.Value.Name));
            await db.SaveChangesAsync(ct);
        }
        return Result<int>.Success(shoot.Id);
    }
}

public record SetShootStageCommand(int Id, WorkStage Stage) : IRequest;

public class SetShootStageCommandValidator : AbstractValidator<SetShootStageCommand>
{
    public SetShootStageCommandValidator() => RuleFor(x => x.Stage).IsInEnum();
}

public class SetShootStageCommandHandler(IApplicationDbContext db) : IRequestHandler<SetShootStageCommand>
{
    public async Task Handle(SetShootStageCommand r, CancellationToken ct)
    {
        var shoot = await db.Shoots.Include(s => s.Assignments).FirstOrDefaultAsync(s => s.Id == r.Id, ct) ?? throw new NotFoundException(nameof(Shoot), r.Id);
        if (shoot.IsCancelled) throw new ValidationException(nameof(r.Stage), "This booking is cancelled.");

        shoot.DeliveredOn = r.Stage != WorkStage.Delivered ? null : shoot.Stage == WorkStage.Delivered ? shoot.DeliveredOn : StudioClock.Today;
        shoot.Stage = r.Stage;
        ShootRules.AddFees(db, shoot);
        await db.SaveChangesAsync(ct);
    }
}

public record CancelShootCommand(int Id, bool Cancel) : IRequest;

public class CancelShootCommandHandler(IApplicationDbContext db) : IRequestHandler<CancelShootCommand>
{
    public async Task Handle(CancelShootCommand r, CancellationToken ct)
    {
        var shoot = await db.Shoots.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Shoot), r.Id);
        shoot.IsCancelled = r.Cancel;
        if (r.Cancel)
        {
            await CancelRemindersAsync(db, shoot.Id, ct);
            var key = $"booking:{shoot.Id}";
            foreach (var m in await db.OutgoingMessages.Where(m => m.Key == key && m.Status == MessageStatus.Pending).ToListAsync(ct)) m.Status = MessageStatus.Cancelled;
        }
        await db.SaveChangesAsync(ct);
    }

    internal static async Task CancelRemindersAsync(IApplicationDbContext db, int shootId, CancellationToken ct)
    {
        var prefix = MessageFactory.ShootReminderPrefix(shootId);
        foreach (var m in await db.OutgoingMessages.Where(m => m.Key.StartsWith(prefix) && m.Status == MessageStatus.Pending).ToListAsync(ct))
            m.Status = MessageStatus.Cancelled;
    }
}

public record AssignEmployeeCommand(int ShootId, int EmployeeId, string Job, decimal Fee, bool AllowBusy) : IRequest<Result>;

public class AssignEmployeeCommandValidator : AbstractValidator<AssignEmployeeCommand>
{
    public AssignEmployeeCommandValidator()
    {
        RuleFor(x => x.Job).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Fee).InclusiveBetween(0, 10_000_000).WithMessage("Enter a valid fee.");
    }
}

public class AssignEmployeeCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<AssignEmployeeCommand, Result>
{
    public async Task<Result> Handle(AssignEmployeeCommand r, CancellationToken ct)
    {
        var shoot = await db.Shoots.Include(s => s.Assignments).FirstOrDefaultAsync(s => s.Id == r.ShootId, ct) ?? throw new NotFoundException(nameof(Shoot), r.ShootId);
        var employee = await db.Employees.FirstOrDefaultAsync(e => e.Id == r.EmployeeId && e.IsActive, ct);
        if (employee is null) return Result.Failure("Please choose an employee.");
        if (shoot.Assignments.Any(a => a.EmployeeId == r.EmployeeId)) return Result.Failure($"{employee.FullName} is already in this team.");

        var busy = await ShootRules.BusyAsync(db, r.EmployeeId, shoot, ct);
        if (busy != null && !r.AllowBusy) return Result.Failure($"{employee.FullName} is {busy} on this date. Tick \"Assign even if busy\" to continue.");

        shoot.Assignments.Add(new ShootAssignment { EmployeeId = r.EmployeeId, Job = r.Job.Trim(), Fee = user.IsAdmin ? Math.Round(r.Fee, 2) : 0 });
        ShootRules.AddFees(db, shoot);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Sets the fee of a team member (admin only) before it is added to the salary.</summary>
public record SetAssignmentFeeCommand(int Id, decimal Fee) : IRequest<Result<int>>;

public class SetAssignmentFeeCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<SetAssignmentFeeCommand, Result<int>>
{
    public async Task<Result<int>> Handle(SetAssignmentFeeCommand r, CancellationToken ct)
    {
        if (!user.IsAdmin) throw new ForbiddenAccessException();
        var a = await db.ShootAssignments.Include(x => x.Shoot).ThenInclude(s => s.Assignments).FirstOrDefaultAsync(x => x.Id == r.Id, ct)
            ?? throw new NotFoundException(nameof(ShootAssignment), r.Id);
        if (r.Fee is < 0 or > 10_000_000) throw new ValidationException(nameof(r.Fee), "Enter a valid fee.");
        if (a.FeeAdded) throw new ValidationException(nameof(r.Fee), "This fee is already in the salary account.");

        a.Fee = Math.Round(r.Fee, 2);
        ShootRules.AddFees(db, a.Shoot);
        await db.SaveChangesAsync(ct);
        return Result<int>.Success(a.ShootId);
    }
}

/// <summary>Removes an employee from a shoot and returns the shoot id.</summary>
public record UnassignEmployeeCommand(int Id) : IRequest<int>;

public class UnassignEmployeeCommandHandler(IApplicationDbContext db) : IRequestHandler<UnassignEmployeeCommand, int>
{
    public async Task<int> Handle(UnassignEmployeeCommand r, CancellationToken ct)
    {
        var a = await db.ShootAssignments.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(ShootAssignment), r.Id);
        if (a.FeeAdded) throw new ValidationException(nameof(r.Id), "The fee is already in the salary account, so this person cannot be removed.");
        db.ShootAssignments.Remove(a);
        await db.SaveChangesAsync(ct);
        return a.ShootId;
    }
}
