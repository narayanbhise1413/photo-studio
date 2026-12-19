using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.Billing;

public enum BillStatus
{
    Unpaid,
    Partial,
    Paid
}

public record CustomerPaymentDto(int Id, DateOnly Date, decimal Amount, PaymentMode Mode, string? Note);

public record BillDto(int Id, string? CustomerId, int? InquiryId, string CustomerName, string MobileNumber, string Title,
    DateOnly? EventDate, decimal TotalAmount, decimal Discount, string? Note, DateTime CreatedAt, decimal Paid, DateOnly? LastPayment)
{
    public decimal Net => TotalAmount - Discount;
    public decimal Remaining => Net - Paid;
    public BillStatus Status => Remaining <= 0 ? BillStatus.Paid : Paid > 0 ? BillStatus.Partial : BillStatus.Unpaid;
    public int PaidPercent => Net <= 0 ? 100 : (int)Math.Floor(100 * Paid / Net);

    public static readonly Expression<Func<CustomerBill, BillDto>> Projection = b => new BillDto(
        b.Id, b.CustomerId, b.InquiryId, b.CustomerName, b.MobileNumber, b.Title, b.EventDate, b.TotalAmount, b.Discount,
        b.Note, b.CreatedAt, b.Payments.Sum(p => p.Amount), b.Payments.Max(p => (DateOnly?)p.Date));
}

/// <param name="Payments">Newest first.</param>
public record BillDetailsDto(BillDto Bill, List<CustomerPaymentDto> Payments);

public record BillingOverviewDto(List<BillDto> Bills)
{
    public decimal Total => Bills.Sum(b => b.Net);
    public decimal Paid => Bills.Sum(b => b.Paid);
    public decimal Remaining => Bills.Sum(b => b.Remaining);
}

// ───────────── Queries ─────────────

public record GetBillsQuery(string? Search = null, BillStatus? Status = null) : IRequest<BillingOverviewDto>;

public class GetBillsQueryHandler(IApplicationDbContext db) : IRequestHandler<GetBillsQuery, BillingOverviewDto>
{
    public async Task<BillingOverviewDto> Handle(GetBillsQuery r, CancellationToken ct)
    {
        var q = db.CustomerBills.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(b => b.CustomerName.Contains(r.Search) || b.MobileNumber.Contains(r.Search) || b.Title.Contains(r.Search));

        var bills = await q.OrderByDescending(b => b.CreatedAt).Select(BillDto.Projection).ToListAsync(ct);
        return new BillingOverviewDto(bills.Where(b => r.Status == null || b.Status == r.Status).ToList());
    }
}

public record GetBillQuery(int Id) : IRequest<BillDetailsDto>;

public class GetBillQueryHandler(IApplicationDbContext db) : IRequestHandler<GetBillQuery, BillDetailsDto>
{
    public async Task<BillDetailsDto> Handle(GetBillQuery r, CancellationToken ct)
    {
        var bill = await db.CustomerBills.AsNoTracking().Where(b => b.Id == r.Id).Select(BillDto.Projection).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(CustomerBill), r.Id);
        var payments = await db.CustomerPayments.AsNoTracking().Where(p => p.CustomerBillId == r.Id)
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
            .Select(p => new CustomerPaymentDto(p.Id, p.Date, p.Amount, p.Mode, p.Note)).ToListAsync(ct);
        return new BillDetailsDto(bill, payments);
    }
}

/// <summary>Id of the bill already made for an inquiry, or null.</summary>
public record GetBillIdForInquiryQuery(int InquiryId) : IRequest<int?>;

public class GetBillIdForInquiryQueryHandler(IApplicationDbContext db) : IRequestHandler<GetBillIdForInquiryQuery, int?>
{
    public Task<int?> Handle(GetBillIdForInquiryQuery r, CancellationToken ct) =>
        db.CustomerBills.Where(b => b.InquiryId == r.InquiryId).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
}

/// <summary>The signed-in customer's own bills with their payments.</summary>
public record GetMyBillsQuery : IRequest<List<BillDetailsDto>>;

public class GetMyBillsQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyBillsQuery, List<BillDetailsDto>>
{
    public async Task<List<BillDetailsDto>> Handle(GetMyBillsQuery r, CancellationToken ct)
    {
        var userId = user.UserId ?? throw new ForbiddenAccessException();
        var bills = await db.CustomerBills.AsNoTracking().Where(b => b.CustomerId == userId)
            .OrderByDescending(b => b.CreatedAt).Select(BillDto.Projection).ToListAsync(ct);
        var payments = await db.CustomerPayments.AsNoTracking().Where(p => p.CustomerBill.CustomerId == userId)
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).ToListAsync(ct);

        return bills.Select(b => new BillDetailsDto(b, payments.Where(p => p.CustomerBillId == b.Id)
            .Select(p => new CustomerPaymentDto(p.Id, p.Date, p.Amount, p.Mode, p.Note)).ToList())).ToList();
    }
}

// ───────────── Commands ─────────────

/// <param name="Advance">Amount received while creating the bill; ignored when editing.</param>
public record SaveBillCommand(int? Id, string? CustomerId, int? InquiryId, string CustomerName, string MobileNumber, string Title,
    DateOnly? EventDate, decimal TotalAmount, decimal Discount, string? Note, decimal Advance = 0, PaymentMode AdvanceMode = PaymentMode.Cash)
    : IRequest<Result<int>>;

public class SaveBillCommandValidator : AbstractValidator<SaveBillCommand>
{
    public SaveBillCommandValidator()
    {
        RuleFor(x => x.CustomerName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.TotalAmount).GreaterThan(0).WithMessage("Total amount must be more than 0.").LessThanOrEqualTo(100_000_000);
        RuleFor(x => x.Discount).GreaterThanOrEqualTo(0)
            .LessThanOrEqualTo(x => x.TotalAmount).WithMessage("Discount cannot be more than the total amount.");
        RuleFor(x => x.Advance).GreaterThanOrEqualTo(0)
            .LessThanOrEqualTo(x => x.TotalAmount - x.Discount).WithMessage("Advance cannot be more than the amount to pay.");
        RuleFor(x => x.AdvanceMode).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class SaveBillCommandHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<SaveBillCommand, Result<int>>
{
    public async Task<Result<int>> Handle(SaveBillCommand r, CancellationToken ct)
    {
        var customerId = string.IsNullOrWhiteSpace(r.CustomerId) ? null : r.CustomerId;

        CustomerBill bill;
        if (r.Id is { } id)
        {
            bill = await db.CustomerBills.Include(b => b.Payments).FirstOrDefaultAsync(b => b.Id == id, ct)
                ?? throw new NotFoundException(nameof(CustomerBill), id);
            if (r.TotalAmount - r.Discount < bill.Payments.Sum(p => p.Amount))
                return Result<int>.Failure("The customer has already paid more than this amount.");
        }
        else
        {
            if (r.InquiryId != null && await db.CustomerBills.AnyAsync(b => b.InquiryId == r.InquiryId, ct))
                return Result<int>.Failure("A bill for this inquiry already exists.");

            bill = db.CustomerBills.Add(new CustomerBill { InquiryId = r.InquiryId }).Entity;
            if (r.Advance > 0)
                bill.Payments.Add(new CustomerPayment
                {
                    Date = StudioClock.Today, Amount = Math.Round(r.Advance, 2), Mode = r.AdvanceMode, Note = "Advance"
                });
        }

        // A deleted customer's old bill stays editable; only a newly chosen login has to exist.
        if (customerId != null && customerId != bill.CustomerId && await identity.GetUserAsync(customerId) is null)
            return Result<int>.Failure("The selected customer account was not found.");

        bill.CustomerId = customerId;
        bill.CustomerName = r.CustomerName.Trim();
        bill.MobileNumber = r.MobileNumber.Trim();
        bill.Title = r.Title.Trim();
        bill.EventDate = r.EventDate;
        bill.TotalAmount = Math.Round(r.TotalAmount, 2);
        bill.Discount = Math.Round(r.Discount, 2);
        bill.Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await db.SaveChangesAsync(ct);
        return Result<int>.Success(bill.Id);
    }
}

public record AddCustomerPaymentCommand(int BillId, DateOnly Date, decimal Amount, PaymentMode Mode, string? Note) : IRequest<Result>;

public class AddCustomerPaymentCommandValidator : AbstractValidator<AddCustomerPaymentCommand>
{
    public AddCustomerPaymentCommandValidator()
    {
        RuleFor(x => x.Amount).GreaterThanOrEqualTo(0.01m).WithMessage("Amount must be more than 0.");
        RuleFor(x => x.Mode).IsInEnum().NotEqual(PaymentMode.Online).WithMessage("Please choose how the money was paid.");
        RuleFor(x => x.Date).GreaterThan(new DateOnly(2000, 1, 1)).WithMessage("Please choose the payment date.")
            .LessThanOrEqualTo(_ => StudioClock.Today).WithMessage("The payment date cannot be in the future.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public class AddCustomerPaymentCommandHandler(IApplicationDbContext db) : IRequestHandler<AddCustomerPaymentCommand, Result>
{
    public async Task<Result> Handle(AddCustomerPaymentCommand r, CancellationToken ct)
    {
        var bill = await db.CustomerBills.AsNoTracking().Where(b => b.Id == r.BillId).Select(BillDto.Projection).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(CustomerBill), r.BillId);
        var amount = Math.Round(r.Amount, 2);
        if (amount > bill.Remaining)
            return Result.Failure($"Only ₹{bill.Remaining:0.##} is remaining on this bill.");

        db.CustomerPayments.Add(new CustomerPayment
        {
            CustomerBillId = r.BillId,
            Date = r.Date,
            Amount = amount,
            Mode = r.Mode,
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim()
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Deletes a payment entered by mistake and returns its bill id.</summary>
public record DeleteCustomerPaymentCommand(int Id) : IRequest<int>;

public class DeleteCustomerPaymentCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteCustomerPaymentCommand, int>
{
    public async Task<int> Handle(DeleteCustomerPaymentCommand r, CancellationToken ct)
    {
        var p = await db.CustomerPayments.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(CustomerPayment), r.Id);
        if (p.GatewayPaymentId != null) throw new Common.Exceptions.ValidationException(nameof(r.Id), "An online payment cannot be deleted. Refund it from Razorpay.");
        db.CustomerPayments.Remove(p);
        await db.SaveChangesAsync(ct);
        return p.CustomerBillId;
    }
}

/// <summary>Deletes a bill. Bills with payments are kept, so money records are never lost by one click.</summary>
public record DeleteBillCommand(int Id) : IRequest<Result>;

public class DeleteBillCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteBillCommand, Result>
{
    public async Task<Result> Handle(DeleteBillCommand r, CancellationToken ct)
    {
        var bill = await db.CustomerBills.Include(b => b.Payments).FirstOrDefaultAsync(b => b.Id == r.Id, ct)
            ?? throw new NotFoundException(nameof(CustomerBill), r.Id);
        if (bill.Payments.Count > 0) return Result.Failure("This bill has payments. Delete its payments first.");

        db.CustomerBills.Remove(bill);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
