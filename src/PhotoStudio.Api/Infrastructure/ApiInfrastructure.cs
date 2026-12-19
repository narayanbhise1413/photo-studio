using MediatR;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Api.Infrastructure;

/// <summary>Base API controller: MediatR access + helpers that turn a failed <see cref="Result"/> into a 400 problem.</summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    private ISender? _mediator;
    protected ISender Mediator => _mediator ??= HttpContext.RequestServices.GetRequiredService<ISender>();

    protected ActionResult Failure(Result result) =>
        ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["general"] = result.Errors })
        {
            Title = "The request could not be completed.",
            Status = StatusCodes.Status400BadRequest
        });
}

public static class FormFileExtensions
{
    public static FileUpload? ToFileUpload(this IFormFile? file) =>
        file is null || file.Length == 0 ? null : new FileUpload(file.OpenReadStream(), file.FileName, file.ContentType, file.Length);
}

/// <summary>
/// Maps application exceptions to RFC 7807 problem responses:
/// validation / bad image → 400, not found → 404, forbidden → 403. Anything else falls through to the default 500.
/// </summary>
public class ApiExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? details = exception switch
        {
            ValidationException ex => new ValidationProblemDetails(ex.Errors)
            {
                Title = "One or more validation errors occurred.",
                Status = StatusCodes.Status400BadRequest
            },
            InvalidOperationException ex when ex.Message.Contains("image", StringComparison.OrdinalIgnoreCase) =>
                new ProblemDetails { Title = "Invalid image.", Detail = ex.Message, Status = StatusCodes.Status400BadRequest },
            NotFoundException ex =>
                new ProblemDetails { Title = "Resource not found.", Detail = ex.Message, Status = StatusCodes.Status404NotFound },
            ForbiddenAccessException ex =>
                new ProblemDetails { Title = "Forbidden.", Detail = ex.Message, Status = StatusCodes.Status403Forbidden },
            _ => null
        };

        if (details is null) return false;

        httpContext.Response.StatusCode = details.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = details,
            Exception = exception
        });
    }
}
