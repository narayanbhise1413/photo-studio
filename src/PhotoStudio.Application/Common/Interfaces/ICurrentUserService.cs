namespace PhotoStudio.Application.Common.Interfaces;

public interface ICurrentUserService
{
    string? UserId { get; }
    bool IsAuthenticated { get; }
    bool IsAdmin { get; }

    /// <summary>Admin or manager.</summary>
    bool IsStaff { get; }
}
