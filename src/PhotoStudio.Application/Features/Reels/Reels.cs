using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Reels;

public record ReelDto(int Id, string Title, string? Description, string VideoUrl, string? ThumbnailUrl,
    bool IsFeatured, bool IsActive, int DisplayOrder, DateTime CreatedAt)
{
    public static readonly Expression<Func<Reel, ReelDto>> Projection = r => new ReelDto(
        r.Id, r.Title, r.Description, r.VideoUrl, r.ThumbnailUrl, r.IsFeatured, r.IsActive, r.DisplayOrder, r.CreatedAt);
}

// ───────────── Queries ─────────────

/// <param name="ActiveOnly">true for the public website; false in the admin panel.</param>
public record GetReelsQuery(bool ActiveOnly = true, bool FeaturedOnly = false, int Page = 1, int PageSize = 24) : IRequest<PaginatedList<ReelDto>>;

public class GetReelsQueryHandler(IApplicationDbContext db) : IRequestHandler<GetReelsQuery, PaginatedList<ReelDto>>
{
    public Task<PaginatedList<ReelDto>> Handle(GetReelsQuery r, CancellationToken ct)
    {
        var q = db.Reels.AsNoTracking().AsQueryable();
        if (r.ActiveOnly) q = q.Where(x => x.IsActive);
        if (r.FeaturedOnly) q = q.Where(x => x.IsFeatured);

        return PaginatedList<ReelDto>.CreateAsync(
            q.OrderBy(x => x.DisplayOrder).ThenByDescending(x => x.CreatedAt).Select(ReelDto.Projection), r.Page, r.PageSize, ct);
    }
}

public record GetReelByIdQuery(int Id) : IRequest<ReelDto>;

public class GetReelByIdQueryHandler(IApplicationDbContext db) : IRequestHandler<GetReelByIdQuery, ReelDto>
{
    public async Task<ReelDto> Handle(GetReelByIdQuery r, CancellationToken ct) =>
        await db.Reels.AsNoTracking().Where(x => x.Id == r.Id).Select(ReelDto.Projection).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(Reel), r.Id);
}

// ───────────── Commands ─────────────

public record UploadReelCommand(string Title, string? Description, bool IsFeatured, bool IsActive, FileUpload Video, FileUpload? Thumbnail)
    : IRequest<int>;

public class UploadReelCommandValidator : AbstractValidator<UploadReelCommand>
{
    public UploadReelCommandValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.Video).NotNull().WithMessage("Please choose a video.").ValidVideo();
        RuleFor(x => x.Thumbnail).ValidImage();
    }
}

public class UploadReelCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<UploadReelCommand, int>
{
    public async Task<int> Handle(UploadReelCommand r, CancellationToken ct)
    {
        var videoUrl = await storage.SaveVideoAsync(r.Video, "reels", ct);
        string? thumbUrl = null;
        try
        {
            if (r.Thumbnail is not null) thumbUrl = await storage.SaveImageAsync(r.Thumbnail, "reels", ct);

            var reel = db.Reels.Add(new Reel
            {
                Title = r.Title.Trim(),
                Description = r.Description?.Trim(),
                VideoUrl = videoUrl,
                ThumbnailUrl = thumbUrl,
                IsFeatured = r.IsFeatured,
                IsActive = r.IsActive
            }).Entity;
            await db.SaveChangesAsync(ct);
            return reel.Id;
        }
        catch
        {
            // don't leave orphan files behind when the cover or the database save fails
            await storage.DeleteAsync(videoUrl, ct);
            await storage.DeleteAsync(thumbUrl, ct);
            throw;
        }
    }
}

public record UpdateReelCommand(int Id, string Title, string? Description, bool IsFeatured, bool IsActive, int DisplayOrder,
    FileUpload? NewVideo, FileUpload? NewThumbnail, bool RemoveThumbnail) : IRequest;

public class UpdateReelCommandValidator : AbstractValidator<UpdateReelCommand>
{
    public UpdateReelCommandValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.NewVideo).ValidVideo();
        RuleFor(x => x.NewThumbnail).ValidImage();
    }
}

public class UpdateReelCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<UpdateReelCommand>
{
    public async Task Handle(UpdateReelCommand r, CancellationToken ct)
    {
        var reel = await db.Reels.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Reel), r.Id);

        reel.Title = r.Title.Trim();
        reel.Description = r.Description?.Trim();
        reel.IsFeatured = r.IsFeatured;
        reel.IsActive = r.IsActive;
        reel.DisplayOrder = r.DisplayOrder;

        if (r.NewVideo is not null)
        {
            var old = reel.VideoUrl;
            reel.VideoUrl = await storage.SaveVideoAsync(r.NewVideo, "reels", ct);
            await storage.DeleteAsync(old, ct);
        }

        if (r.NewThumbnail is not null || r.RemoveThumbnail)
        {
            await storage.DeleteAsync(reel.ThumbnailUrl, ct);
            reel.ThumbnailUrl = r.NewThumbnail is null ? null : await storage.SaveImageAsync(r.NewThumbnail, "reels", ct);
        }

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Shows / hides a reel on the home page. Returns the new state.</summary>
public record ToggleReelFeaturedCommand(int Id) : IRequest<bool>;

public class ToggleReelFeaturedCommandHandler(IApplicationDbContext db) : IRequestHandler<ToggleReelFeaturedCommand, bool>
{
    public async Task<bool> Handle(ToggleReelFeaturedCommand r, CancellationToken ct)
    {
        var reel = await db.Reels.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Reel), r.Id);
        reel.IsFeatured = !reel.IsFeatured;
        await db.SaveChangesAsync(ct);
        return reel.IsFeatured;
    }
}

/// <summary>Shows / hides a reel on the website. Returns the new state.</summary>
public record ToggleReelActiveCommand(int Id) : IRequest<bool>;

public class ToggleReelActiveCommandHandler(IApplicationDbContext db) : IRequestHandler<ToggleReelActiveCommand, bool>
{
    public async Task<bool> Handle(ToggleReelActiveCommand r, CancellationToken ct)
    {
        var reel = await db.Reels.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Reel), r.Id);
        reel.IsActive = !reel.IsActive;
        await db.SaveChangesAsync(ct);
        return reel.IsActive;
    }
}

public record DeleteReelCommand(int Id) : IRequest;

public class DeleteReelCommandHandler(IApplicationDbContext db, IFileStorageService storage) : IRequestHandler<DeleteReelCommand>
{
    public async Task Handle(DeleteReelCommand r, CancellationToken ct)
    {
        var reel = await db.Reels.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Reel), r.Id);
        db.Reels.Remove(reel);
        await db.SaveChangesAsync(ct);

        await storage.DeleteAsync(reel.VideoUrl, ct);
        await storage.DeleteAsync(reel.ThumbnailUrl, ct);
    }
}
