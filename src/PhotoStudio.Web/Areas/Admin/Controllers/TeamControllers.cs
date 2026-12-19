using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Attendances;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Application.Features.Leaves;
using PhotoStudio.Application.Features.Payroll;
using PhotoStudio.Domain.Enums;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Areas.Admin.Controllers;

// ───────────── Employees ─────────────

[Authorize(Roles = Roles.Admin)]
public class EmployeesController : AdminController
{
    public async Task<IActionResult> Index(string? search, int? departmentId) => View(new AdminEmployeesViewModel
    {
        Search = search,
        DepartmentId = departmentId,
        Employees = await Mediator.Send(new GetEmployeesQuery(search, departmentId)),
        Departments = await DepartmentOptionsAsync(departmentId)
    });

    [HttpGet]
    public async Task<IActionResult> Create() =>
        View("Form", new EmployeeFormViewModel { Departments = await DepartmentOptionsAsync(null) });

    [HttpPost]
    public async Task<IActionResult> Create(EmployeeFormViewModel vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Password)) ModelState.AddModelError(nameof(vm.Password), "Please set a password for the employee's login.");
        if (!ModelState.IsValid) return await Redisplay(vm);
        try
        {
            var result = await Mediator.Send(new CreateEmployeeCommand(vm.FullName, vm.Email, vm.MobileNumber, vm.Password!,
                vm.DepartmentId, vm.Designation, vm.JoiningDate, vm.ShiftStart, vm.ShiftEnd, vm.MonthlySalary));
            if (!result.Succeeded) { AddErrors(result); return await Redisplay(vm); }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return await Redisplay(vm);
        }
        Toast($"Employee \"{vm.FullName}\" created. They can now login with {vm.Email}.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var e = await Mediator.Send(new GetEmployeeByIdQuery(id));
        return View("Form", new EmployeeFormViewModel
        {
            Id = e.Id, EmployeeCode = e.EmployeeCode, FullName = e.FullName, Email = e.Email, MobileNumber = e.MobileNumber,
            DepartmentId = e.DepartmentId, Designation = e.Designation, JoiningDate = e.JoiningDate,
            ShiftStart = e.ShiftStart, ShiftEnd = e.ShiftEnd, IsActive = e.IsActive, MonthlySalary = e.MonthlySalary,
            Departments = await DepartmentOptionsAsync(e.DepartmentId)
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, EmployeeFormViewModel vm)
    {
        ModelState.Remove(nameof(vm.Password));
        if (!ModelState.IsValid) return await Redisplay(vm);
        try
        {
            var result = await Mediator.Send(new UpdateEmployeeCommand(id, vm.FullName, vm.Email, vm.MobileNumber,
                vm.DepartmentId, vm.Designation, vm.JoiningDate, vm.ShiftStart, vm.ShiftEnd, vm.IsActive, vm.MonthlySalary));
            if (!result.Succeeded) { AddErrors(result); return await Redisplay(vm); }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return await Redisplay(vm);
        }
        Toast("Employee updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(int id, string? newPassword)
    {
        var result = await Mediator.Send(new ResetEmployeePasswordCommand(id, newPassword ?? ""));
        Toast(result.Succeeded ? "Password changed. Share the new password with the employee." : string.Join(" ", result.Errors),
            result.Succeeded ? "success" : "danger");
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var active = await Mediator.Send(new ToggleEmployeeActiveCommand(id));
        Toast(active ? "Employee activated – they can login again." : "Employee deactivated – they can no longer login.", active ? "success" : "info");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await Mediator.Send(new DeleteEmployeeCommand(id));
        Toast(result.Succeeded ? "Employee deleted." : string.Join(" ", result.Errors), result.Succeeded ? "info" : "danger");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Redisplay(EmployeeFormViewModel vm)
    {
        vm.Departments = await DepartmentOptionsAsync(vm.DepartmentId);
        return View("Form", vm);
    }

    private async Task<List<SelectListItem>> DepartmentOptionsAsync(int? selected) =>
        (await Mediator.Send(new GetDepartmentsQuery()))
        .Where(d => d.IsActive || d.Id == selected)
        .Select(d => new SelectListItem(d.Name, d.Id.ToString(), d.Id == selected)).ToList();
}

// ───────────── Departments ─────────────

[Authorize(Roles = Roles.Admin)]
public class DepartmentsController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetDepartmentsQuery()));

    [HttpGet]
    public IActionResult Create() => View("Form", new DepartmentFormViewModel());

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var d = await Mediator.Send(new GetDepartmentByIdQuery(id));
        return View("Form", new DepartmentFormViewModel { Id = d.Id, Name = d.Name, Description = d.Description, IsActive = d.IsActive });
    }

    [HttpPost]
    public Task<IActionResult> Create(DepartmentFormViewModel vm) => Save(null, vm);

    [HttpPost]
    public Task<IActionResult> Edit(int id, DepartmentFormViewModel vm) => Save(id, vm);

    private async Task<IActionResult> Save(int? id, DepartmentFormViewModel vm)
    {
        if (!ModelState.IsValid) return View("Form", vm);
        try
        {
            await Mediator.Send(new SaveDepartmentCommand(id, vm.Name, vm.Description, vm.IsActive));
            Toast(id is null ? $"Department \"{vm.Name}\" created." : "Department updated.");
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
        await Mediator.Send(new DeleteDepartmentCommand(id));
        Toast("Department deleted. Its employees are now without a department.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Attendance approval ─────────────

public class AttendanceController : AdminController
{
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, int? employeeId, AttendanceStatus? status, int page = 1)
    {
        var employees = await Mediator.Send(new GetEmployeesQuery());
        return View(new AdminAttendanceViewModel
        {
            From = from, To = to, EmployeeId = employeeId, Status = status,
            Items = await Mediator.Send(new GetAttendancesQuery(from, to, employeeId, status, page)),
            Employees = employees.Select(e => new SelectListItem($"{e.FullName} ({e.EmployeeCode})", e.Id.ToString(), e.Id == employeeId)).ToList()
        });
    }

    [HttpPost]
    public async Task<IActionResult> Review(int id, bool approve, string? remark)
    {
        await Mediator.Send(new ReviewAttendanceCommand(id, approve, remark));
        Toast(approve ? "Attendance approved." : "Attendance rejected.", approve ? "success" : "info");
        return Back();
    }

    [HttpPost]
    public async Task<IActionResult> ApproveSelected(List<int> ids)
    {
        if (ids.Count == 0) Toast("No attendance selected.", "warning");
        else Toast($"{await Mediator.Send(new ApproveAttendancesCommand(ids))} attendance record(s) approved.");
        return Back();
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteAttendanceCommand(id));
        Toast("Attendance removed.", "info");
        return Back();
    }

    public async Task<IActionResult> Selfie(int id)
    {
        var path = await Mediator.Send(new GetSelfieQuery(id));
        return PhysicalFile(path, Ui.ImageType(path));
    }

    [HttpGet, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Rules() => View(await Mediator.Send(new GetCheckInRulesQuery()));

    [HttpPost, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Rules(bool requireSelfie, bool requireLocation, double? latitude, double? longitude, int radiusMeters)
    {
        await Mediator.Send(new SaveCheckInRulesCommand(requireSelfie, requireLocation, latitude, longitude, radiusMeters));
        Toast("Check-in rules saved.");
        return RedirectToAction(nameof(Rules));
    }

    private IActionResult Back() => Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
}

// ───────────── Leave approval ─────────────

public class LeavesController : AdminController
{
    public async Task<IActionResult> Index(LeaveStatus? status)
    {
        ViewBag.Status = status;
        return View(await Mediator.Send(new GetLeavesQuery(status)));
    }

    [HttpPost]
    public async Task<IActionResult> Review(int id, bool approve, string? remark)
    {
        await Mediator.Send(new ReviewLeaveCommand(id, approve, remark));
        Toast(approve ? "Leave approved." : "Leave rejected.", approve ? "success" : "info");
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } r ? r : Url.Action(nameof(Index))!);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteLeaveCommand(id));
        Toast("Leave request deleted.", "info");
        return RedirectToAction(nameof(Index));
    }
}

// ───────────── Salary & payments ─────────────

[Authorize(Roles = Roles.Admin)]
public class PayrollController : AdminController
{
    public async Task<IActionResult> Index() => View(await Mediator.Send(new GetPayrollOverviewQuery()));

    /// <param name="month">yyyy-MM for the salary suggestion; defaults to last month (salary is usually paid after the month ends).</param>
    public async Task<IActionResult> Account(int id, string? month)
    {
        var m = DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var parsed) ? parsed : StudioClock.Today.AddMonths(-1);
        return View(new PayrollAccountViewModel
        {
            Account = await Mediator.Send(new GetEmployeeAccountQuery(id)),
            Suggestion = await Mediator.Send(new GetSalarySuggestionQuery(id, m.Year, m.Month))
        });
    }

    [HttpPost]
    public async Task<IActionResult> AddEntry(TransactionFormViewModel form)
    {
        DateOnly? forMonth = DateOnly.TryParseExact((form.SalaryMonth ?? "") + "-01", "yyyy-MM-dd", out var m) ? m : null;
        if (!ModelState.IsValid)
        {
            Toast(string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)), "danger");
            return RedirectToAction(nameof(Account), new { id = form.EmployeeId, month = form.SalaryMonth });
        }

        var result = await Mediator.Send(new AddTransactionCommand(form.EmployeeId, form.Date, form.Type, form.Amount, form.Mode, forMonth, form.Note));
        if (result.Succeeded)
            Toast(PayrollRules.IsEarning(form.Type) || form.Type == TransactionType.Deduction
                ? $"{Ui.Words(form.Type)} of {Ui.Money(form.Amount)} added."
                : $"{Ui.Words(form.Type)} of {Ui.Money(form.Amount)} recorded. 💰");
        else
            Toast(string.Join(" ", result.Errors), "danger");
        return RedirectToAction(nameof(Account), new { id = form.EmployeeId, month = form.SalaryMonth });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var employeeId = await Mediator.Send(new DeleteTransactionCommand(id));
        Toast("Entry deleted.", "info");
        return RedirectToAction(nameof(Account), new { id = employeeId });
    }

    public async Task<IActionResult> Csv(int id)
    {
        var a = await Mediator.Send(new GetEmployeeAccountQuery(id));
        var csv = new StringBuilder("Date,Type,For Month,Mode,Note,Earned,Paid / Deducted,Balance Due\n");
        foreach (var l in Enumerable.Reverse(a.Lines))
            csv.AppendLine($"{l.Date:yyyy-MM-dd},{Ui.Words(l.Type)},{l.ForMonth:MMM yyyy},{(l.Mode is { } mode ? Ui.Words(mode) : "")},\"{l.Note?.Replace("\"", "\"\"")}\"," +
                           $"{(l.IsEarning ? l.Amount : 0)},{(l.IsEarning ? 0 : l.Amount)},{l.Balance}");
        csv.AppendLine($",,,,Total,{a.Totals.Earned},{a.Totals.Paid + a.Totals.Deducted},{a.Totals.Due}");
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv", $"salary-{a.Employee.EmployeeCode}-{StudioClock.Today:yyyy-MM-dd}.csv");
    }
}

// ───────────── Reports ─────────────

public class ReportsController : AdminController
{
    public IActionResult Index() => RedirectToAction(nameof(Daily));

    public async Task<IActionResult> Daily(DateOnly? date) =>
        View(await Mediator.Send(new GetDailyReportQuery(date ?? StudioClock.Today)));

    /// <param name="month">yyyy-MM (from an &lt;input type="month"&gt;); defaults to the current month.</param>
    public async Task<IActionResult> Monthly(string? month) => View(await Mediator.Send(MonthQuery(month)));

    public async Task<IActionResult> MonthlyCsv(string? month)
    {
        var report = await Mediator.Send(MonthQuery(month));
        var csv = new StringBuilder("Code,Name,Department,Working Days,Present,Late,Pending,Leave,Absent,Attendance %,Hours\n");
        foreach (var row in report.Rows)
        {
            var (e, s) = (row.Employee, row.Summary);
            csv.AppendLine($"{e.EmployeeCode},\"{e.FullName}\",\"{e.DepartmentName}\",{s.WorkingDays},{s.Present},{s.Late},{s.Pending},{s.Leave},{s.Absent},{s.AttendancePercent},{s.Hours}");
        }
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(),
            "text/csv", $"attendance-{report.Year}-{report.Month:D2}.csv");
    }

    private static GetMonthlyReportQuery MonthQuery(string? month)
    {
        var today = StudioClock.Today;
        return DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", out var m)
            ? new GetMonthlyReportQuery(m.Year, m.Month)
            : new GetMonthlyReportQuery(today.Year, today.Month);
    }
}
