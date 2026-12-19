using PhotoStudio.Application.Features.Auth;

namespace PhotoStudio.Application.Common.Interfaces;

/// <summary>Creates signed JWT access tokens for API clients (mobile app, React, Postman...).</summary>
public interface IJwtTokenGenerator
{
    AuthTokenDto Generate(string userId, string email, string fullName, IEnumerable<string> roles);
}
