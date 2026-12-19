using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PhotoStudio.Application.Features.Galleries;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Controllers;

/// <summary>The private photo gallery a customer opens with a link and a PIN.</summary>
[Route("g/{token}")]
public class ClientGalleryController(IDataProtectionProvider protection) : AppController
{
    private const string Client = "client", Guest = "guest";

    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector("ClientGallery").ToTimeLimitedDataProtector();

    [HttpGet("")]
    public async Task<IActionResult> Index(string token)
    {
        var g = await Mediator.Send(new GetOpenGalleryQuery(token));
        if (g is null) return NotFound();

        var access = AccessTo(g);
        if (access is null) return View("Pin", g);
        return View(new GalleryDetailsViewModel
        {
            Gallery = g,
            IsGuest = access == Guest,
            Photos = access == Guest ? [] : await Mediator.Send(new GetGalleryPhotosQuery(g.Id))
        });
    }

    [HttpPost("open"), EnableRateLimiting(RateLimitPolicies.GalleryPin)]
    public async Task<IActionResult> Open(string token, string? pin)
    {
        var g = await Mediator.Send(new GetOpenGalleryQuery(token));
        if (g is null) return NotFound();

        pin = pin?.Trim();
        var access = pin == g.Pin ? Client : g.FaceSearch && pin == g.GuestPin ? Guest : null;
        if (access is null)
        {
            Toast("Wrong PIN. Please try again.", "danger");
            return RedirectToAction(nameof(Index), new { token });
        }

        Response.Cookies.Append(CookieName(g), _protector.Protect($"{access}|{pin}", TimeSpan.FromHours(12)), new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax, IsEssential = true, Path = $"/g/{g.Token}", MaxAge = TimeSpan.FromHours(12)
        });
        return RedirectToAction(nameof(Index), new { token });
    }

    [HttpGet("photo/{id:guid}")]
    public Task<IActionResult> Photo(string token, Guid id) => Send(token, id, original: false);

    [HttpGet("download/{id:guid}")]
    public Task<IActionResult> Download(string token, Guid id) => Send(token, id, original: true);

    private async Task<IActionResult> Send(string token, Guid id, bool original)
    {
        var g = await Mediator.Send(new GetOpenGalleryQuery(token));
        if (g is null || AccessTo(g) is null || (original && !g.AllowDownload)) return NotFound();

        var f = await Mediator.Send(new GetGalleryFileQuery(g.Id, id, original));
        Response.Headers.CacheControl = "private, max-age=3600";
        return original ? PhysicalFile(f.Path, Ui.ImageType(f.Path), f.FileName) : PhysicalFile(f.Path, Ui.ImageType(f.Path));
    }

    [HttpPost("like/{id:guid}")]
    public async Task<IActionResult> Like(string token, Guid id, bool liked)
    {
        var g = await Mediator.Send(new GetOpenGalleryQuery(token));
        if (g is null || AccessTo(g) != Client) return NotFound();
        await Mediator.Send(new LikePhotoCommand(g.Id, id, liked));
        return Ok();
    }

    /// <summary>Receives only the numbers describing the face; the selfie itself never leaves the visitor's phone.</summary>
    [HttpPost("faces")]
    public async Task<IActionResult> Faces(string token, [FromBody] float[] face)
    {
        var g = await Mediator.Send(new GetOpenGalleryQuery(token));
        if (g is not { FaceSearch: true } || AccessTo(g) is null) return NotFound();
        return Json(await Mediator.Send(new FindFaceQuery(g.Id, face)));
    }

    private static string CookieName(GalleryDto g) => $"gallery_{g.Id}";

    private string? AccessTo(GalleryDto g)
    {
        if (!Request.Cookies.TryGetValue(CookieName(g), out var value)) return null;
        try
        {
            // The PIN is part of the cookie, so a changed PIN locks everyone out again.
            var access = _protector.Unprotect(value);
            return access == $"{Client}|{g.Pin}" ? Client : access == $"{Guest}|{g.GuestPin}" && g.FaceSearch ? Guest : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
