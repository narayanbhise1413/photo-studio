using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Services;

public record ServiceDto(int Id, string Name, string? ShortDescription, string? Icon, string? ImageUrl,
    decimal StartingPrice, int DisplayOrder, bool IsActive, int InquiryCount);

// ───────────── Queries ─────────────

public record GetServicesQuery(bool ActiveOnly = true) : IRequest<List<ServiceDto>>;

public class GetServicesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetServicesQuery, List<ServiceDto>>
{
    public Task<List<ServiceDto>> Handle(GetServicesQuery request, CancellationToken ct) =>
        db.StudioServices.AsNoTracking()
            .Where(s => !request.ActiveOnly || s.IsActive)
            .OrderBy(s => s.DisplayOrder).ThenBy(s => s.Name)
            .Select(s => new ServiceDto(s.Id, s.Name, s.ShortDescription, s.Icon, s.ImageUrl, s.StartingPrice,
                s.DisplayOrder, s.IsActive, s.Inquiries.Count))
            .ToListAsync(ct);
}

public record GetServiceByIdQuery(int Id) : IRequest<ServiceDto>;

public class GetServiceByIdQueryHandler(IApplicationDbContext db) : IRequestHandler<GetServiceByIdQuery, ServiceDto>
{
    public async Task<ServiceDto> Handle(GetServiceByIdQuery request, CancellationToken ct) =>
        await db.StudioServices.AsNoTracking().Where(s => s.Id == request.Id)
            .Select(s => new ServiceDto(s.Id, s.Name, s.ShortDescription, s.Icon, s.ImageUrl, s.StartingPrice,
                s.DisplayOrder, s.IsActive, s.Inquiries.Count))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(StudioService), request.Id);
}

// ───────────── Commands ─────────────

public record SaveServiceCommand(int? Id, string Name, string? ShortDescription, string? Icon, decimal StartingPrice,
    int DisplayOrder, bool IsActive, FileUpload? Image) : IRequest<int>;

public class SaveServiceCommandValidator : AbstractValidator<SaveServiceCommand>
{
    public SaveServiceCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.ShortDescription).MaximumLength(400);
        RuleFor(x => x.Icon).MaximumLength(60);
        RuleFor(x => x.StartingPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Image).ValidImage();
    }
}

/// <summary>Creates a service when Id is null, otherwise updates it.</summary>
public class SaveServiceCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<SaveServiceCommand, int>
{
    public async Task<int> Handle(SaveServiceCommand r, CancellationToken ct)
    {
        StudioService entity;
        if (r.Id is null)
        {
            entity = new StudioService();
            db.StudioServices.Add(entity);
        }
        else
        {
            entity = await db.StudioServices.FindAsync([r.Id.Value], ct) ?? throw new NotFoundException(nameof(StudioService), r.Id);
        }

        entity.Name = r.Name.Trim();
        entity.ShortDescription = r.ShortDescription;
        entity.Icon = string.IsNullOrWhiteSpace(r.Icon) ? "bi-camera" : r.Icon.Trim();
        entity.StartingPrice = r.StartingPrice;
        entity.DisplayOrder = r.DisplayOrder;
        entity.IsActive = r.IsActive;

        if (r.Image is not null)
        {
            await storage.DeleteAsync(entity.ImageUrl, ct);
            entity.ImageUrl = await storage.SaveImageAsync(r.Image, "services", ct);
        }

        await db.SaveChangesAsync(ct);
        return entity.Id;
    }
}

public record DeleteServiceCommand(int Id) : IRequest;

public class DeleteServiceCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<DeleteServiceCommand>
{
    public async Task Handle(DeleteServiceCommand request, CancellationToken ct)
    {
        var entity = await db.StudioServices.FindAsync([request.Id], ct) ?? throw new NotFoundException(nameof(StudioService), request.Id);
        await storage.DeleteAsync(entity.ImageUrl, ct);
        db.StudioServices.Remove(entity); // inquiries keep their data, ServiceId is set to null
        await db.SaveChangesAsync(ct);
    }
}
