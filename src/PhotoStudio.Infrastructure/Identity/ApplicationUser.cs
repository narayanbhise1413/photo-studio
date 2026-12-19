using Microsoft.AspNetCore.Identity;

namespace PhotoStudio.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public string? City { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
}
