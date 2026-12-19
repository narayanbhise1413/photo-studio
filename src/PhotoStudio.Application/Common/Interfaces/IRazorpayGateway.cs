namespace PhotoStudio.Application.Common.Interfaces;

public interface IRazorpayGateway
{
    /// <summary>False until the Razorpay keys are configured – online payment is then hidden.</summary>
    bool Enabled { get; }
    string KeyId { get; }

    /// <summary>Creates an order and returns its id, or null when the gateway failed.</summary>
    Task<string?> CreateOrderAsync(long amountPaise, string receipt, CancellationToken ct = default);

    bool IsValidCheckout(string orderId, string paymentId, string signature);
    bool IsValidWebhook(string body, string signature);

    /// <summary>Asks Razorpay whether this payment of the order is really received, capturing it when needed.</summary>
    Task<bool> ConfirmPaymentAsync(string orderId, string paymentId, long amountPaise, CancellationToken ct = default);
}
