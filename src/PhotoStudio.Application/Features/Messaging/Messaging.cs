using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.Messaging;

/// <summary>Writes the WhatsApp texts. The template parameters are listed in the order the Meta templates must use them.</summary>
internal static class MessageFactory
{
    public static string ShootReminderPrefix(int shootId) => $"shoot:{shootId}:";

    public static OutgoingMessage Booking(Shoot s, string studio) => Create($"booking:{s.Id}", MessageType.BookingConfirmation, s.CustomerName, s.MobileNumber,
        $"Hi {s.CustomerName}, your booking with *{studio}* is confirmed! 🎉\n{s.Title}\nDate: {s.Date:dd MMM yyyy}", s.CustomerName, s.Title, $"{s.Date:dd MMM yyyy}");

    public static OutgoingMessage ShootReminder(Shoot s, string studio) => Create($"{ShootReminderPrefix(s.Id)}{s.Date:yyyy-MM-dd}", MessageType.ShootReminder, s.CustomerName, s.MobileNumber,
        $"Hi {s.CustomerName}, a reminder of your shoot with *{studio}*. 📸\n{s.Title}\nDate: {s.Date:dd MMM yyyy} {s.StartTime:hh\\:mm tt}\nLocation: {s.Location ?? "as discussed"}",
        s.CustomerName, s.Title, $"{s.Date:dd MMM yyyy}", s.Location ?? "as discussed");

    public static OutgoingMessage Review(Shoot s, StudioSettings studio)
    {
        var link = string.IsNullOrWhiteSpace(studio.WebsiteUrl) ? "" : studio.WebsiteUrl.TrimEnd('/') + "/Customer/Feedback/Create";
        return Create($"review:{s.Id}", MessageType.ReviewRequest, s.CustomerName, s.MobileNumber,
            $"Hi {s.CustomerName}, thank you for choosing *{studio.Name}*! We hope you love your photos. ⭐\nPlease share your review with us. {link}".Trim(),
            s.CustomerName, s.Title, link == "" ? studio.Name : link);
    }

    public static OutgoingMessage Payment(int billId, string name, string mobile, string title, decimal remaining, string week, string studio)
    {
        var amount = "₹" + remaining.ToString("#,##0.##");
        return Create($"payment:{billId}:{week}", MessageType.PaymentReminder, name, mobile,
            $"Hi {name}, a gentle reminder from *{studio}*.\n{title}\nRemaining payment: *{amount}*\nThank you!", name, title, amount);
    }

    private static OutgoingMessage Create(string key, MessageType type, string name, string mobile, string body, params string[] parameters) => new()
    {
        Key = key, Type = type, CustomerName = name, MobileNumber = mobile, Body = body, Parameters = JsonSerializer.Serialize(parameters)
    };
}

public record MessageDto(int Id, MessageType Type, string CustomerName, string MobileNumber, string Body, MessageStatus Status, DateTime CreatedAt, DateTime? SentAt);

public record GetMessagesQuery(MessageStatus? Status = null) : IRequest<List<MessageDto>>;

public class GetMessagesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetMessagesQuery, List<MessageDto>>
{
    public Task<List<MessageDto>> Handle(GetMessagesQuery r, CancellationToken ct) =>
        db.OutgoingMessages.AsNoTracking().Where(m => r.Status == null || m.Status == r.Status)
            .OrderByDescending(m => m.CreatedAt).Take(200)
            .Select(m => new MessageDto(m.Id, m.Type, m.CustomerName, m.MobileNumber, m.Body, m.Status, m.CreatedAt, m.SentAt)).ToListAsync(ct);
}

/// <summary>The admin sent the message by hand (Sent) or does not want it sent (Cancelled).</summary>
public record SetMessageStatusCommand(int Id, bool Sent) : IRequest;

public class SetMessageStatusCommandHandler(IApplicationDbContext db) : IRequestHandler<SetMessageStatusCommand>
{
    public async Task Handle(SetMessageStatusCommand r, CancellationToken ct)
    {
        var m = await db.OutgoingMessages.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(OutgoingMessage), r.Id);
        m.Status = r.Sent ? MessageStatus.Sent : MessageStatus.Cancelled;
        m.SentAt = r.Sent ? DateTime.UtcNow : null;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Queues the reminders that are due and, when the WhatsApp Cloud API is configured, sends what is waiting.</summary>
public record ProcessMessagesCommand : IRequest;

public class ProcessMessagesCommandHandler(IApplicationDbContext db, IWhatsAppService whatsApp, IOptions<StudioSettings> studio) : IRequestHandler<ProcessMessagesCommand>
{
    private const int MaxAttempts = 3;

    public async Task Handle(ProcessMessagesCommand r, CancellationToken ct)
    {
        await CancelPaidRemindersAsync(ct);
        await QueueAsync(ct);
        await SendAsync(ct);
    }

    private async Task QueueAsync(CancellationToken ct)
    {
        var today = StudioClock.Today;
        var due = new List<OutgoingMessage>();

        var tomorrow = today.AddDays(1);
        due.AddRange((await db.Shoots.AsNoTracking().Where(s => !s.IsCancelled && s.Date == tomorrow).ToListAsync(ct))
            .Select(s => MessageFactory.ShootReminder(s, studio.Value.Name)));

        // Two days after delivery; old deliveries are not messaged.
        var (from, to) = (today.AddDays(-30), today.AddDays(-2));
        due.AddRange((await db.Shoots.AsNoTracking().Where(s => !s.IsCancelled && s.Stage == WorkStage.Delivered && s.DeliveredOn >= from && s.DeliveredOn <= to).ToListAsync(ct))
            .Select(s => MessageFactory.Review(s, studio.Value)));

        // Unpaid bills: once a week, from three days before the event (or a week after the bill, when it has no event date).
        var week = $"{System.Globalization.ISOWeek.GetYear(today.ToDateTime(default))}-{System.Globalization.ISOWeek.GetWeekOfYear(today.ToDateTime(default))}";
        var (eventBy, billedBy) = (today.AddDays(3), DateTime.UtcNow.AddDays(-7));
        due.AddRange((await db.CustomerBills.AsNoTracking()
                .Where(b => b.EventDate != null ? b.EventDate <= eventBy : b.CreatedAt <= billedBy)
                .Select(b => new { b.Id, b.CustomerName, b.MobileNumber, b.Title, Remaining = b.TotalAmount - b.Discount - b.Payments.Sum(p => p.Amount) })
                .Where(b => b.Remaining > 0).ToListAsync(ct))
            .Select(b => MessageFactory.Payment(b.Id, b.CustomerName, b.MobileNumber, b.Title, b.Remaining, week, studio.Value.Name)));

        var keys = due.Select(m => m.Key).ToList();
        var existing = await db.OutgoingMessages.Where(m => keys.Contains(m.Key)).Select(m => m.Key).ToListAsync(ct);
        db.OutgoingMessages.AddRange(due.Where(m => !existing.Contains(m.Key)));
        await db.SaveChangesAsync(ct);
    }

    private async Task CancelPaidRemindersAsync(CancellationToken ct)
    {
        var pending = await db.OutgoingMessages.Where(m => m.Type == MessageType.PaymentReminder && m.Status == MessageStatus.Pending).ToListAsync(ct);
        foreach (var m in pending)
        {
            var billId = int.Parse(m.Key.Split(':')[1]);
            var remaining = await db.CustomerBills.Where(b => b.Id == billId).Select(b => b.TotalAmount - b.Discount - b.Payments.Sum(p => p.Amount)).FirstOrDefaultAsync(ct);
            if (remaining <= 0) m.Status = MessageStatus.Cancelled;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SendAsync(CancellationToken ct)
    {
        // Only in the daytime, and never old messages (e.g. everything that piled up before the API was configured).
        if (!whatsApp.IsAutomatic || StudioClock.Now.Hour is < 9 or >= 20) return;

        var since = DateTime.UtcNow.AddDays(-2);
        var pending = await db.OutgoingMessages.Where(m => m.Status == MessageStatus.Pending && m.CreatedAt >= since).OrderBy(m => m.Id).Take(50).ToListAsync(ct);
        foreach (var m in pending)
        {
            if (await whatsApp.SendTemplateAsync(m.MobileNumber, m.Type.ToString(), JsonSerializer.Deserialize<string[]>(m.Parameters) ?? [], ct))
            {
                m.Status = MessageStatus.Sent;
                m.SentAt = DateTime.UtcNow;
            }
            else if (++m.Attempts >= MaxAttempts) m.Status = MessageStatus.Failed;

            await db.SaveChangesAsync(ct); // after each one, so a crash never sends the same message again
        }
    }
}
