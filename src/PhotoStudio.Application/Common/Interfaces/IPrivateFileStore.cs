using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Application.Common.Interfaces;

/// <summary>Files that must never be reachable by URL (client galleries, attendance selfies). Kept outside wwwroot.</summary>
public interface IPrivateFileStore
{
    /// <summary>Saves a JPG / PNG / WEBP and returns its key, e.g. "galleries/abc.jpg".</summary>
    Task<string> SaveImageAsync(FileUpload file, string folder, CancellationToken ct = default);

    /// <summary>Full path of a stored file, or null when it does not exist.</summary>
    string? GetPath(string? key);
    void Delete(string? key);
}
