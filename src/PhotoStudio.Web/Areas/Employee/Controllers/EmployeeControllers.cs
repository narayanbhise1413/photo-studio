using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Attendances;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Application.Features.EquipmentItems;
using PhotoStudio.Application.Features.Leaves;
using PhotoStudio.Application.Features.Payroll;
using PhotoStudio.Application.Features.Shoots;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Areas.Employee.Controllers;

[Area("Employee"), Authorize(Roles = Roles.Employee)]
public abstract class EmployeeAreaController : AppController
{
    /// <summary>Loads the signed-in employee for the layout. Deactivated employees get 403 (the query throws).</summary>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ViewBag.Me = await Mediator.Send(new GetMyEmployeeProfileQuery());
        await next();
    }

    /// <summary>Parses "yyyy-MM" from an &lt;input type="month"&gt;; defaults to the current month.</summary>
    protected static (int Year, int Month) ParseMonth(string? month) =>
        DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var m) ? (m.Year, m.Month) : (StudioClock.Today.Year, StudioClock.Today.Month);
}

public class DashboardController : EmployeeAreaController
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Rules = await Mediator.Send(new GetCheckInRulesQuery());
        return View(await Mediator.Send(new GetEmployeeDashboardQuery()));
    }

    [HttpPost]
    public async Task<IActionResult> CheckIn(string? note, double? latitude, double? longitude, double? accuracy, IFormFile? selfie)
    {
        var result = await Mediator.Send(new CheckInCommand(note, latitude, longitude, accuracy, selfie.ToFileUpload()));
        Toast(result.Succeeded ? $"Checked in at {StudioClock.Now:hh:mm tt}. Have a great day! 📸" : string.Join(" ", result.Errors),
            result.Succeeded ? "success" : "warning");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> CheckOut()
    {
        var result = await Mediator.Send(new CheckOutCommand());
        Toast(result.Succeeded ? $"Checked out at {StudioClock.Now:hh:mm tt}. See you tomorrow! 👋" : string.Join(" ", result.Errors),
            result.Succeeded ? "success" : "warning");
        return RedirectToAction(nameof(Index));
    }
}

public class AttendanceController : EmployeeAreaController
{
    public async Task<IActionResult> Index(string? month)
    {
        var (year, m) = ParseMonth(month);
        ViewBag.Month = new DateOnly(year, m, 1);
        return View(await Mediator.Send(new GetMyAttendanceQuery(year, m)));
    }

    public async Task<IActionResult> Calendar(string? month)
    {
        var (year, m) = ParseMonth(month);
        return View(await Mediator.Send(new GetMyCalendarQuery(year, m)));
    }
}

public class LeavesController : EmployeeAreaController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetMyLeavesQuery()));

    [HttpGet]
    public IActionResult Apply() => View(new LeaveFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Apply(LeaveFormViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var result = await Mediator.Send(new ApplyLeaveCommand(vm.Type, vm.FromDate, vm.ToDate, vm.Reason));
            if (!result.Succeeded) { AddErrors(result); return View(vm); }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View(vm);
        }
        Toast("Leave request sent. You will see the status here once the admin reviews it.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id)
    {
        var result = await Mediator.Send(new CancelMyLeaveCommand(id));
        Toast(result.Succeeded ? "Leave request cancelled." : string.Join(" ", result.Errors), result.Succeeded ? "info" : "warning");
        return RedirectToAction(nameof(Index));
    }
}

public class ShootsController : EmployeeAreaController
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Equipment = await Mediator.Send(new GetMyEquipmentQuery());
        return View(await Mediator.Send(new GetMyShootsQuery()));
    }
}

public class SalaryController : EmployeeAreaController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetMyAccountQuery()));
}

public class ProfileController : EmployeeAreaController
{
    [HttpGet]
    public IActionResult Index()
    {
        var me = (EmployeeDto)ViewBag.Me;
        return View(new EmployeeProfileViewModel { FullName = me.FullName, MobileNumber = me.MobileNumber, Employee = me });
    }

    [HttpPost]
    public async Task<IActionResult> Index(EmployeeProfileViewModel vm)
    {
        vm.Employee = (EmployeeDto)ViewBag.Me;
        if (!ModelState.IsValid) return View(vm);
        try
        {
            var result = await Mediator.Send(new UpdateMyEmployeeProfileCommand(vm.FullName, vm.MobileNumber));
            if (!result.Succeeded) { AddErrors(result); return View(vm); }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View(vm);
        }
        Toast("Profile updated.");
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
