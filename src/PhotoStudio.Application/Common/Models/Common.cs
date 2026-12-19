using Microsoft.EntityFrameworkCore;

namespace PhotoStudio.Application.Common.Models;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";
    public const string Employee = "Employee";

    /// <summary>Runs bookings in the admin panel, without salaries, customer payments or account management.</summary>
    public const string Manager = "Manager";
    public const string AdminOrManager = Admin + "," + Manager;
}

/// <summary>Studio-local time (India Standard Time) – attendance dates and late check-ins are judged in this zone.</summary>
public static class StudioClock
{
    public static readonly TimeZoneInfo Zone = FindZone();

    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);
    public static DateOnly Today => DateOnly.FromDateTime(Now);

    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "India Standard Time", "Asia/Kolkata" })
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)) return zone;
        return TimeZoneInfo.Local;
    }
}

/// <param name="Enabled">False when the account is blocked from logging in.</param>
public record StaffUserDto(string Id, string FullName, string Email, string MobileNumber, bool Enabled);

/// <summary>Framework-independent uploaded file (keeps IFormFile out of the Application layer).</summary>
public sealed record FileUpload(Stream Content, string FileName, string ContentType, long Length);

public class Result
{
    protected Result(bool succeeded, IEnumerable<string> errors)
    {
        Succeeded = succeeded;
        Errors = errors.ToArray();
    }

    public bool Succeeded { get; }
    public string[] Errors { get; }

    public static Result Success() => new(true, Array.Empty<string>());
    public static Result Failure(params string[] errors) => new(false, errors);
    public static Result Failure(IEnumerable<string> errors) => new(false, errors);
}

public class Result<T> : Result
{
    private Result(bool succeeded, T? value, IEnumerable<string> errors) : base(succeeded, errors) => Value = value;

    public T? Value { get; }

    public static Result<T> Success(T value) => new(true, value, Array.Empty<string>());
    public static new Result<T> Failure(params string[] errors) => new(false, default, errors);
    public static new Result<T> Failure(IEnumerable<string> errors) => new(false, default, errors);
}

public class PaginatedList<T>
{
    public PaginatedList(IReadOnlyList<T> items, int count, int pageNumber, int pageSize)
    {
        Items = items;
        TotalCount = count;
        PageNumber = pageNumber;
        TotalPages = (int)Math.Ceiling(count / (double)pageSize);
    }

    public IReadOnlyList<T> Items { get; }
    public int PageNumber { get; }
    public int TotalPages { get; }
    public int TotalCount { get; }
    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;

    public static async Task<PaginatedList<T>> CreateAsync(IQueryable<T> source, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        pageNumber = Math.Max(1, pageNumber);
        var count = await source.CountAsync(ct);
        var items = await source.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
}

/// <summary>Studio branding / contact info, bound from the "Studio" section of appsettings.json.</summary>
public class StudioSettings
{
    public const string SectionName = "Studio";

    public string Name { get; set; } = "Abhi Kolekar Photography";
    public string Tagline { get; set; } = "Stories Through The Lens";
    public string OwnerName { get; set; } = "Abhishek Kolekar";
    public string Phone { get; set; } = "";
    public string WhatsAppNumber { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public int YearsOfExperience { get; set; } = 10;
    /// <summary>Public address of the live website, used for links in WhatsApp messages (e.g. https://example.com).</summary>
    public string? WebsiteUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string? FacebookUrl { get; set; }
    public string? YouTubeUrl { get; set; }
}
