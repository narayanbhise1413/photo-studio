using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Contact;

public record ContactMessageDto(int Id, string Name, string MobileNumber, string? Email, string Message, bool IsRead, DateTime CreatedAt);

public record GetContactMessagesQuery : IRequest<List<ContactMessageDto>>;

public class GetContactMessagesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetContactMessagesQuery, List<ContactMessageDto>>
{
    public Task<List<ContactMessageDto>> Handle(GetContactMessagesQuery r, CancellationToken ct) =>
        db.ContactMessages.AsNoTracking().OrderBy(m => m.IsRead).ThenByDescending(m => m.CreatedAt)
            .Select(m => new ContactMessageDto(m.Id, m.Name, m.MobileNumber, m.Email, m.Message, m.IsRead, m.CreatedAt))
            .ToListAsync(ct);
}

/// <summary>Public "quick contact" form. Returns a WhatsApp click-to-chat link to the studio.</summary>
public record CreateContactMessageCommand(string Name, string MobileNumber, string? Email, string Message) : IRequest<string>;

public class CreateContactMessageCommandValidator : AbstractValidator<CreateContactMessageCommand>
{
    public CreateContactMessageCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Message).NotEmpty().MaximumLength(1500);
    }
}

public class CreateContactMessageCommandHandler(IApplicationDbContext db, IWhatsAppService whatsApp)
    : IRequestHandler<CreateContactMessageCommand, string>
{
    public async Task<string> Handle(CreateContactMessageCommand r, CancellationToken ct)
    {
        db.ContactMessages.Add(new ContactMessage { Name = r.Name.Trim(), MobileNumber = r.MobileNumber.Trim(), Email = r.Email, Message = r.Message.Trim() });
        await db.SaveChangesAsync(ct);

        var text = $"Hi, I am {r.Name} ({r.MobileNumber}).\n{r.Message}";
        await whatsApp.SendMessageAsync(whatsApp.AdminNumber, "📩 New website message\n" + text, ct);
        return whatsApp.BuildChatLink(whatsApp.AdminNumber, text);
    }
}

public record MarkContactMessageReadCommand(int Id) : IRequest;

public class MarkContactMessageReadCommandHandler(IApplicationDbContext db) : IRequestHandler<MarkContactMessageReadCommand>
{
    public async Task Handle(MarkContactMessageReadCommand r, CancellationToken ct)
    {
        var m = await db.ContactMessages.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(ContactMessage), r.Id);
        m.IsRead = !m.IsRead;
        await db.SaveChangesAsync(ct);
    }
}

public record DeleteContactMessageCommand(int Id) : IRequest;

public class DeleteContactMessageCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteContactMessageCommand>
{
    public async Task Handle(DeleteContactMessageCommand r, CancellationToken ct)
    {
        var m = await db.ContactMessages.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(ContactMessage), r.Id);
        db.ContactMessages.Remove(m);
        await db.SaveChangesAsync(ct);
    }
}
