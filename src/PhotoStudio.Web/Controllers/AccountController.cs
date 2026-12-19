using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Web.Infrastructure;
using PhotoStudio.Web.Models;

namespace PhotoStudio.Web.Controllers;

public class AccountController : AppController
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectHome();
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    /// <summary>One login form for admins and customers – the account's role decides where they land.</summary>
    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var result = await Mediator.Send(new LoginCommand(vm.Email, vm.Password, vm.RememberMe));
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(vm);
        }

        Toast($"Welcome back, {result.Value!.FullName}!");

        // Only follow ReturnUrl into the area that matches the role (e.g. a customer never lands on /Admin/...).
        var area = AreaFor(result.Value.IsAdmin || result.Value.IsManager, result.Value.IsEmployee);
        var foreignAreas = new[] { "/Admin", "/Customer", "/Employee" }.Where(a => a != "/" + area);
        if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)
            && !foreignAreas.Any(a => vm.ReturnUrl.StartsWith(a, StringComparison.OrdinalIgnoreCase)))
            return LocalRedirect(vm.ReturnUrl);

        return RedirectToAction("Index", "Dashboard", new { area });
    }

    private static string AreaFor(bool isStaff, bool isEmployee) => isStaff ? "Admin" : isEmployee ? "Employee" : "Customer";

    [HttpGet]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectHome();
        return View(new RegisterViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        try
        {
            var result = await Mediator.Send(new RegisterCustomerCommand(vm.FullName, vm.Email, vm.MobileNumber, vm.City, vm.Password, vm.ConfirmPassword));
            if (!result.Succeeded)
            {
                AddErrors(result);
                return View(vm);
            }
        }
        catch (ValidationException ex)
        {
            ModelState.AddErrors(ex);
            return View(vm);
        }

        Toast($"Welcome {vm.FullName}! Your account has been created.");
        if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)) return LocalRedirect(vm.ReturnUrl);
        return RedirectToAction("Index", "Dashboard", new { area = "Customer" });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout()
    {
        await Mediator.Send(new LogoutCommand());
        Toast("You have been logged out.", "info");
        return RedirectToAction("Index", "Home");
    }

    // ───────────── Forgot / reset password ─────────────

    [HttpGet]
    public IActionResult ForgotPassword(string? email = null) => View(new ForgotPasswordViewModel { Email = email ?? "" });

    [HttpPost, EnableRateLimiting(RateLimitPolicies.PasswordReset)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel vm, [FromServices] IWebHostEnvironment env)
    {
        if (!ModelState.IsValid) return View(vm);

        var resetPage = Url.Action(nameof(ResetPassword), "Account", null, Request.Scheme)!;
        var result = await Mediator.Send(new ForgotPasswordCommand(vm.Email, resetPage));

        // Same message whether or not the email exists, so accounts cannot be discovered through this form.
        vm.Submitted = true;
        if (env.IsDevelopment() && !result.EmailSent) vm.DevResetLink = result.ResetLink;
        return View(vm);
    }

    [HttpGet]
    public IActionResult ResetPassword(string? email = null, string? token = null)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            Toast("This reset link is invalid. Please request a new one.", "danger");
            return RedirectToAction(nameof(ForgotPassword));
        }
        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var result = await Mediator.Send(new ResetPasswordCommand(vm.Email, vm.Token, vm.NewPassword, vm.ConfirmPassword));
        if (!result.Succeeded)
        {
            AddErrors(result);
            return View(vm);
        }

        Toast("Your password has been changed. Please login with your new password.");
        return RedirectToAction(nameof(Login));
    }

    public IActionResult AccessDenied() => View();

    private IActionResult RedirectHome() =>
        RedirectToAction("Index", "Dashboard", new { area = AreaFor(User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Manager), User.IsInRole(Roles.Employee)) });
}
