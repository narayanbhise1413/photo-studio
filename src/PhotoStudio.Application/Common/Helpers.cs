using System.Text.RegularExpressions;
using FluentValidation;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Application.Common;

public static class ImageRules
{
    public const long MaxBytes = 10 * 1024 * 1024; // 10 MB
    public static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp", ".gif"];

    public static bool IsValid(FileUpload? file) =>
        file is null ||
        (file.Length > 0 && file.Length <= MaxBytes &&
         AllowedExtensions.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()));

    public static IRuleBuilderOptions<T, FileUpload?> ValidImage<T>(this IRuleBuilder<T, FileUpload?> rule) =>
        rule.Must(IsValid).WithMessage("Only JPG, PNG, WEBP or GIF images up to 10 MB are allowed.");
}

public static class VideoRules
{
    public const long MaxBytes = 150 * 1024 * 1024; // 150 MB
    public static readonly string[] AllowedExtensions = [".mp4", ".mov", ".webm", ".m4v"];

    public static bool IsValid(FileUpload? file) =>
        file is null ||
        (file.Length > 0 && file.Length <= MaxBytes &&
         AllowedExtensions.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()));

    public static IRuleBuilderOptions<T, FileUpload?> ValidVideo<T>(this IRuleBuilder<T, FileUpload?> rule) =>
        rule.Must(IsValid).WithMessage("Only MP4, MOV or WEBM videos up to 150 MB are allowed.");
}

public static partial class SlugHelper
{
    public static string ToSlug(string value) =>
        NonAlphaNumeric().Replace(value.Trim().ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphaNumeric();
}

public static class ValidationPatterns
{
    /// <summary>10 digit Indian mobile, optionally prefixed by +91 / 91 / 0.</summary>
    public const string Mobile = @"^(\+?91|0)?[6-9]\d{9}$";
}
