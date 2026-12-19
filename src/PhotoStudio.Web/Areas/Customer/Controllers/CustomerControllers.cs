using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Billing;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Feedbacks;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Application.Features.OnlinePayments;
using PhotoStudio.Application.Features.Services;
using PhotoStudio.Application.Features.Shoots;
using PhotoStudio.Domain.Enums;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Areas.Customer.Controllers;

[Area("Customer"), Authorize(Roles = Roles.Customer)]
public abstract class CustomerController : AppController;

public class DashboardController : CustomerController
{
    public async Task<IActionResult> Index() => View(new CustomerDashboardViewModel
    {
        Profile = await Mediator.Send(new GetMyProfileQuery()),
        Inquiries = await Mediator.Send(new GetMyInquiriesQuery()),
        Feedbacks = await Mediator.Send(new GetMyFeedbacksQuery())
    });
}

public class InquiriesController : CustomerController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetMyInquiriesQuery()));

    public async Task<IActionResult> Details(int id) => View(await Mediator.Send(new GetInquiryByIdQuery(id)));

    [HttpGet]
    public async Task<IActionResult> Create(int? serviceId)
    {
        var profile = await Mediator.Send(new GetMyProfileQuery());
        var vm = new InquiryFormViewModel { ServiceId = serviceId, MobileNumber = profile.MobileNumber };
        await FillServicesAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> Create(InquiryFormViewModel vm)
    {
        if (!ModelState.IsValid) return await Redisplay(vm);
        try
        {
            var result = await Mediator.Send(new CreateInquiryCommand(vm.ServiceId, vm.EventDate, vm.EventLocation, vm.Budget, vm.Message, vm.MobileNumber));
            TempData["WhatsAppLink"] = result.WhatsAppLink;
            return RedirectToAction(nameof(Success), new { id = result.Id });
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return await Redisplay(vm);
        }
    }

    /// <summary>Thank-you page that opens WhatsApp with the inquiry details pre-filled.</summary>
    public async Task<IActionResult> Success(int id)
    {
        var inquiry = await Mediator.Send(new GetInquiryByIdQuery(id));
        ViewBag.WhatsAppLink = TempData["WhatsAppLink"] as string;
        return View(inquiry);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var i = await Mediator.Send(new GetInquiryByIdQuery(id));
        if (i.Status != InquiryStatus.New)
        {
            Toast("This inquiry is already being processed and can no longer be edited.", "warning");
            return RedirectToAction(nameof(Details), new { id });
        }

        var vm = new InquiryFormViewModel
        {
            Id = i.Id, ServiceId = i.ServiceId, EventDate = i.EventDate, EventLocation = i.EventLocation,
            Budget = i.Budget, Message = i.Message, MobileNumber = i.MobileNumber
        };
        await FillServicesAsync(vm);
        return View("Form", vm);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, InquiryFormViewModel vm)
    {
        if (!ModelState.IsValid) return await Redisplay(vm);
        try
        {
            await Mediator.Send(new UpdateMyInquiryCommand(id, vm.ServiceId, vm.EventDate, vm.EventLocation, vm.Budget, vm.Message, vm.MobileNumber));
            Toast("Inquiry updated successfully.");
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return await Redisplay(vm);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteInquiryCommand(id));
        Toast("Inquiry deleted.", "info");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Redisplay(InquiryFormViewModel vm)
    {
        await FillServicesAsync(vm);
        return View("Form", vm);
    }

    private async Task FillServicesAsync(InquiryFormViewModel vm)
    {
        var services = await Mediator.Send(new GetServicesQuery());
        vm.Services = services.Select(s => new SelectListItem($"{s.Name} (from ₹{s.StartingPrice:N0})", s.Id.ToString(), s.Id == vm.ServiceId)).ToList();
    }
}

public class PaymentsController : CustomerController
{
    public async Task<IActionResult> Index([FromServices] IRazorpayGateway gateway)
    {
        ViewBag.CanPayOnline = gateway.Enabled;
        return View(await Mediator.Send(new GetMyBillsQuery()));
    }

    /// <summary>Called by the payment script: starts a payment and returns what the Razorpay window needs.</summary>
    [HttpPost]
    public async Task<IActionResult> Order(int id, decimal amount)
    {
        var result = await Mediator.Send(new CreateOnlineOrderCommand(id, amount));
        return result.Succeeded ? Json(result.Value) : BadRequest(new { error = string.Join(" ", result.Errors) });
    }

    [HttpPost]
    public async Task<IActionResult> Complete([FromServices] IRazorpayGateway gateway,
        [FromForm(Name = "razorpay_order_id")] string? orderId, [FromForm(Name = "razorpay_payment_id")] string? paymentId, [FromForm(Name = "razorpay_signature")] string? signature)
    {
        var done = orderId != null && paymentId != null && signature != null && gateway.IsValidCheckout(orderId, paymentId, signature)
                   && await Mediator.Send(new CompleteOnlinePaymentCommand(orderId, paymentId));
        Toast(done ? "Payment received. Thank you! 🎉" : "We are still confirming your payment. If money was deducted, it will appear here soon.", done ? "success" : "warning");
        return RedirectToAction(nameof(Index));
    }
}

public class WorkController : CustomerController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetMyWorkQuery()));
}

public class FeedbackController : CustomerController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetMyFeedbacksQuery()));

    [HttpGet]
    public IActionResult Create() => View("Form", new FeedbackFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(FeedbackFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new CreateFeedbackCommand(vm.Rating, vm.Comment));
            Toast("Thank you for your feedback! It will appear on the website after approval. ⭐");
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
        var f = await Mediator.Send(new GetFeedbackByIdQuery(id));
        return View("Form", new FeedbackFormViewModel { Id = f.Id, Rating = f.Rating, Comment = f.Comment });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, FeedbackFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new UpdateMyFeedbackCommand(id, vm.Rating, vm.Comment));
            Toast("Feedback updated. It will be visible again after approval.");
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
        await Mediator.Send(new DeleteFeedbackCommand(id));
        Toast("Feedback deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

public class ProfileController : CustomerController
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var p = await Mediator.Send(new GetMyProfileQuery());
        return View(new ProfileViewModel { FullName = p.FullName, Email = p.Email, MobileNumber = p.MobileNumber, City = p.City });
    }

    [HttpPost]
    public async Task<IActionResult> Index(ProfileViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var result = await Mediator.Send(new UpdateProfileCommand(vm.FullName, vm.MobileNumber, vm.City));
            if (!result.Succeeded) { AddErrors(result); return View(vm); }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View(vm);
        }
        Toast("Profile updated successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var result = await Mediator.Send(new ChangePasswordCommand(vm.CurrentPassword, vm.NewPassword, vm.ConfirmPassword));
            if (!result.Succeeded) { AddErrors(result); return View(vm); }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View(vm);
        }
        Toast("Password changed successfully.");
        return RedirectToAction(nameof(Index));
    }
}
