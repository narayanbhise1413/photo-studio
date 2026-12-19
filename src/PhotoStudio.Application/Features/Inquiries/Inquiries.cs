using System.Linq.Expressions;
using System.Text;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Domain.Enums;
using ValidationException = PhotoStudio.Application.Common.Exceptions.ValidationException;

namespace PhotoStudio.Application.Features.Inquiries;

public record InquiryDto(int Id, string CustomerId, string CustomerName, string Email, string MobileNumber,
    int? ServiceId, string? ServiceName, DateTime? EventDate, string? EventLocation, decimal? Budget, string Message,
    InquiryStatus Status, string? AdminNote, bool WhatsAppSent, DateTime CreatedAt, DateTime? UpdatedAt)
{
    public static readonly Expression<Func<Inquiry, InquiryDto>> Projection = i => new InquiryDto(
        i.Id, i.CustomerId, i.CustomerName, i.Email, i.MobileNumber, i.StudioServiceId,
        i.StudioService != null ? i.StudioService.Name : null, i.EventDate, i.EventLocation, i.Budget, i.Message,
        i.Status, i.AdminNote, i.WhatsAppSent, i.CreatedAt, i.UpdatedAt);
}

public record InquiryResult(int Id, string WhatsAppLink);

internal static class InquiryMessages
{
    public static string ForAdmin(Inquiry i, string? serviceName)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"📸 *New Inquiry #{i.Id}*");
        sb.AppendLine($"👤 Name: {i.CustomerName}");
        sb.AppendLine($"📱 Mobile: {i.MobileNumber}");
        sb.AppendLine($"✉️ Email: {i.Email}");
        if (serviceName != null) sb.AppendLine($"🎞️ Service: {serviceName}");
        if (i.EventDate != null) sb.AppendLine($"📅 Event Date: {i.EventDate:dd MMM yyyy}");
        if (!string.IsNullOrWhiteSpace(i.EventLocation)) sb.AppendLine($"📍 Location: {i.EventLocation}");
        if (i.Budget != null) sb.AppendLine($"💰 Budget: ₹{i.Budget:N0}");
        sb.AppendLine($"📝 {i.Message}");
        return sb.ToString();
    }

    public static string ForCustomer(Inquiry i, string studio) =>
        $"Hi {i.CustomerName} 👋\nThank you for contacting *{studio}*! We received your inquiry #{i.Id} and will get back to you shortly. 📸";

    public static string StatusUpdate(Inquiry i, string studio) =>
        $"Hi {i.CustomerName},\nYour inquiry #{i.Id} with *{studio}* is now: *{i.Status}*." +
        (string.IsNullOrWhiteSpace(i.AdminNote) ? "" : $"\n\n{i.AdminNote}") + "\n\nThank you! 📸";
}

// ───────────── Queries ─────────────

public record GetInquiriesQuery(InquiryStatus? Status = null, string? Search = null, int Page = 1, int PageSize = 15)
    : IRequest<PaginatedList<InquiryDto>>;

public class GetInquiriesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetInquiriesQuery, PaginatedList<InquiryDto>>
{
    public Task<PaginatedList<InquiryDto>> Handle(GetInquiriesQuery r, CancellationToken ct)
    {
        var q = db.Inquiries.AsNoTracking().AsQueryable();
        if (r.Status.HasValue) q = q.Where(i => i.Status == r.Status);
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(i => i.CustomerName.Contains(r.Search) || i.MobileNumber.Contains(r.Search) || i.Email.Contains(r.Search));

        return PaginatedList<InquiryDto>.CreateAsync(q.OrderByDescending(i => i.CreatedAt).Select(InquiryDto.Projection), r.Page, r.PageSize, ct);
    }
}

public record GetMyInquiriesQuery : IRequest<List<InquiryDto>>;

public class GetMyInquiriesQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyInquiriesQuery, List<InquiryDto>>
{
    public Task<List<InquiryDto>> Handle(GetMyInquiriesQuery request, CancellationToken ct) =>
        db.Inquiries.AsNoTracking().Where(i => i.CustomerId == user.UserId)
            .OrderByDescending(i => i.CreatedAt).Select(InquiryDto.Projection).ToListAsync(ct);
}

public record GetInquiryByIdQuery(int Id) : IRequest<InquiryDto>;

public class GetInquiryByIdQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetInquiryByIdQuery, InquiryDto>
{
    public async Task<InquiryDto> Handle(GetInquiryByIdQuery request, CancellationToken ct)
    {
        var dto = await db.Inquiries.AsNoTracking().Where(i => i.Id == request.Id).Select(InquiryDto.Projection).FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException(nameof(Inquiry), request.Id);
        if (!user.IsStaff && dto.CustomerId != user.UserId) throw new ForbiddenAccessException();
        return dto;
    }
}

// ───────────── Commands ─────────────

public interface IInquiryFields
{
    int? ServiceId { get; }
    DateTime? EventDate { get; }
    string? EventLocation { get; }
    decimal? Budget { get; }
    string Message { get; }
    string MobileNumber { get; }
}

public record CreateInquiryCommand(int? ServiceId, DateTime? EventDate, string? EventLocation, decimal? Budget,
    string Message, string MobileNumber) : IRequest<InquiryResult>, IInquiryFields;

public abstract class InquiryRules<T> : AbstractValidator<T> where T : IInquiryFields
{
    public InquiryRules()
    {
        RuleFor(x => x.Message).NotEmpty().WithMessage("Please tell us about your event.").MaximumLength(2000);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.EventDate).GreaterThanOrEqualTo(DateTime.Today).When(x => x.EventDate.HasValue)
            .WithMessage("Event date cannot be in the past.");
        RuleFor(x => x.Budget).GreaterThanOrEqualTo(0).When(x => x.Budget.HasValue);
        RuleFor(x => x.EventLocation).MaximumLength(200);
    }
}

public class CreateInquiryCommandValidator : InquiryRules<CreateInquiryCommand>;

public class CreateInquiryCommandHandler(
    IApplicationDbContext db, ICurrentUserService user, IIdentityService identity, IWhatsAppService whatsApp,
    IOptions<StudioSettings> studio, ILogger<CreateInquiryCommandHandler> logger) : IRequestHandler<CreateInquiryCommand, InquiryResult>
{
    public async Task<InquiryResult> Handle(CreateInquiryCommand r, CancellationToken ct)
    {
        var customer = await identity.GetUserAsync(user.UserId ?? "") ?? throw new ForbiddenAccessException();
        var service = r.ServiceId is null ? null : await db.StudioServices.FindAsync([r.ServiceId.Value], ct);

        var inquiry = new Inquiry
        {
            CustomerId = customer.Id,
            CustomerName = customer.FullName,
            Email = customer.Email,
            MobileNumber = r.MobileNumber.Trim(),
            StudioServiceId = service?.Id,
            EventDate = r.EventDate,
            EventLocation = r.EventLocation,
            Budget = r.Budget,
            Message = r.Message.Trim()
        };
        db.Inquiries.Add(inquiry);
        await db.SaveChangesAsync(ct);

        var adminText = InquiryMessages.ForAdmin(inquiry, service?.Name);

        // Automatic WhatsApp notifications (only when the Cloud API is configured).
        try
        {
            var toAdmin = await whatsApp.SendMessageAsync(whatsApp.AdminNumber, adminText, ct);
            var toCustomer = await whatsApp.SendMessageAsync(inquiry.MobileNumber, InquiryMessages.ForCustomer(inquiry, studio.Value.Name), ct);
            if (toAdmin || toCustomer)
            {
                inquiry.WhatsAppSent = true;
                await db.SaveChangesAsync(ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WhatsApp notification failed for inquiry {Id}", inquiry.Id);
        }

        // Click-to-chat link so the customer can also send the inquiry from their own WhatsApp.
        return new InquiryResult(inquiry.Id, whatsApp.BuildChatLink(whatsApp.AdminNumber, adminText));
    }
}

public record UpdateMyInquiryCommand(int Id, int? ServiceId, DateTime? EventDate, string? EventLocation, decimal? Budget,
    string Message, string MobileNumber) : IRequest, IInquiryFields;

public class UpdateMyInquiryCommandValidator : InquiryRules<UpdateMyInquiryCommand>;

public class UpdateMyInquiryCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<UpdateMyInquiryCommand>
{
    public async Task Handle(UpdateMyInquiryCommand r, CancellationToken ct)
    {
        var inquiry = await db.Inquiries.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Inquiry), r.Id);
        if (inquiry.CustomerId != user.UserId) throw new ForbiddenAccessException();
        if (inquiry.Status != InquiryStatus.New)
            throw new ValidationException(nameof(r.Id), "This inquiry is already being processed and can no longer be edited.");

        inquiry.StudioServiceId = r.ServiceId;
        inquiry.EventDate = r.EventDate;
        inquiry.EventLocation = r.EventLocation;
        inquiry.Budget = r.Budget;
        inquiry.Message = r.Message.Trim();
        inquiry.MobileNumber = r.MobileNumber.Trim();
        inquiry.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Admin: change status / add a note. Returns a WhatsApp link to notify the customer.</summary>
public record UpdateInquiryStatusCommand(int Id, InquiryStatus Status, string? AdminNote, bool NotifyCustomer) : IRequest<string>;

public class UpdateInquiryStatusCommandHandler(IApplicationDbContext db, IWhatsAppService whatsApp, IOptions<StudioSettings> studio)
    : IRequestHandler<UpdateInquiryStatusCommand, string>
{
    public async Task<string> Handle(UpdateInquiryStatusCommand r, CancellationToken ct)
    {
        var inquiry = await db.Inquiries.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Inquiry), r.Id);
        inquiry.Status = r.Status;
        inquiry.AdminNote = r.AdminNote;
        inquiry.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var text = InquiryMessages.StatusUpdate(inquiry, studio.Value.Name);
        if (r.NotifyCustomer) await whatsApp.SendMessageAsync(inquiry.MobileNumber, text, ct);
        return whatsApp.BuildChatLink(inquiry.MobileNumber, text);
    }
}

/// <summary>Admin can delete any inquiry; a customer can delete their own while it is New or Cancelled.</summary>
public record DeleteInquiryCommand(int Id) : IRequest;

public class DeleteInquiryCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<DeleteInquiryCommand>
{
    public async Task Handle(DeleteInquiryCommand r, CancellationToken ct)
    {
        var inquiry = await db.Inquiries.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Inquiry), r.Id);
        if (!user.IsStaff)
        {
            if (inquiry.CustomerId != user.UserId) throw new ForbiddenAccessException();
            if (inquiry.Status is not (InquiryStatus.New or InquiryStatus.Cancelled))
                throw new ValidationException(nameof(r.Id), "Only new or cancelled inquiries can be deleted. Please contact the studio.");
        }

        db.Inquiries.Remove(inquiry);
        await db.SaveChangesAsync(ct);
    }
}
