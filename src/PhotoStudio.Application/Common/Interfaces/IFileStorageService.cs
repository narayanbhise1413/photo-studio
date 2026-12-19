using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Application.Common.Interfaces;

public interface IFileStorageService
{
    /// <summary>Saves an image and returns its public URL (e.g. /uploads/gallery/abc.jpg).</summary>
    Task<string> SaveImageAsync(FileUpload file, string folder, CancellationToken cancellationToken = default);

    /// <summary>Saves a video (MP4 / MOV / WEBM) and returns its public URL (e.g. /uploads/reels/abc.mp4).</summary>
    Task<string> SaveVideoAsync(FileUpload file, string folder, CancellationToken cancellationToken = default);

    /// <summary>Deletes a previously saved image or video. External URLs are ignored.</summary>
    Task DeleteAsync(string? url, CancellationToken cancellationToken = default);
}
