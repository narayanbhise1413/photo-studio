using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Interfaces;

namespace PhotoStudio.Infrastructure.Services;

public class RazorpaySettings
{
    public const string SectionName = "Razorpay";
    public string KeyId { get; set; } = "";
    public string KeySecret { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.razorpay.com/v1/";
}

public class RazorpayGateway(HttpClient http, IOptions<RazorpaySettings> options, ILogger<RazorpayGateway> logger) : IRazorpayGateway
{
    private readonly RazorpaySettings _settings = options.Value;

    public bool Enabled => !string.IsNullOrWhiteSpace(_settings.KeyId) && !string.IsNullOrWhiteSpace(_settings.KeySecret);
    public string KeyId => _settings.KeyId;

    public async Task<string?> CreateOrderAsync(long amountPaise, string receipt, CancellationToken ct = default) =>
        (await SendAsync(HttpMethod.Post, "orders", new { amount = amountPaise, currency = "INR", receipt }, ct))?.GetProperty("id").GetString();

    public bool IsValidCheckout(string orderId, string paymentId, string signature) =>
        Enabled && Matches($"{orderId}|{paymentId}", _settings.KeySecret, signature);

    public bool IsValidWebhook(string body, string signature) =>
        Enabled && !string.IsNullOrWhiteSpace(_settings.WebhookSecret) && Matches(body, _settings.WebhookSecret, signature);

    public async Task<bool> ConfirmPaymentAsync(string orderId, string paymentId, long amountPaise, CancellationToken ct = default)
    {
        if (!Enabled || !paymentId.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) return false;

        var payment = await SendAsync(HttpMethod.Get, $"payments/{paymentId}", null, ct);
        if (payment is not { } p || p.GetProperty("order_id").GetString() != orderId || p.GetProperty("amount").GetInt64() != amountPaise) return false;

        var status = p.GetProperty("status").GetString();
        if (status == "authorized")
            status = (await SendAsync(HttpMethod.Post, $"payments/{paymentId}/capture", new { amount = amountPaise, currency = "INR" }, ct))?.GetProperty("status").GetString();
        return status == "captured";
    }

    private static bool Matches(string text, string secret, string signature)
    {
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature ?? ""));
    }

    private async Task<JsonElement?> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(new Uri(_settings.BaseUrl), path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.KeyId}:{_settings.KeySecret}")));
            // Buffered (not chunked), so the request carries a Content-Length.
            if (body != null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            logger.LogWarning("Razorpay {Path} returned {Status}: {Body}", path, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError(ex, "Razorpay {Path} failed", path);
        }
        return null;
    }
}
