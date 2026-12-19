using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Application.Features.Customers;

public record CustomerDto(string Id, string FullName, string Email, string MobileNumber, string? City, DateTime RegisteredAt)
{
    public int InquiryCount { get; init; }
    public int FeedbackCount { get; init; }
}

// ───────────── Auth commands ─────────────

/// <param name="SignIn">true for the MVC site (cookie login after register); false for the API, which issues a JWT instead.</param>
public record RegisterCustomerCommand(string FullName, string Email, string MobileNumber, string? City, string Password, string ConfirmPassword,
    bool SignIn = true) : IRequest<Result>;

public class RegisterCustomerCommandValidator : AbstractValidator<RegisterCustomerCommand>
{
    public RegisterCustomerCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.City).MaximumLength(80);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6);
        RuleFor(x => x.ConfirmPassword).Equal(x => x.Password).WithMessage("Passwords do not match.");
    }
}

public class RegisterCustomerCommandHandler(IIdentityService identity, IWhatsAppService whatsApp, IOptions<StudioSettings> studio,
    ILogger<RegisterCustomerCommandHandler> logger) : IRequestHandler<RegisterCustomerCommand, Result>
{
    public async Task<Result> Handle(RegisterCustomerCommand r, CancellationToken ct)
    {
        var result = await identity.RegisterCustomerAsync(r.FullName.Trim(), r.Email.Trim(), r.MobileNumber.Trim(), r.City, r.Password);
        if (!result.Succeeded) return result;

        if (r.SignIn) await identity.SignInAsync(r.Email.Trim(), r.Password, false);

        try
        {
            await whatsApp.SendMessageAsync(r.MobileNumber,
                $"Welcome to *{studio.Value.Name}*, {r.FullName}! 🎉\nYour account is ready. You can now send booking inquiries and share your feedback.", ct);
            await whatsApp.SendMessageAsync(whatsApp.AdminNumber, $"🆕 New customer registered: {r.FullName} ({r.MobileNumber})", ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WhatsApp welcome message failed");
        }

        return Result.Success();
    }
}

public record LoginResult(string UserId, string FullName, bool IsAdmin, bool IsEmployee, bool IsManager);

public record LoginCommand(string Email, string Password, bool RememberMe) : IRequest<Result<LoginResult>>;

public class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class LoginCommandHandler(IIdentityService identity) : IRequestHandler<LoginCommand, Result<LoginResult>>
{
    public async Task<Result<LoginResult>> Handle(LoginCommand r, CancellationToken ct)
    {
        var signIn = await identity.SignInAsync(r.Email.Trim(), r.Password, r.RememberMe);
        if (!signIn.Succeeded) return Result<LoginResult>.Failure(signIn.Errors);

        var user = await identity.FindByEmailAsync(r.Email.Trim());
        if (user is null) return Result<LoginResult>.Failure("User not found.");

        var roles = await identity.GetRolesAsync(user.Id);
        return Result<LoginResult>.Success(new LoginResult(user.Id, user.FullName, roles.Contains(Roles.Admin), roles.Contains(Roles.Employee), roles.Contains(Roles.Manager)));
    }
}

public record LogoutCommand : IRequest;

public class LogoutCommandHandler(IIdentityService identity) : IRequestHandler<LogoutCommand>
{
    public Task Handle(LogoutCommand r, CancellationToken ct) => identity.SignOutAsync();
}

// ───────────── Profile ─────────────

public record GetMyProfileQuery : IRequest<CustomerDto>;

public class GetMyProfileQueryHandler(IIdentityService identity, ICurrentUserService user) : IRequestHandler<GetMyProfileQuery, CustomerDto>
{
    public async Task<CustomerDto> Handle(GetMyProfileQuery r, CancellationToken ct) =>
        await identity.GetUserAsync(user.UserId ?? "") ?? throw new ForbiddenAccessException();
}

public record UpdateProfileCommand(string FullName, string MobileNumber, string? City) : IRequest<Result>;

public class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.City).MaximumLength(80);
    }
}

public class UpdateProfileCommandHandler(IIdentityService identity, ICurrentUserService user) : IRequestHandler<UpdateProfileCommand, Result>
{
    public Task<Result> Handle(UpdateProfileCommand r, CancellationToken ct) =>
        identity.UpdateProfileAsync(user.UserId ?? "", r.FullName.Trim(), r.MobileNumber.Trim(), r.City);
}

public record ChangePasswordCommand(string CurrentPassword, string NewPassword, string ConfirmPassword) : IRequest<Result>;

public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6);
        RuleFor(x => x.ConfirmPassword).Equal(x => x.NewPassword).WithMessage("Passwords do not match.");
    }
}

public class ChangePasswordCommandHandler(IIdentityService identity, ICurrentUserService user) : IRequestHandler<ChangePasswordCommand, Result>
{
    public Task<Result> Handle(ChangePasswordCommand r, CancellationToken ct) =>
        identity.ChangePasswordAsync(user.UserId ?? "", r.CurrentPassword, r.NewPassword);
}

// ───────────── Forgot / reset password ─────────────

/// <param name="ResetPageUrl">Absolute URL of the reset page; email and token are appended as query string.</param>
public record ForgotPasswordCommand(string Email, string ResetPageUrl) : IRequest<ForgotPasswordResult>;

/// <param name="EmailSent">True when the reset email was delivered.</param>
/// <param name="ResetLink">The generated link (null when no account has this email). Never show it to users outside development.</param>
public record ForgotPasswordResult(bool EmailSent, string? ResetLink);

public class ForgotPasswordCommandValidator : AbstractValidator<ForgotPasswordCommand>
{
    public ForgotPasswordCommandValidator() => RuleFor(x => x.Email).NotEmpty().EmailAddress();
}

public class ForgotPasswordCommandHandler(IIdentityService identity, IEmailService email, IOptions<StudioSettings> studio,
    ILogger<ForgotPasswordCommandHandler> logger) : IRequestHandler<ForgotPasswordCommand, ForgotPasswordResult>
{
    public async Task<ForgotPasswordResult> Handle(ForgotPasswordCommand r, CancellationToken ct)
    {
        var address = r.Email.Trim();
        var user = await identity.FindByEmailAsync(address);
        var token = user is null ? null : await identity.GeneratePasswordResetTokenAsync(address);
        if (user is null || token is null)
        {
            logger.LogInformation("Password reset requested for unknown email {Email}", address);
            return new ForgotPasswordResult(false, null);
        }

        var link = $"{r.ResetPageUrl}?email={Uri.EscapeDataString(address)}&token={Uri.EscapeDataString(token)}";
        var name = studio.Value.Name;
        var body = $"""
            <p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>
            <p>We received a request to reset your <b>{name}</b> password. Click the button below to choose a new one:</p>
            <p><a href="{link}" style="background:#c8a165;color:#111;padding:10px 18px;border-radius:6px;text-decoration:none;font-weight:600">Reset password</a></p>
            <p>This link expires in 1 hour. If you did not ask for this, you can ignore this email.</p>
            <p>– {name}</p>
            """;

        var sent = await email.SendAsync(address, $"Reset your {name} password", body, ct);
        if (!sent) logger.LogWarning("Password reset email not sent (SMTP not configured or failed). Reset link for {Email}: {Link}", address, link);
        return new ForgotPasswordResult(sent, link);
    }
}

public record ResetPasswordCommand(string Email, string Token, string NewPassword, string ConfirmPassword) : IRequest<Result>;

public class ResetPasswordCommandValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Token).NotEmpty().WithMessage("The reset link is invalid.");
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6);
        RuleFor(x => x.ConfirmPassword).Equal(x => x.NewPassword).WithMessage("Passwords do not match.");
    }
}

public class ResetPasswordCommandHandler(IIdentityService identity) : IRequestHandler<ResetPasswordCommand, Result>
{
    public Task<Result> Handle(ResetPasswordCommand r, CancellationToken ct) =>
        identity.ResetPasswordAsync(r.Email.Trim(), r.Token, r.NewPassword);
}

// ───────────── Admin: customers ─────────────

public record GetCustomersQuery(string? Search = null) : IRequest<List<CustomerDto>>;

public class GetCustomersQueryHandler(IIdentityService identity, IApplicationDbContext db) : IRequestHandler<GetCustomersQuery, List<CustomerDto>>
{
    public async Task<List<CustomerDto>> Handle(GetCustomersQuery r, CancellationToken ct)
    {
        var customers = await identity.GetCustomersAsync(r.Search);
        var inquiries = await db.Inquiries.GroupBy(i => i.CustomerId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var feedbacks = await db.Feedbacks.GroupBy(f => f.CustomerId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        return customers.Select(c => c with
        {
            InquiryCount = inquiries.GetValueOrDefault(c.Id),
            FeedbackCount = feedbacks.GetValueOrDefault(c.Id)
        }).ToList();
    }
}

/// <summary>Deletes a customer account together with their inquiries and feedback.</summary>
public record DeleteCustomerCommand(string Id) : IRequest<Result>;

public class DeleteCustomerCommandHandler(IIdentityService identity, IApplicationDbContext db) : IRequestHandler<DeleteCustomerCommand, Result>
{
    public async Task<Result> Handle(DeleteCustomerCommand r, CancellationToken ct)
    {
        if (await identity.IsInRoleAsync(r.Id, Roles.Admin)) return Result.Failure("Admin accounts cannot be deleted here.");

        db.Inquiries.RemoveRange(db.Inquiries.Where(i => i.CustomerId == r.Id));
        db.Feedbacks.RemoveRange(db.Feedbacks.Where(f => f.CustomerId == r.Id));
        await db.SaveChangesAsync(ct);

        return await identity.DeleteUserAsync(r.Id);
    }
}
