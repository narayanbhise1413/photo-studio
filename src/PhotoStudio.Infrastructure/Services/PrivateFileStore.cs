using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Infrastructure.Services;

public class PrivateFileStore(IWebHostEnvironment env, IOptions<StorageSettings> settings) : IPrivateFileStore
{
    private const long MaxBytes = 40 * 1024 * 1024;

    private readonly string _root = Path.GetFullPath(Path.Combine(env.ContentRootPath,
        string.IsNullOrWhiteSpace(settings.Value.PrivatePath) ? Path.Combine("App_Data", "private") : settings.Value.PrivatePath));

    public async Task<string> SaveImageAsync(FileUpload file, string folder, CancellationToken ct = default)
    {
        if (file.Length is 0 or > MaxBytes) throw new ValidationException("File", "Photos can be at most 40 MB.");

        // The real content decides the extension, not the file name sent by the browser.
        var header = new byte[12];
        var read = await file.Content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        var extension = read < 12 ? null
            : header.AsSpan().StartsWith((byte[])[0xFF, 0xD8, 0xFF]) ? ".jpg"
            : header.AsSpan().StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47]) ? ".png"
            : header.AsSpan().StartsWith("RIFF"u8) && header.AsSpan(8).StartsWith("WEBP"u8) ? ".webp"
            : null;
        if (extension is null) throw new ValidationException("File", $"\"{file.FileName}\" is not a valid JPG, PNG or WEBP photo.");

        var key = $"{folder}/{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = new FileStream(path, FileMode.CreateNew);
        await stream.WriteAsync(header.AsMemory(0, read), ct);
        await file.Content.CopyToAsync(stream, ct);
        return key;
    }

    public string? GetPath(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var path = Path.GetFullPath(Path.Combine(_root, key));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
    }

    public void Delete(string? key)
    {
        if (GetPath(key) is { } path) File.Delete(path);
    }
}
