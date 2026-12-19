using FluentValidation.Results;

namespace PhotoStudio.Application.Common.Exceptions;

public class NotFoundException(string name, object key)
    : Exception($"{name} ({key}) was not found.");

public class ForbiddenAccessException()
    : Exception("You are not allowed to perform this action.");

public class ValidationException : Exception
{
    public ValidationException(IEnumerable<ValidationFailure> failures)
        : base("One or more validation failures have occurred.")
    {
        Errors = failures
            .GroupBy(e => e.PropertyName, e => e.ErrorMessage)
            .ToDictionary(g => g.Key, g => g.ToArray());
    }

    public ValidationException(string property, string error)
        : base(error)
    {
        Errors = new Dictionary<string, string[]> { [property] = [error] };
    }

    public IDictionary<string, string[]> Errors { get; }
}
