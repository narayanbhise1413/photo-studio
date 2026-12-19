using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Attendances;

public record CheckInRulesDto(bool RequireSelfie, bool RequireLocation, double? Latitude, double? Longitude, int RadiusMeters);

public record GetCheckInRulesQuery : IRequest<CheckInRulesDto>;

public class GetCheckInRulesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetCheckInRulesQuery, CheckInRulesDto>
{
    public async Task<CheckInRulesDto> Handle(GetCheckInRulesQuery r, CancellationToken ct)
    {
        var s = await db.AttendanceSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AttendanceSetting();
        return new CheckInRulesDto(s.RequireSelfie, s.RequireLocation, s.Latitude, s.Longitude, s.RadiusMeters);
    }
}

public record SaveCheckInRulesCommand(bool RequireSelfie, bool RequireLocation, double? Latitude, double? Longitude, int RadiusMeters) : IRequest;

public class SaveCheckInRulesCommandValidator : AbstractValidator<SaveCheckInRulesCommand>
{
    public SaveCheckInRulesCommandValidator()
    {
        RuleFor(x => x.Latitude).NotNull().When(x => x.RequireLocation).WithMessage("Please set the studio location first.").InclusiveBetween(-90, 90);
        RuleFor(x => x.Longitude).NotNull().When(x => x.RequireLocation).WithMessage("Please set the studio location first.").InclusiveBetween(-180, 180);
        RuleFor(x => x.RadiusMeters).InclusiveBetween(50, 5000).WithMessage("The distance must be between 50 and 5000 meters.");
    }
}

public class SaveCheckInRulesCommandHandler(IApplicationDbContext db) : IRequestHandler<SaveCheckInRulesCommand>
{
    public async Task Handle(SaveCheckInRulesCommand r, CancellationToken ct)
    {
        var s = await db.AttendanceSettings.FirstOrDefaultAsync(ct) ?? db.AttendanceSettings.Add(new AttendanceSetting()).Entity;
        (s.RequireSelfie, s.RequireLocation, s.Latitude, s.Longitude, s.RadiusMeters) = (r.RequireSelfie, r.RequireLocation, r.Latitude, r.Longitude, r.RadiusMeters);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Path of the selfie of a check-in (admin panel).</summary>
public record GetSelfieQuery(int AttendanceId) : IRequest<string>;

public class GetSelfieQueryHandler(IApplicationDbContext db, IPrivateFileStore files) : IRequestHandler<GetSelfieQuery, string>
{
    public async Task<string> Handle(GetSelfieQuery r, CancellationToken ct) =>
        files.GetPath(await db.Attendances.Where(a => a.Id == r.AttendanceId).Select(a => a.SelfieKey).FirstOrDefaultAsync(ct))
        ?? throw new NotFoundException("Selfie", r.AttendanceId);
}

internal static class Geo
{
    /// <summary>Distance in meters between two points (haversine).</summary>
    public static double Distance(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var (dLat, dLng) = (Rad(lat2 - lat1), Rad(lng2 - lng1));
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(dLng / 2), 2);
        return 2 * 6_371_000 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
