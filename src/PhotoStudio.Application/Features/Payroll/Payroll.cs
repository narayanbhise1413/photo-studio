using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Attendances;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Application.Features.Leaves;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.Payroll;

public static class PayrollRules
{
    public static bool IsEarning(TransactionType type) => type < TransactionType.Payment;

    /// <summary>+ for earnings (studio owes more), − for payments / advances / deductions.</summary>
    public static decimal Signed(TransactionType type, decimal amount) => IsEarning(type) ? amount : -amount;

    public static bool NeedsMode(TransactionType type) => type is TransactionType.Payment or TransactionType.Advance;
}

/// <param name="Balance">Amount still due to the employee after this entry (negative = employee owes the studio).</param>
public record LedgerLineDto(int Id, DateOnly Date, TransactionType Type, decimal Amount, PaymentMode? Mode, DateOnly? ForMonth,
    string? Note, decimal Balance)
{
    public bool IsEarning => PayrollRules.IsEarning(Type);
}

/// <param name="Earned">Salary + shoot fees + bonus + overtime.</param>
/// <param name="Paid">Payments + advances.</param>
public record AccountTotalsDto(decimal Earned, decimal Paid, decimal Deducted)
{
    public decimal Due => Earned - Paid - Deducted;
}

public record EmployeeAccountDto(EmployeeDto Employee, AccountTotalsDto Totals, List<LedgerLineDto> Lines, DateOnly? LastPayment);

public record PayrollRowDto(EmployeeDto Employee, AccountTotalsDto Totals, DateOnly? LastPayment);

public record PayrollOverviewDto(List<PayrollRowDto> Rows, decimal PaidThisMonth, decimal EarnedThisMonth)
{
    public decimal TotalDue => Rows.Sum(r => Math.Max(0, r.Totals.Due));
    public decimal TotalAdvanceOutstanding => Rows.Sum(r => Math.Max(0, -r.Totals.Due));
}

internal static class LedgerBuilder
{
    public static async Task<List<EmployeeTransaction>> EntriesAsync(IApplicationDbContext db, int employeeId, CancellationToken ct) =>
        await db.EmployeeTransactions.AsNoTracking().Where(t => t.EmployeeId == employeeId)
            .OrderBy(t => t.Date).ThenBy(t => t.Id).ToListAsync(ct);

    public static AccountTotalsDto Totals(IEnumerable<EmployeeTransaction> entries)
    {
        var list = entries.ToList();
        return new AccountTotalsDto(
            list.Where(t => PayrollRules.IsEarning(t.Type)).Sum(t => t.Amount),
            list.Where(t => PayrollRules.NeedsMode(t.Type)).Sum(t => t.Amount),
            list.Where(t => t.Type == TransactionType.Deduction).Sum(t => t.Amount));
    }

    /// <summary>Ledger lines newest first, each with the running balance after it.</summary>
    public static List<LedgerLineDto> Lines(IEnumerable<EmployeeTransaction> chronological)
    {
        decimal balance = 0;
        var lines = chronological.Select(t =>
        {
            balance += PayrollRules.Signed(t.Type, t.Amount);
            return new LedgerLineDto(t.Id, t.Date, t.Type, t.Amount, t.Mode, t.ForMonth, t.Note, balance);
        }).ToList();
        lines.Reverse();
        return lines;
    }

    public static async Task<EmployeeAccountDto> AccountAsync(IApplicationDbContext db, EmployeeDto employee, CancellationToken ct)
    {
        var entries = await EntriesAsync(db, employee.Id, ct);
        return new EmployeeAccountDto(employee, Totals(entries), Lines(entries),
            entries.Where(t => PayrollRules.NeedsMode(t.Type)).Select(t => (DateOnly?)t.Date).LastOrDefault());
    }
}

// ───────────── Admin: overview + account ─────────────

public record GetPayrollOverviewQuery : IRequest<PayrollOverviewDto>;

public class GetPayrollOverviewQueryHandler(IApplicationDbContext db) : IRequestHandler<GetPayrollOverviewQuery, PayrollOverviewDto>
{
    public async Task<PayrollOverviewDto> Handle(GetPayrollOverviewQuery r, CancellationToken ct)
    {
        var employees = await db.Employees.AsNoTracking().OrderByDescending(e => e.IsActive).ThenBy(e => e.FullName)
            .Select(EmployeeDto.Projection).ToListAsync(ct);
        var entries = await db.EmployeeTransactions.AsNoTracking().ToListAsync(ct);
        var byEmployee = entries.GroupBy(t => t.EmployeeId).ToDictionary(g => g.Key, g => g.OrderBy(t => t.Date).ToList());

        var rows = employees
            .Select(e =>
            {
                var list = byEmployee.GetValueOrDefault(e.Id) ?? [];
                return new PayrollRowDto(e, LedgerBuilder.Totals(list),
                    list.Where(t => PayrollRules.NeedsMode(t.Type)).Select(t => (DateOnly?)t.Date).LastOrDefault());
            })
            // inactive employees are listed only while something is still due either way
            .Where(row => row.Employee.IsActive || row.Totals.Due != 0)
            .ToList();

        var today = StudioClock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var thisMonth = entries.Where(t => t.Date >= monthStart && t.Date <= today).ToList();
        return new PayrollOverviewDto(rows,
            thisMonth.Where(t => PayrollRules.NeedsMode(t.Type)).Sum(t => t.Amount),
            thisMonth.Where(t => PayrollRules.IsEarning(t.Type)).Sum(t => t.Amount));
    }
}

public record GetEmployeeAccountQuery(int EmployeeId) : IRequest<EmployeeAccountDto>;

public class GetEmployeeAccountQueryHandler(IApplicationDbContext db, ISender mediator) : IRequestHandler<GetEmployeeAccountQuery, EmployeeAccountDto>
{
    public async Task<EmployeeAccountDto> Handle(GetEmployeeAccountQuery r, CancellationToken ct) =>
        await LedgerBuilder.AccountAsync(db, await mediator.Send(new GetEmployeeByIdQuery(r.EmployeeId), ct), ct);
}

/// <summary>The signed-in employee's own salary account (read only).</summary>
public record GetMyAccountQuery : IRequest<EmployeeAccountDto>;

public class GetMyAccountQueryHandler(IApplicationDbContext db, ISender mediator) : IRequestHandler<GetMyAccountQuery, EmployeeAccountDto>
{
    public async Task<EmployeeAccountDto> Handle(GetMyAccountQuery r, CancellationToken ct) =>
        await LedgerBuilder.AccountAsync(db, await mediator.Send(new GetMyEmployeeProfileQuery(), ct), ct);
}

// ───────────── Salary suggestion from attendance ─────────────

/// <param name="WorkingDays">Days in the month except Sundays.</param>
/// <param name="PaidDays">Approved present days + approved paid leave (unpaid leave is not counted).</param>
/// <param name="PendingDays">Check-ins still waiting for approval – not counted yet.</param>
public record SalarySuggestionDto(int Year, int Month, decimal MonthlySalary, int WorkingDays, int PaidDays, int PendingDays,
    decimal SuggestedAmount, bool AlreadyAdded);

public record GetSalarySuggestionQuery(int EmployeeId, int Year, int Month) : IRequest<SalarySuggestionDto>;

public class GetSalarySuggestionQueryHandler(IApplicationDbContext db, ISender mediator) : IRequestHandler<GetSalarySuggestionQuery, SalarySuggestionDto>
{
    public async Task<SalarySuggestionDto> Handle(GetSalarySuggestionQuery r, CancellationToken ct)
    {
        var e = await mediator.Send(new GetEmployeeByIdQuery(r.EmployeeId), ct);
        var from = new DateOnly(r.Year, r.Month, 1);
        var to = from.AddMonths(1).AddDays(-1);

        var attendance = await db.Attendances.AsNoTracking().Where(a => a.EmployeeId == e.Id && a.Date >= from && a.Date <= to)
            .Select(AttendanceDto.Projection).ToListAsync(ct);
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.EmployeeId == e.Id && l.Status == LeaveStatus.Approved && l.FromDate <= to && l.ToDate >= from)
            .Select(LeaveDto.Projection).ToListAsync(ct);
        var days = AttendanceRules.BuildMonth(r.Year, r.Month, e.JoiningDate, attendance, leaves);

        var workingDays = days.Count(d => !AttendanceRules.IsWeeklyOff(d.Date));
        var paidDays = days.Count(d => d.Kind is DayKind.Present or DayKind.Late || (d.Kind == DayKind.Leave && d.LeaveType != LeaveType.Unpaid));
        var suggested = workingDays == 0 ? 0 : Math.Round(e.MonthlySalary * paidDays / workingDays, 0);
        var added = await db.EmployeeTransactions.AnyAsync(t => t.EmployeeId == e.Id && t.Type == TransactionType.Salary && t.ForMonth == from, ct);

        return new SalarySuggestionDto(r.Year, r.Month, e.MonthlySalary, workingDays, paidDays,
            days.Count(d => d.Kind == DayKind.Pending), suggested, added);
    }
}

// ───────────── Commands ─────────────

public record AddTransactionCommand(int EmployeeId, DateOnly Date, TransactionType Type, decimal Amount, PaymentMode? Mode,
    DateOnly? ForMonth, string? Note) : IRequest<Result>;

public class AddTransactionCommandValidator : AbstractValidator<AddTransactionCommand>
{
    public AddTransactionCommandValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Amount must be more than 0.")
            .LessThanOrEqualTo(10_000_000).WithMessage("Amount is too large.");
        RuleFor(x => x.Mode).NotNull().When(x => PayrollRules.NeedsMode(x.Type)).WithMessage("Please choose how the money was paid.");
        RuleFor(x => x.ForMonth).NotNull().When(x => x.Type == TransactionType.Salary).WithMessage("Please choose the salary month.");
        RuleFor(x => x.Date).LessThanOrEqualTo(_ => StudioClock.Today.AddDays(1)).WithMessage("The date cannot be in the future.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public class AddTransactionCommandHandler(IApplicationDbContext db) : IRequestHandler<AddTransactionCommand, Result>
{
    public async Task<Result> Handle(AddTransactionCommand r, CancellationToken ct)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == r.EmployeeId, ct)) throw new NotFoundException(nameof(Employee), r.EmployeeId);

        var forMonth = r.Type == TransactionType.Salary && r.ForMonth is { } m ? new DateOnly(m.Year, m.Month, 1) : (DateOnly?)null;
        if (forMonth != null && await db.EmployeeTransactions.AnyAsync(t =>
                t.EmployeeId == r.EmployeeId && t.Type == TransactionType.Salary && t.ForMonth == forMonth, ct))
            return Result.Failure($"Salary for {forMonth:MMMM yyyy} is already added. Delete that entry first to change it.");

        db.EmployeeTransactions.Add(new EmployeeTransaction
        {
            EmployeeId = r.EmployeeId,
            Date = r.Date,
            Type = r.Type,
            Amount = Math.Round(r.Amount, 2),
            Mode = PayrollRules.NeedsMode(r.Type) ? r.Mode : null,
            ForMonth = forMonth,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

public record DeleteTransactionCommand(int Id) : IRequest<int>;

/// <summary>Deletes a ledger entry and returns its employee id.</summary>
public class DeleteTransactionCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteTransactionCommand, int>
{
    public async Task<int> Handle(DeleteTransactionCommand r, CancellationToken ct)
    {
        var t = await db.EmployeeTransactions.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(EmployeeTransaction), r.Id);
        db.EmployeeTransactions.Remove(t);
        await db.SaveChangesAsync(ct);
        return t.EmployeeId;
    }
}
