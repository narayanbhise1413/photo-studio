using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PhotoStudio.Api.Contracts;
using PhotoStudio.Api.Infrastructure;
using PhotoStudio.Application.Features.Auth;
using PhotoStudio.Application.Features.Customers;

namespace PhotoStudio.Api.Controllers;

[Route("api/auth")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public class AuthController : ApiControllerBase
{
    /// <summary>Registers a new customer and returns a JWT access token.</summary>
    [HttpPost("register")]
    [ProducesResponseType<AuthTokenDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AuthTokenDto>> Register(RegisterRequest request)
    {
        var result = await Mediator.Send(new RegisterCustomerCommand(request.FullName, request.Email, request.MobileNumber,
            request.City, request.Password, request.ConfirmPassword, SignIn: false));
        if (!result.Succeeded) return Failure(result);

        var token = await Mediator.Send(new GetTokenCommand(request.Email, request.Password));
        return token.Succeeded ? Ok(token.Value) : Failure(token);
    }

    /// <summary>Exchanges email + password for a JWT access token (send it as "Authorization: Bearer {token}").</summary>
    [HttpPost("login")]
    [ProducesResponseType<AuthTokenDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthTokenDto>> Login(LoginRequest request)
    {
        var result = await Mediator.Send(new GetTokenCommand(request.Email, request.Password));
        return result.Succeeded
            ? Ok(result.Value)
            : Problem(title: "Login failed.", detail: string.Join(" ", result.Errors), statusCode: StatusCodes.Status401Unauthorized);
    }
}

[Route("api/profile")]
[Authorize]
public class ProfileController : ApiControllerBase
{
    /// <summary>The signed-in user's profile.</summary>
    [HttpGet]
    public async Task<ActionResult<CustomerDto>> Get() => await Mediator.Send(new GetMyProfileQuery());

    [HttpPut]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(UpdateProfileCommand command)
    {
        var result = await Mediator.Send(command);
        return result.Succeeded ? NoContent() : Failure(result);
    }

    [HttpPut("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword(ChangePasswordCommand command)
    {
        var result = await Mediator.Send(command);
        return result.Succeeded ? NoContent() : Failure(result);
    }
}
