using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Infrastructure.Services;

public class StorageSettings
{
    public const string SectionName = "Storage";

    /// <summary>
    /// Folder that contains "uploads/". Empty = this app's wwwroot.
    /// The API points it at the MVC site's wwwroot so both apps share the same images.
    /// </summary>
    public string? WebRootPath { get; set; }

    /// <summary>Folder for private files (client galleries, selfies). Empty = App_Data/private in this app's folder.</summary>
    public string? PrivatePath { get; set; }
}

/// <summary>Stores uploaded images and videos under {webroot}/uploads/{folder}/ with a random file name.</summary>
public class LocalFileStorageService(IWebHostEnvironment env, IOptions<StorageSettings> storage) : IFileStorageService
{
    private const string Root = "uploads";

    private string WebRoot => ResolveWebRoot(env, storage.Value);

    public static string ResolveWebRoot(IWebHostEnvironment env, StorageSettings settings) =>
        string.IsNullOrWhiteSpace(settings.WebRootPath)
            ? env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot")
            : Path.GetFullPath(Path.Combine(env.ContentRootPath, settings.WebRootPath));

    // First bytes of the supported formats, so a renamed non-image file is rejected.
    private static readonly byte[][] Signatures =
    [
        [0xFF, 0xD8, 0xFF],             // jpg
        [0x89, 0x50, 0x4E, 0x47],       // png
        [0x47, 0x49, 0x46, 0x38],       // gif
        [0x52, 0x49, 0x46, 0x46]        // webp (RIFF)
    ];

    // MP4 / MOV / M4V carry an ISO box name ("ftyp", "moov", ...) at offset 4; WEBM starts with the EBML magic.
    private static readonly string[] VideoBoxes = ["ftyp", "moov", "mdat", "wide", "free", "skip"];
    private static readonly byte[] WebmSignature = [0x1A, 0x45, 0xDF, 0xA3];

    public Task<string> SaveImageAsync(FileUpload file, string folder, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ImageRules.AllowedExtensions.Contains(extension) || file.Length > ImageRules.MaxBytes)
            throw new InvalidOperationException("Unsupported image file.");

        return SaveAsync(file, folder, extension,
            header => Signatures.Any(sig => header.Length >= sig.Length && header.Take(sig.Length).SequenceEqual(sig)),
            $"\"{file.FileName}\" is not a valid image.", cancellationToken);
    }

    public Task<string> SaveVideoAsync(FileUpload file, string folder, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!VideoRules.AllowedExtensions.Contains(extension) || file.Length > VideoRules.MaxBytes)
            throw new InvalidOperationException("Unsupported video file.");

        return SaveAsync(file, folder, extension,
            header => (header.Length >= 4 && header.Take(4).SequenceEqual(WebmSignature)) ||
                      (header.Length >= 8 && VideoBoxes.Contains(System.Text.Encoding.ASCII.GetString(header[4..8]))),
            $"\"{file.FileName}\" is not a valid video (use MP4, MOV or WEBM).", cancellationToken);
    }

    private async Task<string> SaveAsync(FileUpload file, string folder, string extension, Func<byte[], bool> isValid, string invalidMessage,
        CancellationToken cancellationToken)
    {
        var header = new byte[8];
        var read = await file.Content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        if (!isValid(header[..read])) throw new InvalidOperationException(invalidMessage);
        if (file.Content.CanSeek) file.Content.Position = 0;

        var safeFolder = string.Concat(folder.Where(char.IsLetterOrDigit));
        var directory = Path.Combine(WebRoot, Root, safeFolder);
        Directory.CreateDirectory(directory);

        var fileName = $"{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}{extension}";
        await using (var stream = new FileStream(Path.Combine(directory, fileName), FileMode.CreateNew))
        {
            if (!file.Content.CanSeek) await stream.WriteAsync(header.AsMemory(0, read), cancellationToken);
            await file.Content.CopyToAsync(stream, cancellationToken);
        }

        return $"/{Root}/{safeFolder}/{fileName}";
    }

    public Task DeleteAsync(string? url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith($"/{Root}/", StringComparison.OrdinalIgnoreCase))
            return Task.CompletedTask; // external / seeded images are not ours to delete

        var fullPath = Path.GetFullPath(Path.Combine(WebRoot, url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        var uploadsRoot = Path.GetFullPath(Path.Combine(WebRoot, Root));

        if (fullPath.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }
}
