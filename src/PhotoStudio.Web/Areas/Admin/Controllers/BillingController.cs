using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Billing;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Domain.Enums;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Areas.Admin.Controllers;

/// <summary>Customer payments: what each customer has to pay, has paid and still owes.</summary>
[Authorize(Roles = Roles.Admin)]
public class BillingController(IWhatsAppService whatsApp, IOptions<StudioSettings> studio) : AdminController
{
    public async Task<IActionResult> Index(string? search, BillStatus? status) => View(new AdminBillsViewModel
    {
        Search = search,
        Status = status,
        Overview = await Mediator.Send(new GetBillsQuery(search, status))
    });

    public async Task<IActionResult> Details(int id)
    {
        var details = await Mediator.Send(new GetBillQuery(id));
        var b = details.Bill;
        ViewBag.ReminderLink = whatsApp.BuildChatLink(b.MobileNumber,
            $"Hi {b.CustomerName},\n{b.Title} – payment details:\nTotal: {Ui.Money(b.Net)}\nPaid: {Ui.Money(b.Paid)}\n*Remaining: {Ui.Money(b.Remaining)}*\n\nThank you!\n{studio.Value.Name}");
        return View(details);
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? inquiryId)
    {
        var vm = new BillFormViewModel();
        if (inquiryId is { } id)
        {
            if (await Mediator.Send(new GetBillIdForInquiryQuery(id)) is { } billId) return RedirectToAction(nameof(Details), new { id = billId });

            var i = await Mediator.Send(new GetInquiryByIdQuery(id));
            vm = new BillFormViewModel
            {
                InquiryId = i.Id, CustomerId = i.CustomerId, CustomerName = i.CustomerName, MobileNumber = i.MobileNumber,
                Title = i.ServiceName ?? "Photography", EventDate = i.EventDate is { } d ? DateOnly.FromDateTime(d) : null
            };
        }
        return await Form(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var b = (await Mediator.Send(new GetBillQuery(id))).Bill;
        return await Form(new BillFormViewModel
        {
            Id = b.Id, InquiryId = b.InquiryId, CustomerId = b.CustomerId, CustomerName = b.CustomerName, MobileNumber = b.MobileNumber,
            Title = b.Title, EventDate = b.EventDate, TotalAmount = b.TotalAmount, Discount = b.Discount, Note = b.Note
        });
    }

    [HttpPost]
    public Task<IActionResult> Create(BillFormViewModel vm) => Save(null, vm);

    [HttpPost]
    public Task<IActionResult> Edit(int id, BillFormViewModel vm) => Save(id, vm);

    private async Task<IActionResult> Save(int? id, BillFormViewModel vm)
    {
        if (!ModelState.IsValid) return await Form(vm);
        try
        {
            var result = await Mediator.Send(new SaveBillCommand(id, vm.CustomerId, vm.InquiryId, vm.CustomerName, vm.MobileNumber, vm.Title,
                vm.EventDate, vm.TotalAmount, vm.Discount, vm.Note, id is null ? vm.Advance : 0, vm.AdvanceMode));
            if (result.Succeeded)
            {
                Toast(id is null ? "Customer bill created." : "Bill updated.");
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
    public async Task<IActionResult> AddPayment(int id, DateOnly date, decimal amount, PaymentMode mode, string? note)
    {
        try
        {
            var result = await Mediator.Send(new AddCustomerPaymentCommand(id, date, amount, mode, note));
            Toast(result.Succeeded ? $"Payment of {Ui.Money(amount)} received. 💰" : string.Join(" ", result.Errors), result.Succeeded ? "success" : "danger");
        }
        catch (ValidationException ex)
        {
            Toast(string.Join(" ", ex.Errors.SelectMany(e => e.Value)), "danger");
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> DeletePayment(int id)
    {
        var billId = await Mediator.Send(new DeleteCustomerPaymentCommand(id));
        Toast("Payment deleted.", "info");
        return RedirectToAction(nameof(Details), new { id = billId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await Mediator.Send(new DeleteBillCommand(id));
        if (!result.Succeeded)
        {
            Toast(string.Join(" ", result.Errors), "danger");
            return RedirectToAction(nameof(Details), new { id });
        }
        Toast("Bill deleted.", "info");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Form(BillFormViewModel vm)
    {
        vm.Customers = (await Mediator.Send(new GetCustomersQuery())).OrderBy(c => c.FullName).ToList();
        return View("Form", vm);
    }
}
