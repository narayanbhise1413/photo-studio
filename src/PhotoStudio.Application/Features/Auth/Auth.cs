using FluentValidation;
using MediatR;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Application.Features.Auth;

public record AuthTokenDto(string AccessToken, string TokenType, DateTime ExpiresAt, string UserId, string FullName, string Email, IReadOnlyList<string> Roles);

/// <summary>API login: validates email + password and returns a JWT access token.</summary>
public record GetTokenCommand(string Email, string Password) : IRequest<Result<AuthTokenDto>>;

public class GetTokenCommandValidator : AbstractValidator<GetTokenCommand>
{
    public GetTokenCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class GetTokenCommandHandler(IIdentityService identity, IJwtTokenGenerator tokens) : IRequestHandler<GetTokenCommand, Result<AuthTokenDto>>
{
    public async Task<Result<AuthTokenDto>> Handle(GetTokenCommand r, CancellationToken ct)
    {
        var check = await identity.CheckPasswordAsync(r.Email.Trim(), r.Password);
        if (!check.Succeeded) return Result<AuthTokenDto>.Failure(check.Errors);

        var user = check.Value!;
        var roles = await identity.GetRolesAsync(user.Id);
        return Result<AuthTokenDto>.Success(tokens.Generate(user.Id, user.Email, user.FullName, roles));
    }
}
