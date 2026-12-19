using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Customers;

namespace PhotoStudio.Infrastructure.Identity;

public class IdentityService(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager) : IIdentityService
{
    public async Task<Result<string>> RegisterCustomerAsync(string fullName, string email, string mobileNumber, string? city, string password)
    {
        if (await userManager.Users.AnyAsync(u => u.PhoneNumber == mobileNumber))
            return Result<string>.Failure("This mobile number is already registered.");

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            PhoneNumber = mobileNumber,
            City = city
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded) return Result<string>.Failure(result.Errors.Select(e => e.Description));

        await userManager.AddToRoleAsync(user, Roles.Customer);
        return Result<string>.Success(user.Id);
    }

    public async Task<Result> SignInAsync(string email, string password, bool rememberMe)
    {
        var result = await signInManager.PasswordSignInAsync(email, password, rememberMe, lockoutOnFailure: true);
        if (result.Succeeded) return Result.Success();
        if (result.IsLockedOut && await IsDisabledAsync(email)) return Result.Failure(DisabledMessage);
        if (result.IsLockedOut) return Result.Failure("Account locked after too many attempts. Try again in a few minutes.");
        return Result.Failure("Invalid email or password.");
    }

    public async Task<Result<CustomerDto>> CheckPasswordAsync(string email, string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null) return Result<CustomerDto>.Failure("Invalid email or password.");
        if (user.LockoutEnd == DateTimeOffset.MaxValue) return Result<CustomerDto>.Failure(DisabledMessage);

        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (result.Succeeded) return Result<CustomerDto>.Success(ToDto(user));
        if (result.IsLockedOut) return Result<CustomerDto>.Failure("Account locked after too many attempts. Try again in a few minutes.");
        return Result<CustomerDto>.Failure("Invalid email or password.");
    }

    public async Task<IList<string>> GetRolesAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? [] : await userManager.GetRolesAsync(user);
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();

    public async Task<bool> IsInRoleAsync(string userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user != null && await userManager.IsInRoleAsync(user, role);
    }

    public async Task<CustomerDto?> GetUserAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : ToDto(user);
    }

    public async Task<CustomerDto?> FindByEmailAsync(string email)
    {
        var user = await userManager.FindByEmailAsync(email);
        return user is null ? null : ToDto(user);
    }

    public async Task<List<CustomerDto>> GetCustomersAsync(string? search)
    {
        var customers = await userManager.GetUsersInRoleAsync(Roles.Customer);
        var query = customers.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(u =>
                u.FullName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (u.Email ?? "").Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (u.PhoneNumber ?? "").Contains(search) ||
                (u.City ?? "").Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        return query.OrderByDescending(u => u.RegisteredAt).Select(ToDto).ToList();
    }

    public async Task<Result> UpdateProfileAsync(string userId, string fullName, string mobileNumber, string? city)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Result.Failure("User not found.");

        if (await userManager.Users.AnyAsync(u => u.PhoneNumber == mobileNumber && u.Id != userId))
            return Result.Failure("This mobile number is used by another account.");

        user.FullName = fullName;
        user.PhoneNumber = mobileNumber;
        user.City = city;

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded) return Result.Failure(result.Errors.Select(e => e.Description));

        await signInManager.RefreshSignInAsync(user);
        return Result.Success();
    }

    public async Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Result.Failure("User not found.");

        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded) return Result.Failure(result.Errors.Select(e => e.Description));

        await signInManager.RefreshSignInAsync(user);
        return Result.Success();
    }

    public async Task<Result> DeleteUserAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Result.Failure("User not found.");

        var result = await userManager.DeleteAsync(user);
        return result.Succeeded ? Result.Success() : Result.Failure(result.Errors.Select(e => e.Description));
    }

    public async Task<List<StaffUserDto>> GetUsersInRoleAsync(string role) =>
        (await userManager.GetUsersInRoleAsync(role)).OrderBy(u => u.FullName)
        .Select(u => new StaffUserDto(u.Id, u.FullName, u.Email ?? "", u.PhoneNumber ?? "", u.LockoutEnd != DateTimeOffset.MaxValue)).ToList();

    public async Task<string?> GeneratePasswordResetTokenAsync(string email)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null) return null;

        // Identity tokens contain '+', '/' and '=' – encode them so they survive the URL.
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
    }

    public async Task<Result> ResetPasswordAsync(string email, string token, string newPassword)
    {
        const string invalidLink = "This reset link is invalid or has expired. Please request a new one.";
        var user = await userManager.FindByEmailAsync(email);
        if (user is null) return Result.Failure(invalidLink);

        string decoded;
        try { decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return Result.Failure(invalidLink); }

        var result = await userManager.ResetPasswordAsync(user, decoded, newPassword);
        if (!result.Succeeded)
            return Result.Failure(result.Errors.Select(e => e.Code == "InvalidToken" ? invalidLink : e.Description));

        // A successful reset also unlocks an account locked by too many failed logins.
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);
        return Result.Success();
    }

    public async Task<Result<string>> CreateUserAsync(string fullName, string email, string mobileNumber, string password, string role)
    {
        if (await userManager.Users.AnyAsync(u => u.PhoneNumber == mobileNumber))
            return Result<string>.Failure("This mobile number is already registered.");

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            PhoneNumber = mobileNumber
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded) return Result<string>.Failure(result.Errors.Select(e => e.Description));

        await userManager.AddToRoleAsync(user, role);
        return Result<string>.Success(user.Id);
    }

    public async Task<Result> UpdateAccountAsync(string userId, string fullName, string email, string mobileNumber)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Result.Failure("User not found.");

        if (await userManager.Users.AnyAsync(u => u.PhoneNumber == mobileNumber && u.Id != userId))
            return Result.Failure("This mobile number is used by another account.");
        if (await userManager.Users.AnyAsync(u => u.NormalizedEmail == userManager.NormalizeEmail(email) && u.Id != userId))
            return Result.Failure("This email is used by another account.");

        user.FullName = fullName;
        user.PhoneNumber = mobileNumber;
        user.Email = email;
        user.UserName = email;

        var result = await userManager.UpdateAsync(user);
        return result.Succeeded ? Result.Success() : Result.Failure(result.Errors.Select(e => e.Description));
    }

    public async Task<Result> SetPasswordAsync(string userId, string newPassword)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Result.Failure("User not found.");

        foreach (var validator in userManager.PasswordValidators)
        {
            var check = await validator.ValidateAsync(userManager, user, newPassword);
            if (!check.Succeeded) return Result.Failure(check.Errors.Select(e => e.Description));
        }

        await userManager.RemovePasswordAsync(user);
        var result = await userManager.AddPasswordAsync(user, newPassword);
        return result.Succeeded ? Result.Success() : Result.Failure(result.Errors.Select(e => e.Description));
    }

    public async Task<Result> SetLoginEnabledAsync(string userId, bool enabled)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null) return Result.Failure("User not found.");

        await userManager.SetLockoutEnabledAsync(user, true);
        await userManager.SetLockoutEndDateAsync(user, enabled ? null : DateTimeOffset.MaxValue);
        await userManager.UpdateSecurityStampAsync(user); // signs the user out of existing sessions
        return Result.Success();
    }

    private const string DisabledMessage = "Your account has been deactivated. Please contact the studio.";

    private async Task<bool> IsDisabledAsync(string email) =>
        (await userManager.FindByEmailAsync(email))?.LockoutEnd == DateTimeOffset.MaxValue;

    private static CustomerDto ToDto(ApplicationUser u) =>
        new(u.Id, u.FullName, u.Email ?? "", u.PhoneNumber ?? "", u.City, u.RegisteredAt);
}
