using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.EquipmentItems;
using PhotoStudio.Application.Features.Galleries;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Application.Features.Managers;
using PhotoStudio.Application.Features.Messaging;
using PhotoStudio.Application.Features.Shoots;
using PhotoStudio.Domain.Enums;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Areas.Admin.Controllers;

// ───────────── Booking calendar ─────────────

public class ShootsController : AdminController
{
    public async Task<IActionResult> Index(string? month)
    {
        var first = DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var m) ? m : new DateOnly(StudioClock.Today.Year, StudioClock.Today.Month, 1);
        return View(new ShootCalendarViewModel { Month = first, Shoots = await Mediator.Send(new GetShootsQuery(first, first.AddMonths(1).AddDays(-1))) });
    }

    public async Task<IActionResult> Details(int id)
    {
        ViewBag.Gallery = (await Mediator.Send(new GetGalleriesQuery())).FirstOrDefault(g => g.ShootId == id);
        return View(await Mediator.Send(new GetShootQuery(id)));
    }

    [HttpGet]
    public async Task<IActionResult> Create(DateOnly? date, int? inquiryId)
    {
        var vm = new ShootFormViewModel { Date = date ?? StudioClock.Today };
        if (inquiryId is { } id)
        {
            var i = await Mediator.Send(new GetInquiryByIdQuery(id));
            (vm.InquiryId, vm.CustomerId, vm.CustomerName, vm.MobileNumber, vm.Location) = (i.Id, i.CustomerId, i.CustomerName, i.MobileNumber, i.EventLocation);
            vm.Title = i.ServiceName ?? "Photography";
            if (i.EventDate is { } d) vm.Date = DateOnly.FromDateTime(d);
        }
        return await Form(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var s = (await Mediator.Send(new GetShootQuery(id))).Shoot;
        return await Form(new ShootFormViewModel
        {
            Id = s.Id, Title = s.Title, CustomerId = s.CustomerId, CustomerName = s.CustomerName, MobileNumber = s.MobileNumber, InquiryId = s.InquiryId,
            Date = s.Date, EndDate = s.EndDate == s.Date ? null : s.EndDate, StartTime = s.StartTime, Location = s.Location, Note = s.Note
        });
    }

    [HttpPost]
    public Task<IActionResult> Create(ShootFormViewModel vm) => Save(null, vm);

    [HttpPost]
    public Task<IActionResult> Edit(int id, ShootFormViewModel vm) => Save(id, vm);

    private async Task<IActionResult> Save(int? id, ShootFormViewModel vm)
    {
        if (!ModelState.IsValid) return await Form(vm);
        try
        {
            var result = await Mediator.Send(new SaveShootCommand(id, vm.Title, vm.CustomerId, vm.CustomerName, vm.MobileNumber, vm.InquiryId,
                vm.Date, vm.EndDate, vm.StartTime, vm.Location, vm.Note, vm.AllowClash));
            if (result.Succeeded)
            {
                Toast(id is null ? "Booking added to the calendar. 📅" : "Booking updated.");
                return RedirectToAction(nameof(Details), new { id = result.Value });
            }
            AddErrors(result);
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
        }
        return await Form(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Stage(int id, WorkStage stage)
    {
        await Mediator.Send(new SetShootStageCommand(id, stage));
        Toast($"Work status: {stage}.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id, bool cancel)
    {
        await Mediator.Send(new CancelShootCommand(id, cancel));
        Toast(cancel ? "Booking cancelled." : "Booking is active again.", "info");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Assign(int id, int employeeId, string? job, decimal fee, bool allowBusy)
    {
        var result = await Mediator.Send(new AssignEmployeeCommand(id, employeeId, job ?? "", fee, allowBusy));
        Toast(result.Succeeded ? "Added to the team." : string.Join(" ", result.Errors), result.Succeeded ? "success" : "warning");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Fee(int id, decimal fee)
    {
        var result = await Mediator.Send(new SetAssignmentFeeCommand(id, fee));
        Toast("Fee saved.");
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [HttpPost]
    public async Task<IActionResult> Unassign(int id)
    {
        var shootId = await Mediator.Send(new UnassignEmployeeCommand(id));
        Toast("Removed from the team.", "info");
        return RedirectToAction(nameof(Details), new { id = shootId });
    }

    private async Task<IActionResult> Form(ShootFormViewModel vm)
    {
        vm.Customers = (await Mediator.Send(new GetCustomersQuery())).OrderBy(c => c.FullName).ToList();
        return View("Form", vm);
    }
}

// ───────────── Client galleries ─────────────

public class GalleriesController(IWhatsAppService whatsApp, IOptions<StudioSettings> studio) : AdminController
{
    private const long MaxUpload = 100L * 1024 * 1024;

    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetGalleriesQuery()));

    public async Task<IActionResult> Details(int id)
    {
        var g = await Mediator.Send(new GetGalleryQuery(id));
        var link = Url.Action("Index", "ClientGallery", new { area = "", token = g.Token }, Request.Scheme)!;
        ViewBag.Link = link;
        if (g.ShootId is { } shootId)
        {
            var shoot = (await Mediator.Send(new GetShootQuery(shootId))).Shoot;
            ViewBag.WhatsAppLink = whatsApp.BuildChatLink(shoot.MobileNumber,
                $"Hi {shoot.CustomerName}, your photos are ready! 📸\n{link}\nPIN: {g.Pin}\n\n{studio.Value.Name}");
        }
        return View(new GalleryDetailsViewModel { Gallery = g, Photos = await Mediator.Send(new GetGalleryPhotosQuery(id)) });
    }

    [HttpPost]
    public async Task<IActionResult> Create(string? title, int? shootId)
    {
        var id = await Mediator.Send(new SaveGalleryCommand(null, title ?? "", shootId, null, true, false, true));
        Toast("Gallery created. Now add the photos.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Save(int id, string? title, DateOnly? expiresOn, bool allowDownload, bool faceSearch, bool isActive)
    {
        await Mediator.Send(new SaveGalleryCommand(id, title ?? "", null, expiresOn, allowDownload, faceSearch, isActive));
        Toast("Gallery saved.");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Called by the upload script, one photo at a time.</summary>
    [HttpPost, RequestSizeLimit(MaxUpload)]
    public async Task<IActionResult> Upload(int id, IFormFile? original, IFormFile? preview)
    {
        if (original.ToFileUpload() is not { } o || preview.ToFileUpload() is not { } p) return BadRequest(new { error = "No photo received." });
        try
        {
            return Json(new { id = await Mediator.Send(new UploadGalleryPhotoCommand(id, o, p)) });
        }
        catch (ValidationException ex)
        {
            return BadRequest(new { error = string.Join(" ", ex.Errors.SelectMany(e => e.Value)) });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Faces(int id, [FromBody] List<float[]> faces)
    {
        await Mediator.Send(new SaveFacesCommand(id, faces));
        return Ok();
    }

    public async Task<IActionResult> Photo(int id, Guid photo)
    {
        var f = await Mediator.Send(new GetGalleryFileQuery(id, photo, Original: false));
        Response.Headers.CacheControl = "private, max-age=3600";
        return PhysicalFile(f.Path, Ui.ImageType(f.Path));
    }

    [HttpPost]
    public async Task<IActionResult> DeletePhoto(int id)
    {
        var galleryId = await Mediator.Send(new DeleteGalleryPhotoCommand(id));
        Toast("Photo deleted.", "info");
        return RedirectToAction(nameof(Details), new { id = galleryId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteGalleryCommand(id));
        Toast("Gallery and its photos deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Equipment ─────────────

public class EquipmentController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetEquipmentQuery()));

    [HttpPost]
    public async Task<IActionResult> Save(int? id, string? name, string? category, string? serialNumber, bool isActive)
    {
        await Mediator.Send(new SaveEquipmentCommand(id, name ?? "", category, serialNumber, isActive));
        Toast("Equipment saved.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Issue(int id, int employeeId, DateOnly? dueOn, string? note)
    {
        var result = await Mediator.Send(new IssueEquipmentCommand(id, employeeId, dueOn, note));
        Toast(result.Succeeded ? "Equipment given." : string.Join(" ", result.Errors), result.Succeeded ? "success" : "warning");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Return(int id)
    {
        await Mediator.Send(new ReturnEquipmentCommand(id));
        Toast("Equipment returned.");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── WhatsApp messages ─────────────

[Authorize(Roles = Roles.Admin)]
public class WhatsAppController(IWhatsAppService whatsApp) : AdminController
{
    public async Task<IActionResult> Index(MessageStatus? status = MessageStatus.Pending, bool all = false)
    {
        if (all) status = null;
        await Mediator.Send(new ProcessMessagesCommand()); // show reminders that just became due
        ViewBag.Status = status;
        ViewBag.WhatsApp = whatsApp;
        return View(await Mediator.Send(new GetMessagesQuery(status)));
    }

    [HttpPost]
    public async Task<IActionResult> Mark(int id, bool sent)
    {
        await Mediator.Send(new SetMessageStatusCommand(id, sent));
        Toast(sent ? "Marked as sent." : "Message skipped.", sent ? "success" : "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Manager logins ─────────────

[Authorize(Roles = Roles.Admin)]
public class ManagersController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetManagersQuery()));

    [HttpPost]
    public async Task<IActionResult> Create(string? fullName, string? email, string? mobileNumber, string? password)
    {
        var result = await Mediator.Send(new CreateManagerCommand(fullName ?? "", email ?? "", mobileNumber ?? "", password ?? ""));
        Toast(result.Succeeded ? "Manager created. They can now login." : string.Join(" ", result.Errors), result.Succeeded ? "success" : "danger");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Manage(string id, ManagerAction what, string? password)
    {
        var result = await Mediator.Send(new ManageManagerCommand(id, what, password));
        Toast(result.Succeeded ? "Saved." : string.Join(" ", result.Errors), result.Succeeded ? "success" : "danger");
        return RedirectToAction(nameof(Index));
    }
}
