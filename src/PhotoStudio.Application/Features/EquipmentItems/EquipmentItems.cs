using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.EquipmentItems;

public record LoanDto(int Id, string EquipmentName, string EmployeeName, DateTime IssuedAt, DateOnly? DueOn, DateTime? ReturnedAt, string? Note)
{
    public bool IsOverdue => ReturnedAt is null && DueOn < StudioClock.Today;
}

/// <param name="Loan">Who has it now; null when it is in the studio.</param>
public record EquipmentDto(int Id, string Name, string? Category, string? SerialNumber, bool IsActive, LoanDto? Loan);

public record EquipmentOverviewDto(List<EquipmentDto> Items, List<LoanDto> History, List<EmployeeDto> Employees);

public record GetEquipmentQuery : IRequest<EquipmentOverviewDto>;

public class GetEquipmentQueryHandler(IApplicationDbContext db) : IRequestHandler<GetEquipmentQuery, EquipmentOverviewDto>
{
    public async Task<EquipmentOverviewDto> Handle(GetEquipmentQuery r, CancellationToken ct)
    {
        var items = await db.Equipment.AsNoTracking().OrderByDescending(e => e.IsActive).ThenBy(e => e.Category).ThenBy(e => e.Name)
            .Select(e => new EquipmentDto(e.Id, e.Name, e.Category, e.SerialNumber, e.IsActive,
                e.Loans.Where(l => l.ReturnedAt == null).Select(l => new LoanDto(l.Id, e.Name, l.Employee.FullName, l.IssuedAt, l.DueOn, l.ReturnedAt, l.Note)).FirstOrDefault()))
            .ToListAsync(ct);
        var history = await db.EquipmentLoans.AsNoTracking().Where(l => l.ReturnedAt != null).OrderByDescending(l => l.ReturnedAt).Take(30)
            .Select(l => new LoanDto(l.Id, l.Equipment.Name, l.Employee.FullName, l.IssuedAt, l.DueOn, l.ReturnedAt, l.Note)).ToListAsync(ct);
        var employees = await db.Employees.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.FullName).Select(EmployeeDto.Projection).ToListAsync(ct);
        return new EquipmentOverviewDto(items, history, employees);
    }
}

/// <summary>Items the signed-in employee has now.</summary>
public record GetMyEquipmentQuery : IRequest<List<LoanDto>>;

public class GetMyEquipmentQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyEquipmentQuery, List<LoanDto>>
{
    public async Task<List<LoanDto>> Handle(GetMyEquipmentQuery r, CancellationToken ct)
    {
        var e = await db.CurrentEmployeeAsync(user, ct);
        return await db.EquipmentLoans.AsNoTracking().Where(l => l.EmployeeId == e.Id && l.ReturnedAt == null).OrderBy(l => l.IssuedAt)
            .Select(l => new LoanDto(l.Id, l.Equipment.Name, l.Employee.FullName, l.IssuedAt, l.DueOn, l.ReturnedAt, l.Note)).ToListAsync(ct);
    }
}

public record SaveEquipmentCommand(int? Id, string Name, string? Category, string? SerialNumber, bool IsActive) : IRequest;

public class SaveEquipmentCommandValidator : AbstractValidator<SaveEquipmentCommand>
{
    public SaveEquipmentCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Category).MaximumLength(60);
        RuleFor(x => x.SerialNumber).MaximumLength(80);
    }
}

public class SaveEquipmentCommandHandler(IApplicationDbContext db) : IRequestHandler<SaveEquipmentCommand>
{
    public async Task Handle(SaveEquipmentCommand r, CancellationToken ct)
    {
        var e = r.Id is null ? db.Equipment.Add(new Equipment()).Entity
            : await db.Equipment.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Equipment), r.Id);
        e.Name = r.Name.Trim();
        e.Category = string.IsNullOrWhiteSpace(r.Category) ? null : r.Category.Trim();
        e.SerialNumber = string.IsNullOrWhiteSpace(r.SerialNumber) ? null : r.SerialNumber.Trim();
        e.IsActive = r.IsActive;
        await db.SaveChangesAsync(ct);
    }
}

public record IssueEquipmentCommand(int EquipmentId, int EmployeeId, DateOnly? DueOn, string? Note) : IRequest<Result>;

public class IssueEquipmentCommandValidator : AbstractValidator<IssueEquipmentCommand>
{
    public IssueEquipmentCommandValidator()
    {
        RuleFor(x => x.DueOn).GreaterThanOrEqualTo(_ => StudioClock.Today).When(x => x.DueOn != null).WithMessage("The return date cannot be in the past.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public class IssueEquipmentCommandHandler(IApplicationDbContext db) : IRequestHandler<IssueEquipmentCommand, Result>
{
    public async Task<Result> Handle(IssueEquipmentCommand r, CancellationToken ct)
    {
        if (!await db.Equipment.AnyAsync(e => e.Id == r.EquipmentId && e.IsActive, ct)) return Result.Failure("This item is not available.");
        if (!await db.Employees.AnyAsync(e => e.Id == r.EmployeeId && e.IsActive, ct)) return Result.Failure("Please choose an employee.");
        if (await db.EquipmentLoans.AnyAsync(l => l.EquipmentId == r.EquipmentId && l.ReturnedAt == null, ct)) return Result.Failure("Someone already has this item.");

        db.EquipmentLoans.Add(new EquipmentLoan
        {
            EquipmentId = r.EquipmentId, EmployeeId = r.EmployeeId, IssuedAt = DateTime.UtcNow, DueOn = r.DueOn,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public record ReturnEquipmentCommand(int LoanId) : IRequest;

public class ReturnEquipmentCommandHandler(IApplicationDbContext db) : IRequestHandler<ReturnEquipmentCommand>
{
    public async Task Handle(ReturnEquipmentCommand r, CancellationToken ct)
    {
        var l = await db.EquipmentLoans.FindAsync([r.LoanId], ct) ?? throw new NotFoundException(nameof(EquipmentLoan), r.LoanId);
        l.ReturnedAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
