using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Infrastructure.Services;

/// <summary>Reads the signed-in user from the current request – works for both cookie (MVC) and JWT (API) logins.</summary>
public class CurrentUserService(IHttpContextAccessor accessor) : ICurrentUserService
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;

    public string? UserId => User?.FindFirstValue(ClaimTypes.NameIdentifier);
    public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;
    public bool IsAdmin => User?.IsInRole(Roles.Admin) ?? false;
    public bool IsStaff => IsAdmin || (User?.IsInRole(Roles.Manager) ?? false);
}
