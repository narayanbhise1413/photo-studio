using FluentValidation;
using MediatR;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;

namespace PhotoStudio.Application.Features.Managers;

public record GetManagersQuery : IRequest<List<StaffUserDto>>;

public class GetManagersQueryHandler(IIdentityService identity) : IRequestHandler<GetManagersQuery, List<StaffUserDto>>
{
    public Task<List<StaffUserDto>> Handle(GetManagersQuery r, CancellationToken ct) => identity.GetUsersInRoleAsync(Roles.Manager);
}

public record CreateManagerCommand(string FullName, string Email, string MobileNumber, string Password) : IRequest<Result<string>>;

public class CreateManagerCommandValidator : AbstractValidator<CreateManagerCommand>
{
    public CreateManagerCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6);
    }
}

public class CreateManagerCommandHandler(IIdentityService identity) : IRequestHandler<CreateManagerCommand, Result<string>>
{
    public Task<Result<string>> Handle(CreateManagerCommand r, CancellationToken ct) =>
        identity.CreateUserAsync(r.FullName.Trim(), r.Email.Trim(), r.MobileNumber.Trim(), r.Password, Roles.Manager);
}

public enum ManagerAction
{
    Enable,
    Disable,
    ResetPassword,
    Delete
}

public record ManageManagerCommand(string Id, ManagerAction Action, string? Password = null) : IRequest<Result>;

public class ManageManagerCommandHandler(IIdentityService identity) : IRequestHandler<ManageManagerCommand, Result>
{
    public async Task<Result> Handle(ManageManagerCommand r, CancellationToken ct)
    {
        // This page must never change an admin, customer or employee account.
        if (!await identity.IsInRoleAsync(r.Id, Roles.Manager)) throw new NotFoundException("Manager", r.Id);
        return r.Action switch
        {
            ManagerAction.Enable => await identity.SetLoginEnabledAsync(r.Id, true),
            ManagerAction.Disable => await identity.SetLoginEnabledAsync(r.Id, false),
            ManagerAction.ResetPassword => await identity.SetPasswordAsync(r.Id, r.Password ?? ""),
            _ => await identity.DeleteUserAsync(r.Id)
        };
    }
}
