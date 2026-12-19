using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Billing;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.OnlinePayments;

/// <summary>What the Razorpay checkout window needs.</summary>
public record OnlineOrderDto(string Key, string OrderId, long Amount, string Title, string Name, string Email, string Mobile);

/// <summary>The signed-in customer starts paying (part of) one of their own bills.</summary>
public record CreateOnlineOrderCommand(int BillId, decimal Amount) : IRequest<Result<OnlineOrderDto>>;

public class CreateOnlineOrderCommandHandler(IApplicationDbContext db, ICurrentUserService user, IIdentityService identity, IRazorpayGateway gateway)
    : IRequestHandler<CreateOnlineOrderCommand, Result<OnlineOrderDto>>
{
    public async Task<Result<OnlineOrderDto>> Handle(CreateOnlineOrderCommand r, CancellationToken ct)
    {
        if (!gateway.Enabled) return Result<OnlineOrderDto>.Failure("Online payment is not available yet.");

        var bill = await db.CustomerBills.AsNoTracking().Where(b => b.Id == r.BillId).Select(BillDto.Projection).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(CustomerBill), r.BillId);
        if (user.UserId is null || bill.CustomerId != user.UserId) throw new ForbiddenAccessException();

        var amount = Math.Round(r.Amount, 2);
        if (amount < 1) return Result<OnlineOrderDto>.Failure("Enter at least ₹1.");
        if (amount > bill.Remaining) return Result<OnlineOrderDto>.Failure($"Only ₹{bill.Remaining:0.##} is remaining.");

        var orderId = await gateway.CreateOrderAsync((long)(amount * 100), $"bill-{bill.Id}", ct);
        if (orderId is null) return Result<OnlineOrderDto>.Failure("The payment service did not respond. Please try again.");

        db.OnlinePayments.Add(new OnlinePayment { CustomerBillId = bill.Id, OrderId = orderId, Amount = amount });
        await db.SaveChangesAsync(ct);

        var customer = await identity.GetUserAsync(user.UserId);
        return Result<OnlineOrderDto>.Success(new OnlineOrderDto(gateway.KeyId, orderId, (long)(amount * 100), bill.Title,
            bill.CustomerName, customer?.Email ?? "", bill.MobileNumber));
    }
}

/// <summary>Records a finished online payment. Called by the browser and by the webhook, so it must be safe to run twice.</summary>
public record CompleteOnlinePaymentCommand(string OrderId, string PaymentId) : IRequest<bool>;

public class CompleteOnlinePaymentCommandHandler(IApplicationDbContext db, IRazorpayGateway gateway) : IRequestHandler<CompleteOnlinePaymentCommand, bool>
{
    public async Task<bool> Handle(CompleteOnlinePaymentCommand r, CancellationToken ct)
    {
        var order = await db.OnlinePayments.FirstOrDefaultAsync(o => o.OrderId == r.OrderId, ct);
        if (order is null) return false;
        if (order.IsPaid) return true;
        if (!await gateway.ConfirmPaymentAsync(r.OrderId, r.PaymentId, (long)(order.Amount * 100), ct)) return false;

        order.IsPaid = true;
        db.CustomerPayments.Add(new CustomerPayment
        {
            CustomerBillId = order.CustomerBillId, Date = StudioClock.Today, Amount = order.Amount, Mode = PaymentMode.Online,
            GatewayPaymentId = r.PaymentId, Note = $"Razorpay {r.PaymentId}"
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The webhook and the browser arrived together: the unique payment id let only the first one through.
            if (!await db.CustomerPayments.AsNoTracking().AnyAsync(p => p.GatewayPaymentId == r.PaymentId, ct)) throw;
        }
        return true;
    }
}
