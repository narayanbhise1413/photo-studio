using System.Security.Cryptography;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Galleries;

public record GalleryDto(int Id, string Title, string Token, string Pin, string GuestPin, int? ShootId, DateOnly? ExpiresOn, bool AllowDownload,
    bool FaceSearch, bool IsActive, int PhotoCount, int LikedCount, int NotIndexed)
{
    public bool IsOpen => IsActive && (ExpiresOn is null || ExpiresOn >= StudioClock.Today);
}

public record GalleryPhotoDto(int Id, Guid PublicId, string FileName, bool IsLiked, bool FacesIndexed);

internal static class GalleryQueries
{
    public static IQueryable<GalleryDto> ToDto(this IQueryable<ClientGallery> q) => q.Select(g => new GalleryDto(g.Id, g.Title, g.Token, g.Pin, g.GuestPin,
        g.ShootId, g.ExpiresOn, g.AllowDownload, g.FaceSearch, g.IsActive, g.Photos.Count, g.Photos.Count(p => p.IsLiked), g.Photos.Count(p => !p.FacesIndexed)));
}

public record GetGalleriesQuery : IRequest<List<GalleryDto>>;

public class GetGalleriesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetGalleriesQuery, List<GalleryDto>>
{
    public Task<List<GalleryDto>> Handle(GetGalleriesQuery r, CancellationToken ct) =>
        db.ClientGalleries.AsNoTracking().OrderByDescending(g => g.CreatedAt).ToDto().ToListAsync(ct);
}

public record GetGalleryQuery(int Id) : IRequest<GalleryDto>;

public class GetGalleryQueryHandler(IApplicationDbContext db) : IRequestHandler<GetGalleryQuery, GalleryDto>
{
    public async Task<GalleryDto> Handle(GetGalleryQuery r, CancellationToken ct) =>
        await db.ClientGalleries.AsNoTracking().Where(g => g.Id == r.Id).ToDto().FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(ClientGallery), r.Id);
}

/// <summary>Gallery behind a public link; null when the link is wrong, switched off or expired.</summary>
public record GetOpenGalleryQuery(string Token) : IRequest<GalleryDto?>;

public class GetOpenGalleryQueryHandler(IApplicationDbContext db) : IRequestHandler<GetOpenGalleryQuery, GalleryDto?>
{
    public async Task<GalleryDto?> Handle(GetOpenGalleryQuery r, CancellationToken ct)
    {
        var g = await db.ClientGalleries.AsNoTracking().Where(g => g.Token == r.Token).ToDto().FirstOrDefaultAsync(ct);
        return g is { IsOpen: true } ? g : null;
    }
}

public record GetGalleryPhotosQuery(int GalleryId) : IRequest<List<GalleryPhotoDto>>;

public class GetGalleryPhotosQueryHandler(IApplicationDbContext db) : IRequestHandler<GetGalleryPhotosQuery, List<GalleryPhotoDto>>
{
    public Task<List<GalleryPhotoDto>> Handle(GetGalleryPhotosQuery r, CancellationToken ct) =>
        db.GalleryPhotos.AsNoTracking().Where(p => p.ClientGalleryId == r.GalleryId).OrderBy(p => p.FileName).ThenBy(p => p.Id)
            .Select(p => new GalleryPhotoDto(p.Id, p.PublicId, p.FileName, p.IsLiked, p.FacesIndexed)).ToListAsync(ct);
}

public record GalleryFileDto(string Path, string FileName);

/// <summary>Path of a photo of this gallery (preview or original).</summary>
public record GetGalleryFileQuery(int GalleryId, Guid PhotoId, bool Original) : IRequest<GalleryFileDto>;

public class GetGalleryFileQueryHandler(IApplicationDbContext db, IPrivateFileStore files) : IRequestHandler<GetGalleryFileQuery, GalleryFileDto>
{
    public async Task<GalleryFileDto> Handle(GetGalleryFileQuery r, CancellationToken ct)
    {
        var p = await db.GalleryPhotos.AsNoTracking().FirstOrDefaultAsync(p => p.ClientGalleryId == r.GalleryId && p.PublicId == r.PhotoId, ct);
        var path = p is null ? null : files.GetPath(r.Original ? p.FileKey : p.PreviewKey);
        return path is null ? throw new NotFoundException(nameof(GalleryPhoto), r.PhotoId) : new GalleryFileDto(path, p!.FileName);
    }
}

public record SaveGalleryCommand(int? Id, string Title, int? ShootId, DateOnly? ExpiresOn, bool AllowDownload, bool FaceSearch, bool IsActive) : IRequest<int>;

public class SaveGalleryCommandValidator : AbstractValidator<SaveGalleryCommand>
{
    public SaveGalleryCommandValidator() => RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
}

public class SaveGalleryCommandHandler(IApplicationDbContext db) : IRequestHandler<SaveGalleryCommand, int>
{
    public async Task<int> Handle(SaveGalleryCommand r, CancellationToken ct)
    {
        ClientGallery g;
        if (r.Id is null)
        {
            var pin = NewPin();
            string guestPin;
            do guestPin = NewPin(); while (guestPin == pin);
            g = db.ClientGalleries.Add(new ClientGallery
            {
                Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant(), Pin = pin, GuestPin = guestPin, ShootId = r.ShootId
            }).Entity;
        }
        else g = await db.ClientGalleries.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(ClientGallery), r.Id);

        g.Title = r.Title.Trim();
        g.ExpiresOn = r.ExpiresOn;
        g.AllowDownload = r.AllowDownload;
        g.IsActive = r.IsActive;
        if (g.FaceSearch && !r.FaceSearch)
        {
            // Face data is personal: switching the search off deletes it.
            db.GalleryFaces.RemoveRange(db.GalleryFaces.Where(f => f.GalleryPhoto.ClientGalleryId == g.Id));
            foreach (var p in await db.GalleryPhotos.Where(p => p.ClientGalleryId == g.Id).ToListAsync(ct)) p.FacesIndexed = false;
        }
        g.FaceSearch = r.FaceSearch;
        await db.SaveChangesAsync(ct);
        return g.Id;
    }

    private static string NewPin() => RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
}

/// <param name="Preview">Smaller copy made in the admin's browser.</param>
public record UploadGalleryPhotoCommand(int GalleryId, FileUpload Original, FileUpload Preview) : IRequest<int>;

public class UploadGalleryPhotoCommandHandler(IApplicationDbContext db, IPrivateFileStore files) : IRequestHandler<UploadGalleryPhotoCommand, int>
{
    public async Task<int> Handle(UploadGalleryPhotoCommand r, CancellationToken ct)
    {
        if (!await db.ClientGalleries.AnyAsync(g => g.Id == r.GalleryId, ct)) throw new NotFoundException(nameof(ClientGallery), r.GalleryId);

        var folder = $"galleries/{r.GalleryId}";
        string? original = null, preview = null;
        try
        {
            original = await files.SaveImageAsync(r.Original, folder, ct);
            preview = await files.SaveImageAsync(r.Preview, folder, ct);
            var name = Path.GetFileName(r.Original.FileName);
            var photo = db.GalleryPhotos.Add(new GalleryPhoto
            {
                ClientGalleryId = r.GalleryId, FileName = name.Length > 200 ? name[^200..] : name, FileKey = original, PreviewKey = preview
            }).Entity;
            await db.SaveChangesAsync(ct);
            return photo.Id;
        }
        catch
        {
            files.Delete(original);
            files.Delete(preview);
            throw;
        }
    }
}

public record DeleteGalleryPhotoCommand(int Id) : IRequest<int>;

public class DeleteGalleryPhotoCommandHandler(IApplicationDbContext db, IPrivateFileStore files) : IRequestHandler<DeleteGalleryPhotoCommand, int>
{
    public async Task<int> Handle(DeleteGalleryPhotoCommand r, CancellationToken ct)
    {
        var p = await db.GalleryPhotos.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(GalleryPhoto), r.Id);
        db.GalleryPhotos.Remove(p);
        await db.SaveChangesAsync(ct);
        files.Delete(p.FileKey);
        files.Delete(p.PreviewKey);
        return p.ClientGalleryId;
    }
}

public record DeleteGalleryCommand(int Id) : IRequest;

public class DeleteGalleryCommandHandler(IApplicationDbContext db, IPrivateFileStore files) : IRequestHandler<DeleteGalleryCommand>
{
    public async Task Handle(DeleteGalleryCommand r, CancellationToken ct)
    {
        var g = await db.ClientGalleries.Include(g => g.Photos).FirstOrDefaultAsync(g => g.Id == r.Id, ct) ?? throw new NotFoundException(nameof(ClientGallery), r.Id);
        var keys = g.Photos.SelectMany(p => new[] { p.FileKey, p.PreviewKey }).ToList();
        db.ClientGalleries.Remove(g);
        await db.SaveChangesAsync(ct);
        keys.ForEach(files.Delete);
    }
}

public record LikePhotoCommand(int GalleryId, Guid PhotoId, bool Liked) : IRequest;

public class LikePhotoCommandHandler(IApplicationDbContext db) : IRequestHandler<LikePhotoCommand>
{
    public async Task Handle(LikePhotoCommand r, CancellationToken ct)
    {
        var p = await db.GalleryPhotos.FirstOrDefaultAsync(p => p.ClientGalleryId == r.GalleryId && p.PublicId == r.PhotoId, ct)
            ?? throw new NotFoundException(nameof(GalleryPhoto), r.PhotoId);
        p.IsLiked = r.Liked;
        await db.SaveChangesAsync(ct);
    }
}

// ───────────── Face search ─────────────

internal static class FaceMath
{
    public const int Length = 128;

    /// <summary>Smaller = stricter. 0.6 is the usual limit; a little lower gives fewer wrong people.</summary>
    public const double MaxDistance = 0.52;

    public static bool IsValid(float[]? d) => d is { Length: Length } && d.All(float.IsFinite);

    public static byte[] ToBytes(float[] d)
    {
        var bytes = new byte[Length * sizeof(float)];
        Buffer.BlockCopy(d, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    public static bool IsMatch(float[] a, byte[] stored)
    {
        var b = new float[Length];
        Buffer.BlockCopy(stored, 0, b, 0, stored.Length);
        double sum = 0;
        for (var i = 0; i < Length; i++) sum += (a[i] - b[i]) * (a[i] - b[i]);
        return Math.Sqrt(sum) <= MaxDistance;
    }
}

/// <summary>Stores the faces found in a photo (they are detected in the admin's browser).</summary>
public record SaveFacesCommand(int PhotoId, List<float[]> Faces) : IRequest;

public class SaveFacesCommandHandler(IApplicationDbContext db) : IRequestHandler<SaveFacesCommand>
{
    public async Task Handle(SaveFacesCommand r, CancellationToken ct)
    {
        var p = await db.GalleryPhotos.Include(p => p.ClientGallery).Include(p => p.Faces).FirstOrDefaultAsync(p => p.Id == r.PhotoId, ct)
            ?? throw new NotFoundException(nameof(GalleryPhoto), r.PhotoId);
        if (!p.ClientGallery.FaceSearch || r.Faces.Count > 200 || !r.Faces.All(FaceMath.IsValid))
            throw new Common.Exceptions.ValidationException(nameof(r.Faces), "The face data is not valid.");

        db.GalleryFaces.RemoveRange(p.Faces);
        foreach (var f in r.Faces) db.GalleryFaces.Add(new GalleryFace { GalleryPhotoId = p.Id, Descriptor = FaceMath.ToBytes(f) });
        p.FacesIndexed = true;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Photos of the gallery showing the face of a selfie. The selfie's face data is not stored.</summary>
public record FindFaceQuery(int GalleryId, float[] Face) : IRequest<List<Guid>>;

public class FindFaceQueryHandler(IApplicationDbContext db) : IRequestHandler<FindFaceQuery, List<Guid>>
{
    public async Task<List<Guid>> Handle(FindFaceQuery r, CancellationToken ct)
    {
        if (!FaceMath.IsValid(r.Face)) return [];
        var faces = await db.GalleryFaces.AsNoTracking().Where(f => f.GalleryPhoto.ClientGalleryId == r.GalleryId)
            .Select(f => new { f.GalleryPhoto.PublicId, f.Descriptor }).ToListAsync(ct);
        return faces.Where(f => FaceMath.IsMatch(r.Face, f.Descriptor)).Select(f => f.PublicId).Distinct().ToList();
    }
}
