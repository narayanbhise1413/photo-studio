using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Customers;

namespace PhotoStudio.Application.Common.Interfaces;

public interface IIdentityService
{
    Task<Result<string>> RegisterCustomerAsync(string fullName, string email, string mobileNumber, string? city, string password);
    Task<Result> SignInAsync(string email, string password, bool rememberMe);

    /// <summary>Validates credentials without creating a cookie (used for JWT / API login). Honours lockout.</summary>
    Task<Result<CustomerDto>> CheckPasswordAsync(string email, string password);
    Task<IList<string>> GetRolesAsync(string userId);
    Task SignOutAsync();
    Task<bool> IsInRoleAsync(string userId, string role);
    Task<CustomerDto?> GetUserAsync(string userId);
    Task<CustomerDto?> FindByEmailAsync(string email);
    Task<List<CustomerDto>> GetCustomersAsync(string? search);
    Task<Result> UpdateProfileAsync(string userId, string fullName, string mobileNumber, string? city);
    Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword);
    Task<Result> DeleteUserAsync(string userId);
    Task<List<StaffUserDto>> GetUsersInRoleAsync(string role);

    /// <summary>Creates a login account in the given role (used by the admin to add employees). Returns the new user id.</summary>
    Task<Result<string>> CreateUserAsync(string fullName, string email, string mobileNumber, string password, string role);

    /// <summary>Admin edit of another user's account – unlike <see cref="UpdateProfileAsync"/> it does not touch the current sign-in.</summary>
    Task<Result> UpdateAccountAsync(string userId, string fullName, string email, string mobileNumber);

    /// <summary>Admin sets a new password without knowing the old one.</summary>
    Task<Result> SetPasswordAsync(string userId, string newPassword);

    /// <summary>Disabled accounts cannot log in, and existing sessions are invalidated.</summary>
    Task<Result> SetLoginEnabledAsync(string userId, bool enabled);

    /// <summary>URL-safe password reset token, or null when no account has this email.</summary>
    Task<string?> GeneratePasswordResetTokenAsync(string email);

    /// <summary>Sets a new password using a token from <see cref="GeneratePasswordResetTokenAsync"/> and clears any lockout.</summary>
    Task<Result> ResetPasswordAsync(string email, string token, string newPassword);
}
