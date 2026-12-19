using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Categories;
using PhotoStudio.Application.Features.Contact;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Dashboard;
using PhotoStudio.Application.Features.Feedbacks;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Application.Features.Photos;
using PhotoStudio.Application.Features.Reels;
using PhotoStudio.Application.Features.Services;
using PhotoStudio.Domain.Enums;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = Roles.AdminOrManager)]
public abstract class AdminController : AppController
{
    protected async Task<List<SelectListItem>> CategoryOptionsAsync(int? selected = null) =>
        (await Mediator.Send(new GetCategoriesQuery(ActiveOnly: false)))
        .Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == selected)).ToList();
}

public class DashboardController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetDashboardQuery()));
}

// ───────────── Photos ─────────────

public class PhotosController : AdminController
{
    public async Task<IActionResult> Index(int? categoryId, string? search, bool featuredOnly = false, int page = 1)
    {
        var vm = new AdminPhotosViewModel
        {
            CategoryId = categoryId,
            Search = search,
            FeaturedOnly = featuredOnly,
            Categories = await CategoryOptionsAsync(categoryId),
            Photos = await Mediator.Send(new GetPhotosQuery(CategoryId: categoryId, Search: search, FeaturedOnly: featuredOnly, Page: page, PageSize: 24))
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Upload(int? categoryId) =>
        View(new PhotoUploadViewModel { CategoryId = categoryId, Categories = await CategoryOptionsAsync(categoryId) });

    [HttpPost, RequestSizeLimit(300L * 1024 * 1024)]
    public async Task<IActionResult> Upload(PhotoUploadViewModel vm)
    {
        if (vm.Files.Count == 0) ModelState.AddModelError(nameof(vm.Files), "Please choose at least one image.");
        if (!ModelState.IsValid)
        {
            vm.Categories = await CategoryOptionsAsync(vm.CategoryId);
            return View(vm);
        }

        try
        {
            var files = vm.Files.Select(f => f.ToFileUpload()!).Where(f => f != null).ToList();
            var count = await Mediator.Send(new UploadPhotosCommand(vm.CategoryId!.Value, vm.Title, vm.Description, vm.IsFeatured, files));
            Toast($"{count} photo(s) uploaded successfully. 📸");
            return RedirectToAction(nameof(Index), new { categoryId = vm.CategoryId });
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            vm.Categories = await CategoryOptionsAsync(vm.CategoryId);
            return View(vm);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await Mediator.Send(new GetPhotoByIdQuery(id));
        return View(new PhotoEditViewModel
        {
            Id = p.Id, CategoryId = p.CategoryId, Title = p.Title, Description = p.Description,
            IsFeatured = p.IsFeatured, DisplayOrder = p.DisplayOrder, ImageUrl = p.ImageUrl,
            Categories = await CategoryOptionsAsync(p.CategoryId)
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, PhotoEditViewModel vm)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await Mediator.Send(new UpdatePhotoCommand(id, vm.CategoryId, vm.Title, vm.Description, vm.IsFeatured, vm.DisplayOrder, vm.NewImage.ToFileUpload()));
                Toast("Photo updated successfully.");
                return RedirectToAction(nameof(Index), new { categoryId = vm.CategoryId });
            }
            catch (ValidationException ex)
            {
                ModelState.AddErrors(ex);
            }
        }
        vm.Categories = await CategoryOptionsAsync(vm.CategoryId);
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> ToggleFeatured(int id)
    {
        var featured = await Mediator.Send(new TogglePhotoFeaturedCommand(id));
        if (Request.Headers.XRequestedWith == "XMLHttpRequest") return Json(new { featured });
        Toast(featured ? "Photo marked as featured." : "Photo removed from featured.");
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeletePhotosCommand([id]));
        Toast("Photo deleted.", "info");
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> DeleteSelected(List<int> ids)
    {
        if (ids.Count == 0)
        {
            Toast("No photos selected.", "warning");
        }
        else
        {
            var count = await Mediator.Send(new DeletePhotosCommand(ids));
            Toast($"{count} photo(s) deleted.", "info");
        }
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }
}

// ───────────── Reels (short videos) ─────────────

public class ReelsController : AdminController
{
    private const long MaxRequest = 300L * 1024 * 1024;

    public async Task<IActionResult> Index(int page = 1) =>
        View(await Mediator.Send(new GetReelsQuery(ActiveOnly: false, Page: page, PageSize: 24)));

    [HttpGet]
    public IActionResult Upload() => View("Form", new ReelFormViewModel());

    [HttpPost, RequestSizeLimit(MaxRequest), RequestFormLimits(MultipartBodyLengthLimit = MaxRequest)]
    public async Task<IActionResult> Upload(ReelFormViewModel vm)
    {
        if (vm.Video is null || vm.Video.Length == 0) ModelState.AddModelError(nameof(vm.Video), "Please choose a video to upload.");
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new UploadReelCommand(vm.Title, vm.Description, vm.IsFeatured, vm.IsActive,
                vm.Video.ToFileUpload()!, vm.Thumbnail.ToFileUpload()));
            Toast($"Reel \"{vm.Title}\" uploaded. 🎬");
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(nameof(vm.Video), ex.Message);
        }
        return View("Form", vm);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await Mediator.Send(new GetReelByIdQuery(id));
        return View("Form", new ReelFormViewModel
        {
            Id = r.Id, Title = r.Title, Description = r.Description, IsFeatured = r.IsFeatured, IsActive = r.IsActive,
            DisplayOrder = r.DisplayOrder, ExistingVideoUrl = r.VideoUrl, ExistingThumbnailUrl = r.ThumbnailUrl
        });
    }

    [HttpPost, RequestSizeLimit(MaxRequest), RequestFormLimits(MultipartBodyLengthLimit = MaxRequest)]
    public async Task<IActionResult> Edit(int id, ReelFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new UpdateReelCommand(id, vm.Title, vm.Description, vm.IsFeatured, vm.IsActive, vm.DisplayOrder,
                vm.Video.ToFileUpload(), vm.Thumbnail.ToFileUpload(), vm.RemoveThumbnail));
            Toast("Reel updated.");
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
        }
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> ToggleFeatured(int id)
    {
        var featured = await Mediator.Send(new ToggleReelFeaturedCommand(id));
        Toast(featured ? "Reel will show on the home page." : "Reel removed from the home page.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var active = await Mediator.Send(new ToggleReelActiveCommand(id));
        Toast(active ? "Reel is visible on the website." : "Reel hidden from the website.", active ? "success" : "info");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteReelCommand(id));
        Toast("Reel deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Categories ─────────────

public class CategoriesController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetCategoriesQuery(ActiveOnly: false)));

    [HttpGet]
    public IActionResult Create() => View("Form", new CategoryFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(CategoryFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new CreateCategoryCommand(vm.Name, vm.Description, vm.DisplayOrder, vm.IsActive, vm.CoverImage.ToFileUpload()));
            Toast($"Category \"{vm.Name}\" created.");
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View("Form", vm);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await Mediator.Send(new GetCategoryByIdQuery(id));
        return View("Form", new CategoryFormViewModel
        {
            Id = c.Id, Name = c.Name, Description = c.Description, DisplayOrder = c.DisplayOrder,
            IsActive = c.IsActive, ExistingImageUrl = c.CoverImageUrl
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, CategoryFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new UpdateCategoryCommand(id, vm.Name, vm.Description, vm.DisplayOrder, vm.IsActive, vm.CoverImage.ToFileUpload()));
            Toast("Category updated.");
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View("Form", vm);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteCategoryCommand(id));
        Toast("Category and its photos deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Services / packages ─────────────

public class ServicesController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetServicesQuery(ActiveOnly: false)));

    [HttpGet]
    public IActionResult Create() => View("Form", new ServiceFormViewModel());

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var s = await Mediator.Send(new GetServiceByIdQuery(id));
        return View("Form", new ServiceFormViewModel
        {
            Id = s.Id, Name = s.Name, ShortDescription = s.ShortDescription, Icon = s.Icon, StartingPrice = s.StartingPrice,
            DisplayOrder = s.DisplayOrder, IsActive = s.IsActive, ExistingImageUrl = s.ImageUrl
        });
    }

    [HttpPost]
    public Task<IActionResult> Create(ServiceFormViewModel vm) => Save(null, vm);

    [HttpPost]
    public Task<IActionResult> Edit(int id, ServiceFormViewModel vm) => Save(id, vm);

    private async Task<IActionResult> Save(int? id, ServiceFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new SaveServiceCommand(id, vm.Name, vm.ShortDescription, vm.Icon, vm.StartingPrice, vm.DisplayOrder, vm.IsActive, vm.Image.ToFileUpload()));
            Toast(id is null ? $"Service \"{vm.Name}\" created." : "Service updated.");
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View("Form", vm);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteServiceCommand(id));
        Toast("Service deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Inquiries ─────────────

public class InquiriesController(IWhatsAppService whatsApp) : AdminController
{
    public async Task<IActionResult> Index(InquiryStatus? status, string? search, int page = 1) => View(new AdminInquiriesViewModel
    {
        Status = status,
        Search = search,
        Inquiries = await Mediator.Send(new GetInquiriesQuery(status, search, page))
    });

    public async Task<IActionResult> Details(int id)
    {
        var inquiry = await Mediator.Send(new GetInquiryByIdQuery(id));
        return View(new AdminInquiryDetailsViewModel
        {
            Inquiry = inquiry,
            Form = new InquiryStatusViewModel { Id = id, Status = inquiry.Status, AdminNote = inquiry.AdminNote },
            ReplyLink = whatsApp.BuildChatLink(inquiry.MobileNumber, $"Hi {inquiry.CustomerName}, thank you for your inquiry #{inquiry.Id}. ")
        });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateStatus(InquiryStatusViewModel form)
    {
        var link = await Mediator.Send(new UpdateInquiryStatusCommand(form.Id, form.Status, form.AdminNote, form.NotifyCustomer));
        TempData["WhatsAppLink"] = link;
        Toast($"Inquiry #{form.Id} marked as {form.Status}.");
        return RedirectToAction(nameof(Details), new { id = form.Id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteInquiryCommand(id));
        Toast($"Inquiry #{id} deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Feedback & ratings ─────────────

public class FeedbacksController : AdminController
{
    public async Task<IActionResult> Index(bool? approved)
    {
        ViewBag.Approved = approved;
        ViewBag.Summary = await Mediator.Send(new GetRatingSummaryQuery());
        return View(await Mediator.Send(new GetFeedbacksQuery(approved)));
    }

    [HttpPost]
    public async Task<IActionResult> Approve(int id, bool approved)
    {
        await Mediator.Send(new SetFeedbackApprovalCommand(id, approved));
        Toast(approved ? "Review approved and published." : "Review hidden from website.");
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Reply(int id, string? reply)
    {
        await Mediator.Send(new ReplyFeedbackCommand(id, reply));
        Toast("Reply saved.");
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteFeedbackCommand(id));
        Toast("Review deleted.", "info");
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }
}

// ───────────── Customers ─────────────

public class CustomersController(IWhatsAppService whatsApp) : AdminController
{
    public async Task<IActionResult> Index(string? search)
    {
        ViewBag.Search = search;
        ViewBag.WhatsApp = whatsApp;
        return View(await Mediator.Send(new GetCustomersQuery(search)));
    }

    [HttpPost, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(string id)
    {
        var result = await Mediator.Send(new DeleteCustomerCommand(id));
        Toast(result.Succeeded ? "Customer deleted." : string.Join(" ", result.Errors), result.Succeeded ? "info" : "danger");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Contact messages ─────────────

public class MessagesController(IWhatsAppService whatsApp) : AdminController
{
    public async Task<IActionResult> Index()
    {
        ViewBag.WhatsApp = whatsApp;
        return View(await Mediator.Send(new GetContactMessagesQuery()));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleRead(int id)
    {
        await Mediator.Send(new MarkContactMessageReadCommand(id));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteContactMessageCommand(id));
        Toast("Message deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}
