using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Employees;

public record DepartmentDto(int Id, string Name, string? Description, bool IsActive, int EmployeeCount);

public record EmployeeDto(int Id, string UserId, string EmployeeCode, string FullName, string Email, string MobileNumber,
    int? DepartmentId, string? DepartmentName, string? Designation, DateOnly JoiningDate, TimeOnly ShiftStart, TimeOnly ShiftEnd,
    bool IsActive, DateTime CreatedAt, decimal MonthlySalary)
{
    public static readonly Expression<Func<Employee, EmployeeDto>> Projection = e => new EmployeeDto(
        e.Id, e.UserId, e.EmployeeCode, e.FullName, e.Email, e.MobileNumber, e.DepartmentId,
        e.Department != null ? e.Department.Name : null, e.Designation, e.JoiningDate, e.ShiftStart, e.ShiftEnd,
        e.IsActive, e.CreatedAt, e.MonthlySalary);
}

internal static class EmployeeRules
{
    public static void ValidAccount<T>(this AbstractValidator<T> v, Expression<Func<T, string>> name, Expression<Func<T, string>> email,
        Expression<Func<T, string>> mobile)
    {
        v.RuleFor(name).NotEmpty().MaximumLength(100);
        v.RuleFor(email).NotEmpty().EmailAddress().MaximumLength(256);
        v.RuleFor(mobile).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
    }

    public static void ValidJob<T>(this AbstractValidator<T> v, Expression<Func<T, string?>> designation,
        Expression<Func<T, TimeOnly>> shiftStart, Expression<Func<T, TimeOnly>> shiftEnd)
    {
        v.RuleFor(designation).MaximumLength(80);
        v.RuleFor(shiftEnd).GreaterThan(shiftStart).WithMessage("Shift end must be after shift start.");
    }

    public static void ValidSalary<T>(this AbstractValidator<T> v, Expression<Func<T, decimal>> salary) =>
        v.RuleFor(salary).InclusiveBetween(0, 10_000_000).WithMessage("Enter a valid monthly salary.");

    /// <summary>The employee record of the signed-in user; inactive employees are treated as having no access.</summary>
    public static async Task<Employee> CurrentEmployeeAsync(this IApplicationDbContext db, ICurrentUserService user, CancellationToken ct) =>
        await db.Employees.FirstOrDefaultAsync(e => e.UserId == user.UserId && e.IsActive, ct) ?? throw new ForbiddenAccessException();
}

// ───────────── Departments ─────────────

public record GetDepartmentsQuery(bool ActiveOnly = false) : IRequest<List<DepartmentDto>>;

public class GetDepartmentsQueryHandler(IApplicationDbContext db) : IRequestHandler<GetDepartmentsQuery, List<DepartmentDto>>
{
    public Task<List<DepartmentDto>> Handle(GetDepartmentsQuery r, CancellationToken ct) =>
        db.Departments.AsNoTracking()
            .Where(d => !r.ActiveOnly || d.IsActive)
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentDto(d.Id, d.Name, d.Description, d.IsActive, d.Employees.Count))
            .ToListAsync(ct);
}

public record GetDepartmentByIdQuery(int Id) : IRequest<DepartmentDto>;

public class GetDepartmentByIdQueryHandler(IApplicationDbContext db) : IRequestHandler<GetDepartmentByIdQuery, DepartmentDto>
{
    public async Task<DepartmentDto> Handle(GetDepartmentByIdQuery r, CancellationToken ct) =>
        await db.Departments.AsNoTracking().Where(d => d.Id == r.Id)
            .Select(d => new DepartmentDto(d.Id, d.Name, d.Description, d.IsActive, d.Employees.Count))
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException(nameof(Department), r.Id);
}

public record SaveDepartmentCommand(int? Id, string Name, string? Description, bool IsActive) : IRequest<int>;

public class SaveDepartmentCommandValidator : AbstractValidator<SaveDepartmentCommand>
{
    public SaveDepartmentCommandValidator(IApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80)
            .MustAsync(async (cmd, name, ct) => !await db.Departments.AnyAsync(d => d.Name == name.Trim() && d.Id != cmd.Id, ct))
            .WithMessage("A department with this name already exists.");
        RuleFor(x => x.Description).MaximumLength(300);
    }
}

public class SaveDepartmentCommandHandler(IApplicationDbContext db) : IRequestHandler<SaveDepartmentCommand, int>
{
    public async Task<int> Handle(SaveDepartmentCommand r, CancellationToken ct)
    {
        var department = r.Id is null
            ? db.Departments.Add(new Department()).Entity
            : await db.Departments.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Department), r.Id);

        department.Name = r.Name.Trim();
        department.Description = r.Description?.Trim();
        department.IsActive = r.IsActive;
        await db.SaveChangesAsync(ct);
        return department.Id;
    }
}

/// <summary>Deletes a department; its employees stay, without a department.</summary>
public record DeleteDepartmentCommand(int Id) : IRequest;

public class DeleteDepartmentCommandHandler(IApplicationDbContext db) : IRequestHandler<DeleteDepartmentCommand>
{
    public async Task Handle(DeleteDepartmentCommand r, CancellationToken ct)
    {
        var department = await db.Departments.Include(d => d.Employees).FirstOrDefaultAsync(d => d.Id == r.Id, ct)
            ?? throw new NotFoundException(nameof(Department), r.Id);
        foreach (var e in department.Employees) e.DepartmentId = null;
        db.Departments.Remove(department);
        await db.SaveChangesAsync(ct);
    }
}

// ───────────── Admin: employees ─────────────

public record GetEmployeesQuery(string? Search = null, int? DepartmentId = null, bool? Active = null) : IRequest<List<EmployeeDto>>;

public class GetEmployeesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetEmployeesQuery, List<EmployeeDto>>
{
    public Task<List<EmployeeDto>> Handle(GetEmployeesQuery r, CancellationToken ct)
    {
        var q = db.Employees.AsNoTracking().AsQueryable();
        if (r.DepartmentId.HasValue) q = q.Where(e => e.DepartmentId == r.DepartmentId);
        if (r.Active.HasValue) q = q.Where(e => e.IsActive == r.Active);
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(e => e.FullName.Contains(r.Search) || e.Email.Contains(r.Search) || e.MobileNumber.Contains(r.Search) || e.EmployeeCode.Contains(r.Search));

        return q.OrderByDescending(e => e.IsActive).ThenBy(e => e.FullName).Select(EmployeeDto.Projection).ToListAsync(ct);
    }
}

public record GetEmployeeByIdQuery(int Id) : IRequest<EmployeeDto>;

public class GetEmployeeByIdQueryHandler(IApplicationDbContext db) : IRequestHandler<GetEmployeeByIdQuery, EmployeeDto>
{
    public async Task<EmployeeDto> Handle(GetEmployeeByIdQuery r, CancellationToken ct) =>
        await db.Employees.AsNoTracking().Where(e => e.Id == r.Id).Select(EmployeeDto.Projection).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(Employee), r.Id);
}

public record CreateEmployeeCommand(string FullName, string Email, string MobileNumber, string Password,
    int? DepartmentId, string? Designation, DateOnly JoiningDate, TimeOnly ShiftStart, TimeOnly ShiftEnd, decimal MonthlySalary = 0)
    : IRequest<Result<int>>;

public class CreateEmployeeCommandValidator : AbstractValidator<CreateEmployeeCommand>
{
    public CreateEmployeeCommandValidator()
    {
        this.ValidAccount(x => x.FullName, x => x.Email, x => x.MobileNumber);
        this.ValidJob(x => x.Designation, x => x.ShiftStart, x => x.ShiftEnd);
        this.ValidSalary(x => x.MonthlySalary);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6);
    }
}

public class CreateEmployeeCommandHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<CreateEmployeeCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CreateEmployeeCommand r, CancellationToken ct)
    {
        var email = r.Email.Trim();
        var mobile = r.MobileNumber.Trim();
        var account = await identity.CreateUserAsync(r.FullName.Trim(), email, mobile, r.Password, Roles.Employee);
        if (!account.Succeeded) return Result<int>.Failure(account.Errors);

        try
        {
            var employee = db.Employees.Add(new Employee
            {
                UserId = account.Value!,
                EmployeeCode = "",
                FullName = r.FullName.Trim(),
                Email = email,
                MobileNumber = mobile,
                DepartmentId = r.DepartmentId,
                Designation = r.Designation?.Trim(),
                JoiningDate = r.JoiningDate,
                ShiftStart = r.ShiftStart,
                ShiftEnd = r.ShiftEnd,
                MonthlySalary = r.MonthlySalary
            }).Entity;
            await db.SaveChangesAsync(ct);

            employee.EmployeeCode = $"EMP{employee.Id:D3}";
            await db.SaveChangesAsync(ct);
            return Result<int>.Success(employee.Id);
        }
        catch
        {
            await identity.DeleteUserAsync(account.Value!); // don't leave a login without an employee record
            throw;
        }
    }
}

public record UpdateEmployeeCommand(int Id, string FullName, string Email, string MobileNumber,
    int? DepartmentId, string? Designation, DateOnly JoiningDate, TimeOnly ShiftStart, TimeOnly ShiftEnd, bool IsActive,
    decimal MonthlySalary = 0) : IRequest<Result>;

public class UpdateEmployeeCommandValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeCommandValidator()
    {
        this.ValidAccount(x => x.FullName, x => x.Email, x => x.MobileNumber);
        this.ValidJob(x => x.Designation, x => x.ShiftStart, x => x.ShiftEnd);
        this.ValidSalary(x => x.MonthlySalary);
    }
}

public class UpdateEmployeeCommandHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<UpdateEmployeeCommand, Result>
{
    public async Task<Result> Handle(UpdateEmployeeCommand r, CancellationToken ct)
    {
        var e = await db.Employees.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Employee), r.Id);

        var account = await identity.UpdateAccountAsync(e.UserId, r.FullName.Trim(), r.Email.Trim(), r.MobileNumber.Trim());
        if (!account.Succeeded) return account;
        if (e.IsActive != r.IsActive) await identity.SetLoginEnabledAsync(e.UserId, r.IsActive);

        e.FullName = r.FullName.Trim();
        e.Email = r.Email.Trim();
        e.MobileNumber = r.MobileNumber.Trim();
        e.DepartmentId = r.DepartmentId;
        e.Designation = r.Designation?.Trim();
        e.JoiningDate = r.JoiningDate;
        e.ShiftStart = r.ShiftStart;
        e.ShiftEnd = r.ShiftEnd;
        e.IsActive = r.IsActive;
        e.MonthlySalary = r.MonthlySalary;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Activates / deactivates an employee. Deactivated employees cannot log in. Returns the new state.</summary>
public record ToggleEmployeeActiveCommand(int Id) : IRequest<bool>;

public class ToggleEmployeeActiveCommandHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<ToggleEmployeeActiveCommand, bool>
{
    public async Task<bool> Handle(ToggleEmployeeActiveCommand r, CancellationToken ct)
    {
        var e = await db.Employees.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Employee), r.Id);
        e.IsActive = !e.IsActive;
        await identity.SetLoginEnabledAsync(e.UserId, e.IsActive);
        await db.SaveChangesAsync(ct);
        return e.IsActive;
    }
}

public record ResetEmployeePasswordCommand(int Id, string NewPassword) : IRequest<Result>;

public class ResetEmployeePasswordCommandValidator : AbstractValidator<ResetEmployeePasswordCommand>
{
    public ResetEmployeePasswordCommandValidator() => RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6);
}

public class ResetEmployeePasswordCommandHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<ResetEmployeePasswordCommand, Result>
{
    public async Task<Result> Handle(ResetEmployeePasswordCommand r, CancellationToken ct)
    {
        var e = await db.Employees.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Employee), r.Id);
        return await identity.SetPasswordAsync(e.UserId, r.NewPassword);
    }
}

/// <summary>Deletes the employee, their login, attendance and leave history.</summary>
public record DeleteEmployeeCommand(int Id) : IRequest<Result>;

public class DeleteEmployeeCommandHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<DeleteEmployeeCommand, Result>
{
    public async Task<Result> Handle(DeleteEmployeeCommand r, CancellationToken ct)
    {
        var e = await db.Employees.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Employee), r.Id);
        db.Employees.Remove(e); // attendance + leaves cascade
        await db.SaveChangesAsync(ct);

        var account = await identity.DeleteUserAsync(e.UserId);
        return account.Succeeded || account.Errors.Contains("User not found.") ? Result.Success() : account;
    }
}

// ───────────── Employee: own profile ─────────────

public record GetMyEmployeeProfileQuery : IRequest<EmployeeDto>;

public class GetMyEmployeeProfileQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyEmployeeProfileQuery, EmployeeDto>
{
    public async Task<EmployeeDto> Handle(GetMyEmployeeProfileQuery r, CancellationToken ct) =>
        await db.Employees.AsNoTracking().Where(e => e.UserId == user.UserId && e.IsActive).Select(EmployeeDto.Projection).FirstOrDefaultAsync(ct)
        ?? throw new ForbiddenAccessException();
}

/// <summary>Employees may change their own name and mobile; email, department and shift are managed by the admin.</summary>
public record UpdateMyEmployeeProfileCommand(string FullName, string MobileNumber) : IRequest<Result>;

public class UpdateMyEmployeeProfileCommandValidator : AbstractValidator<UpdateMyEmployeeProfileCommand>
{
    public UpdateMyEmployeeProfileCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MobileNumber).NotEmpty().Matches(ValidationPatterns.Mobile).WithMessage("Enter a valid 10 digit mobile number.");
    }
}

public class UpdateMyEmployeeProfileCommandHandler(IApplicationDbContext db, IIdentityService identity, ICurrentUserService user)
    : IRequestHandler<UpdateMyEmployeeProfileCommand, Result>
{
    public async Task<Result> Handle(UpdateMyEmployeeProfileCommand r, CancellationToken ct)
    {
        var e = await db.CurrentEmployeeAsync(user, ct);
        var account = await identity.UpdateProfileAsync(e.UserId, r.FullName.Trim(), r.MobileNumber.Trim(), null);
        if (!account.Succeeded) return account;

        e.FullName = r.FullName.Trim();
        e.MobileNumber = r.MobileNumber.Trim();
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
