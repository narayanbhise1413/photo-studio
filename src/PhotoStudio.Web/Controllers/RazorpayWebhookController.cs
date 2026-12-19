using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Features.OnlinePayments;
using PhotoStudio.Web.Infrastructure;

namespace PhotoStudio.Web.Controllers;

/// <summary>Razorpay reports finished payments here, so a payment counts even when the customer closes the browser.</summary>
public class RazorpayWebhookController(IRazorpayGateway gateway, ILogger<RazorpayWebhookController> logger) : AppController
{
    [HttpPost("payments/razorpay/webhook"), IgnoreAntiforgeryToken, RequestSizeLimit(256 * 1024)]
    public async Task<IActionResult> Receive()
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();
        if (!gateway.IsValidWebhook(body, Request.Headers["X-Razorpay-Signature"].ToString())) return BadRequest();

        using var json = JsonDocument.Parse(body);
        if (json.RootElement.GetProperty("event").GetString() is not ("payment.captured" or "payment.authorized")) return Ok();

        var payment = json.RootElement.GetProperty("payload").GetProperty("payment").GetProperty("entity");
        var (orderId, paymentId) = (payment.GetProperty("order_id").GetString(), payment.GetProperty("id").GetString());
        if (orderId is null || paymentId is null) return Ok();

        if (!await Mediator.Send(new CompleteOnlinePaymentCommand(orderId, paymentId)))
            logger.LogWarning("Razorpay payment {PaymentId} of order {OrderId} could not be recorded.", paymentId, orderId);
        return Ok();
    }
}
