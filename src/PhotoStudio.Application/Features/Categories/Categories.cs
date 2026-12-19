using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Categories;

public record CategoryDto(int Id, string Name, string Slug, string? Description, string? CoverImageUrl,
    int DisplayOrder, bool IsActive, int PhotoCount);

// ───────────── Queries ─────────────

public record GetCategoriesQuery(bool ActiveOnly = true) : IRequest<List<CategoryDto>>;

public class GetCategoriesQueryHandler(IApplicationDbContext db) : IRequestHandler<GetCategoriesQuery, List<CategoryDto>>
{
    public Task<List<CategoryDto>> Handle(GetCategoriesQuery request, CancellationToken ct) =>
        db.Categories.AsNoTracking()
            .Where(c => !request.ActiveOnly || c.IsActive)
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug, c.Description,
                c.CoverImageUrl ?? c.Photos.OrderByDescending(p => p.IsFeatured).Select(p => p.ImageUrl).FirstOrDefault(),
                c.DisplayOrder, c.IsActive, c.Photos.Count))
            .ToListAsync(ct);
}

public record GetCategoryByIdQuery(int Id) : IRequest<CategoryDto>;

public class GetCategoryByIdQueryHandler(IApplicationDbContext db) : IRequestHandler<GetCategoryByIdQuery, CategoryDto>
{
    public async Task<CategoryDto> Handle(GetCategoryByIdQuery request, CancellationToken ct) =>
        await db.Categories.AsNoTracking().Where(c => c.Id == request.Id)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug, c.Description, c.CoverImageUrl, c.DisplayOrder, c.IsActive, c.Photos.Count))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException(nameof(Category), request.Id);
}

// ───────────── Commands ─────────────

public record CreateCategoryCommand(string Name, string? Description, int DisplayOrder, bool IsActive, FileUpload? CoverImage)
    : IRequest<int>;

public class CreateCategoryCommandValidator : AbstractValidator<CreateCategoryCommand>
{
    public CreateCategoryCommandValidator(IApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80)
            .MustAsync(async (name, ct) => !await db.Categories.AnyAsync(c => c.Name == name, ct))
            .WithMessage("A category with this name already exists.");
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.CoverImage).ValidImage();
    }
}

public class CreateCategoryCommandHandler(IApplicationDbContext db, IFileStorageService storage)
    : IRequestHandler<CreateCategoryCommand, int>
{
    public async Task<int> Handle(CreateCategoryCommand request, CancellationToken ct)
    {
        var entity = new Category
        {
            Name = request.Name.Trim(),
            Slug = SlugHelper.ToSlug(request.Name),
            Description = request.Description,
            DisplayOrder = request.DisplayOrder,
            IsActive = request.IsActive,
            CoverImageUrl = request.CoverImage is null ? null : await storage.SaveImageAsync(request.CoverImage, "categories", ct)
        };
        db.Categories.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity.Id;
    }
}

public record UpdateCategoryCommand(int Id, string Name, string? Description, int DisplayOrder, bool IsActive, FileUpload? CoverImage)
    : IRequest;

public class UpdateCategoryCommandValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryCommandValidator(IApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80)
            .MustAsync(async (cmd, name, ct) => !await db.Categories.AnyAsync(c => c.Name == name && c.Id != cmd.Id, ct))
            .WithMessage("A category with this name already exists.");
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.CoverImage).ValidImage();
    }
}

public class UpdateCategoryCommandHandler(IApplicationDbContext db, IFileStorageService storage)
    : IRequestHandler<UpdateCategoryCommand>
{
    public async Task Handle(UpdateCategoryCommand request, CancellationToken ct)
    {
        var entity = await db.Categories.FindAsync([request.Id], ct) ?? throw new NotFoundException(nameof(Category), request.Id);

        entity.Name = request.Name.Trim();
        entity.Slug = SlugHelper.ToSlug(request.Name);
        entity.Description = request.Description;
        entity.DisplayOrder = request.DisplayOrder;
        entity.IsActive = request.IsActive;

        if (request.CoverImage is not null)
        {
            await storage.DeleteAsync(entity.CoverImageUrl, ct);
            entity.CoverImageUrl = await storage.SaveImageAsync(request.CoverImage, "categories", ct);
        }

        await db.SaveChangesAsync(ct);
    }
}

public record DeleteCategoryCommand(int Id) : IRequest;

public class DeleteCategoryCommandHandler(IApplicationDbContext db, IFileStorageService storage)
    : IRequestHandler<DeleteCategoryCommand>
{
    public async Task Handle(DeleteCategoryCommand request, CancellationToken ct)
    {
        var entity = await db.Categories.Include(c => c.Photos).FirstOrDefaultAsync(c => c.Id == request.Id, ct)
                     ?? throw new NotFoundException(nameof(Category), request.Id);

        // Remove the image files of every photo in the category, then the category (photos cascade).
        foreach (var photo in entity.Photos) await storage.DeleteAsync(photo.ImageUrl, ct);
        await storage.DeleteAsync(entity.CoverImageUrl, ct);

        db.Categories.Remove(entity);
        await db.SaveChangesAsync(ct);
    }
}
