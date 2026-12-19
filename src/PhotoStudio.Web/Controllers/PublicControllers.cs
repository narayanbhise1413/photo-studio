using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Features.Categories;
using PhotoStudio.Application.Features.Contact;
using PhotoStudio.Application.Features.Feedbacks;
using PhotoStudio.Application.Features.Photos;
using PhotoStudio.Application.Features.Reels;
using PhotoStudio.Application.Features.Services;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Controllers;

public class HomeController : AppController
{
    public async Task<IActionResult> Index()
    {
        var vm = new HomeViewModel
        {
            Featured = (await Mediator.Send(new GetPhotosQuery(FeaturedOnly: true, PageSize: 12))).Items.ToList(),
            Reels = (await Mediator.Send(new GetReelsQuery(FeaturedOnly: true, PageSize: 8))).Items.ToList(),
            Categories = await Mediator.Send(new GetCategoriesQuery()),
            Services = await Mediator.Send(new GetServicesQuery()),
            Reviews = await Mediator.Send(new GetFeedbacksQuery(Approved: true, Take: 9)),
            Rating = await Mediator.Send(new GetRatingSummaryQuery())
        };
        return View(vm);
    }

    public IActionResult About() => View();

    [HttpGet]
    public IActionResult Contact() => View(new ContactFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Contact(ContactFormViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var link = await Mediator.Send(new CreateContactMessageCommand(vm.Name, vm.MobileNumber, vm.Email, vm.Message));
            TempData["WhatsAppLink"] = link;
            Toast("Thank you! Your message has been received. We will contact you soon.");
            return RedirectToAction(nameof(Contact));
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View(vm);
        }
    }

    public IActionResult Error() => View(model: Activity.Current?.Id ?? HttpContext.TraceIdentifier);

    [Route("Home/StatusCode/{code:int}")]
    public new IActionResult StatusCode(int code) => code == 404 ? View("NotFound") : View("Error", HttpContext.TraceIdentifier);
}

public class GalleryController : AppController
{
    public async Task<IActionResult> Index(string? category, int page = 1)
    {
        var categories = await Mediator.Send(new GetCategoriesQuery());
        var active = categories.FirstOrDefault(c => c.Slug == category);

        var vm = new GalleryViewModel
        {
            Categories = categories,
            Active = active,
            Photos = await Mediator.Send(new GetPhotosQuery(CategorySlug: active?.Slug, Page: page, PageSize: 24))
        };
        return View(vm);
    }
}

public class ReelsController : AppController
{
    public async Task<IActionResult> Index(int page = 1) => View(await Mediator.Send(new GetReelsQuery(Page: page, PageSize: 24)));
}

public class ServicesController : AppController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetServicesQuery()));
}

public class ReviewsController : AppController
{
    public async Task<IActionResult> Index() => View(new ReviewsViewModel
    {
        Reviews = await Mediator.Send(new GetFeedbacksQuery(Approved: true)),
        Rating = await Mediator.Send(new GetRatingSummaryQuery())
    });
}
