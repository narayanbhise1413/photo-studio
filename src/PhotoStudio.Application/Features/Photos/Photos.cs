using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Photos;

public record PhotoDto(int Id, string Title, string? Description, string ImageUrl, bool IsFeatured, int DisplayOrder,
    int CategoryId, string CategoryName, string CategorySlug, DateTime CreatedAt);

// ───────────── Queries ─────────────

public record GetPhotosQuery(string? CategorySlug = null, int? CategoryId = null, bool FeaturedOnly = false,
    string? Search = null, int Page = 1, int PageSize = 24) : IRequest<PaginatedList<PhotoDto>>;

public class GetPhotosQueryHandler(IApplicationDbContext db) : IRequestHandler<GetPhotosQuery, PaginatedList<PhotoDto>>
{
    public Task<PaginatedList<PhotoDto>> Handle(GetPhotosQuery r, CancellationToken ct)
    {
        var query = db.Photos.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(r.CategorySlug)) query = query.Where(p => p.Category!.Slug == r.CategorySlug);
        if (r.CategoryId.HasValue) query = query.Where(p => p.CategoryId == r.CategoryId);
        if (r.FeaturedOnly) query = query.Where(p => p.IsFeatured);
        if (!string.IsNullOrWhiteSpace(r.Search)) query = query.Where(p => p.Title.Contains(r.Search));

        var projected = query
            .OrderBy(p => p.DisplayOrder).ThenByDescending(p => p.CreatedAt)
            .Select(p => new PhotoDto(p.Id, p.Title, p.Description, p.ImageUrl, p.IsFeatured, p.DisplayOrder,
                p.CategoryId, p.Category!.Name, p.Category.Slug, p.CreatedAt));

        return PaginatedList<PhotoDto>.CreateAsync(projected, r.Page, r.PageSize, ct);
    }
}

public record GetPhotoByIdQuery(int Id) : IRequest<PhotoDto>;

public class GetPhotoByIdQueryHandler(IApplicationDbContext db) : IRequestHandler<GetPhotoByIdQuery, PhotoDto>
{
    public async Task<PhotoDto> Handle(GetPhotoByIdQuery request, CancellationToken ct) =>
        await db.Photos.AsNoTracking().Where(p => p.Id == request.Id)
            .Select(p => new PhotoDto(p.Id, p.Title, p.Description, p.ImageUrl, p.IsFeatured, p.DisplayOrder,
                p.CategoryId, p.Category!.Name, p.Category.Slug, p.CreatedAt))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(Photo), request.Id);
}

// ───────────── Commands ─────────────

/// <summary>Uploads one or many images into a category in a single request.</summary>
public record UploadPhotosCommand(int CategoryId, string? Title, string? Description, bool IsFeatured, IReadOnlyList<FileUpload> Files)
    : IRequest<int>;

public class UploadPhotosCommandValidator : AbstractValidator<UploadPhotosCommand>
{
    public UploadPhotosCommandValidator(IApplicationDbContext db)
    {
        RuleFor(x => x.CategoryId).MustAsync((id, ct) => db.Categories.AnyAsync(c => c.Id == id, ct))
            .WithMessage("Please select a valid category.");
        RuleFor(x => x.Files).NotEmpty().WithMessage("Please choose at least one image.")
            .Must(f => f.Count <= 30).WithMessage("You can upload up to 30 images at a time.");
        RuleForEach(x => x.Files).Must(f => ImageRules.IsValid(f))
            .WithMessage("Only JPG, PNG, WEBP or GIF images up to 10 MB are allowed.");
        RuleFor(x => x.Title).MaximumLength(120);
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}

public class UploadPhotosCommandHandler(IApplicationDbContext db, IFileStorageService storage)
    : IRequestHandler<UploadPhotosCommand, int>
{
    public async Task<int> Handle(UploadPhotosCommand request, CancellationToken ct)
    {
        var index = 1;
        foreach (var file in request.Files)
        {
            var url = await storage.SaveImageAsync(file, "gallery", ct);
            var title = string.IsNullOrWhiteSpace(request.Title)
                ? Path.GetFileNameWithoutExtension(file.FileName)
                : request.Files.Count > 1 ? $"{request.Title} {index}" : request.Title;

            db.Photos.Add(new Photo
            {
                CategoryId = request.CategoryId,
                Title = title,
                Description = request.Description,
                IsFeatured = request.IsFeatured,
                ImageUrl = url
            });
            index++;
        }

        await db.SaveChangesAsync(ct);
        return request.Files.Count;
    }
}

public record UpdatePhotoCommand(int Id, int CategoryId, string Title, string? Description, bool IsFeatured, int DisplayOrder, FileUpload? NewImage)
    : IRequest;

public class UpdatePhotoCommandValidator : AbstractValidator<UpdatePhotoCommand>
{
    public UpdatePhotoCommandValidator(IApplicationDbContext db)
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.CategoryId).MustAsync((id, ct) => db.Categories.AnyAsync(c => c.Id == id, ct))
            .WithMessage("Please select a valid category.");
        RuleFor(x => x.NewImage).ValidImage();
    }
}

public class UpdatePhotoCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<UpdatePhotoCommand>
{
    public async Task Handle(UpdatePhotoCommand request, CancellationToken ct)
    {
        var photo = await db.Photos.FindAsync([request.Id], ct) ?? throw new NotFoundException(nameof(Photo), request.Id);

        photo.CategoryId = request.CategoryId;
        photo.Title = request.Title.Trim();
        photo.Description = request.Description;
        photo.IsFeatured = request.IsFeatured;
        photo.DisplayOrder = request.DisplayOrder;

        if (request.NewImage is not null)
        {
            await storage.DeleteAsync(photo.ImageUrl, ct);
            photo.ImageUrl = await storage.SaveImageAsync(request.NewImage, "gallery", ct);
        }

        await db.SaveChangesAsync(ct);
    }
}

public record TogglePhotoFeaturedCommand(int Id) : IRequest<bool>;

public class TogglePhotoFeaturedCommandHandler(IApplicationDbContext db) : IRequestHandler<TogglePhotoFeaturedCommand, bool>
{
    public async Task<bool> Handle(TogglePhotoFeaturedCommand request, CancellationToken ct)
    {
        var photo = await db.Photos.FindAsync([request.Id], ct) ?? throw new NotFoundException(nameof(Photo), request.Id);
        photo.IsFeatured = !photo.IsFeatured;
        await db.SaveChangesAsync(ct);
        return photo.IsFeatured;
    }
}

public record DeletePhotosCommand(IReadOnlyList<int> Ids) : IRequest<int>;

public class DeletePhotosCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<DeletePhotosCommand, int>
{
    public async Task<int> Handle(DeletePhotosCommand request, CancellationToken ct)
    {
        var photos = await db.Photos.Where(p => request.Ids.Contains(p.Id)).ToListAsync(ct);
        foreach (var p in photos) await storage.DeleteAsync(p.ImageUrl, ct);

        db.Photos.RemoveRange(photos);
        await db.SaveChangesAsync(ct);
        return photos.Count;
    }
}
