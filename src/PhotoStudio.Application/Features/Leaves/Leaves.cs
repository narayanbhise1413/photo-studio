using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Attendances;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.Leaves;

public record LeaveDto(int Id, int EmployeeId, string EmployeeCode, string EmployeeName, LeaveType Type,
    DateOnly FromDate, DateOnly ToDate, string Reason, LeaveStatus Status, string? AdminRemark, DateTime CreatedAt, DateTime? ReviewedAt)
{
    /// <summary>Leave days, not counting the weekly off.</summary>
    public int Days => Enumerable.Range(0, ToDate.DayNumber - FromDate.DayNumber + 1)
        .Count(i => !AttendanceRules.IsWeeklyOff(FromDate.AddDays(i)));

    public static readonly Expression<Func<LeaveRequest, LeaveDto>> Projection = l => new LeaveDto(
        l.Id, l.EmployeeId, l.Employee.EmployeeCode, l.Employee.FullName, l.Type, l.FromDate, l.ToDate, l.Reason,
        l.Status, l.AdminRemark, l.CreatedAt, l.ReviewedAt);
}

// ───────────── Employee ─────────────

public record ApplyLeaveCommand(LeaveType Type, DateOnly FromDate, DateOnly ToDate, string Reason) : IRequest<Result>;

public class ApplyLeaveCommandValidator : AbstractValidator<ApplyLeaveCommand>
{
    public ApplyLeaveCommandValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.FromDate).GreaterThanOrEqualTo(_ => StudioClock.Today.AddDays(-7))
            .WithMessage("Leave can be applied for at most 7 days in the past.");
        RuleFor(x => x.ToDate).GreaterThanOrEqualTo(x => x.FromDate).WithMessage("'To' date must be on or after the 'From' date.");
        RuleFor(x => x).Must(x => x.ToDate.DayNumber - x.FromDate.DayNumber < 60).OverridePropertyName(nameof(ApplyLeaveCommand.ToDate))
            .WithMessage("A single leave request can be at most 60 days.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class ApplyLeaveCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<ApplyLeaveCommand, Result>
{
    public async Task<Result> Handle(ApplyLeaveCommand r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);

        var overlaps = await db.LeaveRequests.AnyAsync(l => l.EmployeeId == employee.Id
            && (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Approved)
            && l.FromDate <= r.ToDate && l.ToDate >= r.FromDate, ct);
        if (overlaps) return Result.Failure("You already have a leave request for some of these dates.");

        db.LeaveRequests.Add(new LeaveRequest
        {
            EmployeeId = employee.Id,
            Type = r.Type,
            FromDate = r.FromDate,
            ToDate = r.ToDate,
            Reason = r.Reason.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public record GetMyLeavesQuery : IRequest<List<LeaveDto>>;

public class GetMyLeavesQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyLeavesQuery, List<LeaveDto>>
{
    public async Task<List<LeaveDto>> Handle(GetMyLeavesQuery r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);
        return await db.LeaveRequests.AsNoTracking().Where(l => l.EmployeeId == employee.Id)
            .OrderByDescending(l => l.FromDate).Select(LeaveDto.Projection).ToListAsync(ct);
    }
}

/// <summary>An employee can withdraw their own leave request while it is still pending.</summary>
public record CancelMyLeaveCommand(int Id) : IRequest<Result>;

public class CancelMyLeaveCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<CancelMyLeaveCommand, Result>
{
    public async Task<Result> Handle(CancelMyLeaveCommand r, CancellationToken ct)
    {
        var employee = await db.CurrentEmployeeAsync(user, ct);
        var leave = await db.LeaveRequests.FirstOrDefaultAsync(l => l.Id == r.Id && l.EmployeeId == employee.Id, ct)
            ?? throw new NotFoundException(nameof(LeaveRequest), r.Id);
        if (leave.Status != LeaveStatus.Pending) return Result.Failure("Only pending requests can be cancelled.");

        leave.Status = LeaveStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

// ───────────── Admin ─────────────

public record GetLeavesQuery(LeaveStatus? Status = null) : IRequest<List<LeaveDto>>;

public class GetLeavesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetLeavesQuery, List<LeaveDto>>
{
    public Task<List<LeaveDto>> Handle(GetLeavesQuery r, CancellationToken ct) =>
        db.LeaveRequests.AsNoTracking()
            .Where(l => r.Status == null || l.Status == r.Status)
            .OrderBy(l => l.Status != LeaveStatus.Pending).ThenByDescending(l => l.CreatedAt)
            .Take(300)
            .Select(LeaveDto.Projection)
            .ToListAsync(ct);
}

public record ReviewLeaveCommand(int Id, bool Approve, string? Remark) : IRequest;

public class ReviewLeaveCommandValidator : AbstractValidator<ReviewLeaveCommand>
{
    public ReviewLeaveCommandValidator() => RuleFor(x => x.Remark).MaximumLength(300);
}

public class ReviewLeaveCommandHandler(IApplicationDbContext db) : IRequestHandler<ReviewLeaveCommand>
{
    public async Task Handle(ReviewLeaveCommand r, CancellationToken ct)
    {
        var leave = await db.LeaveRequests.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(LeaveRequest), r.Id);
        leave.Status = r.Approve ? LeaveStatus.Approved : LeaveStatus.Rejected;
        leave.AdminRemark = string.IsNullOrWhiteSpace(r.Remark) ? null : r.Remark.Trim();
        leave.ReviewedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}

public record DeleteLeaveCommand(int Id) : IRequest;

public class DeleteLeaveCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteLeaveCommand>
{
    public async Task Handle(DeleteLeaveCommand r, CancellationToken ct)
    {
        var leave = await db.LeaveRequests.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(LeaveRequest), r.Id);
        db.LeaveRequests.Remove(leave);
        await db.SaveChangesAsync(ct);
    }
}
