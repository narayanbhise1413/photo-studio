using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PhotoStudio.Api.Contracts;
using PhotoStudio.Api.Infrastructure;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Categories;
using PhotoStudio.Application.Features.Photos;
using PhotoStudio.Application.Features.Services;

namespace PhotoStudio.Api.Controllers;

[Route("api/studio")]
[AllowAnonymous]
public class StudioController(IOptions<StudioSettings> studio) : ApiControllerBase
{
    /// <summary>Studio branding and contact details.</summary>
    [HttpGet]
    public ActionResult<StudioSettings> Get() => studio.Value;
}

[Route("api/categories")]
[Authorize(Roles = Roles.Admin)]
public class CategoriesController : ApiControllerBase
{
    /// <summary>Portfolio categories. Admins can pass includeInactive=true.</summary>
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<List<CategoryDto>>> GetAll(bool includeInactive = false) =>
        await Mediator.Send(new GetCategoriesQuery(ActiveOnly: !(includeInactive && User.IsInRole(Roles.Admin))));

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<CategoryDto>> GetById(int id) => await Mediator.Send(new GetCategoryByIdQuery(id));

    [HttpPost, Consumes("multipart/form-data")]
    [ProducesResponseType<CreatedResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CreatedResponse>> Create([FromForm] CategoryForm form)
    {
        var id = await Mediator.Send(new CreateCategoryCommand(form.Name, form.Description, form.DisplayOrder, form.IsActive, form.CoverImage.ToFileUpload()));
        return CreatedAtAction(nameof(GetById), new { id }, new CreatedResponse(id));
    }

    [HttpPut("{id:int}"), Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(int id, [FromForm] CategoryForm form)
    {
        await Mediator.Send(new UpdateCategoryCommand(id, form.Name, form.Description, form.DisplayOrder, form.IsActive, form.CoverImage.ToFileUpload()));
        return NoContent();
    }

    /// <summary>Deletes the category together with all its photos.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteCategoryCommand(id));
        return NoContent();
    }
}

[Route("api/photos")]
[Authorize(Roles = Roles.Admin)]
public class PhotosController : ApiControllerBase
{
    private const long MaxUploadBytes = 300L * 1024 * 1024; // 30 files x 10 MB

    /// <summary>Paged gallery. Filter by category slug or id, featured flag and title search.</summary>
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<PaginatedList<PhotoDto>>> GetAll(string? category = null, int? categoryId = null,
        bool featured = false, string? search = null, int page = 1, int pageSize = 24) =>
        await Mediator.Send(new GetPhotosQuery(category, categoryId, featured, search, page, Math.Clamp(pageSize, 1, 100)));

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<PhotoDto>> GetById(int id) => await Mediator.Send(new GetPhotoByIdQuery(id));

    /// <summary>Uploads one or many images (field name "files") into a category.</summary>
    [HttpPost, Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxUploadBytes), RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
    [ProducesResponseType<CountResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CountResponse>> Upload([FromForm] PhotoUploadForm form)
    {
        var files = form.Files.Select(f => f.ToFileUpload()).OfType<FileUpload>().ToList();
        var count = await Mediator.Send(new UploadPhotosCommand(form.CategoryId, form.Title, form.Description, form.IsFeatured, files));
        return new CountResponse(count);
    }

    [HttpPut("{id:int}"), Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(int id, [FromForm] PhotoUpdateForm form)
    {
        await Mediator.Send(new UpdatePhotoCommand(id, form.CategoryId, form.Title, form.Description, form.IsFeatured,
            form.DisplayOrder, form.NewImage.ToFileUpload()));
        return NoContent();
    }

    [HttpPatch("{id:int}/featured")]
    public async Task<ActionResult<FeaturedResponse>> ToggleFeatured(int id) =>
        new FeaturedResponse(id, await Mediator.Send(new TogglePhotoFeaturedCommand(id)));

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id) =>
        await Mediator.Send(new DeletePhotosCommand([id])) == 0 ? NotFound() : NoContent();

    /// <summary>Deletes several photos at once.</summary>
    [HttpPost("bulk-delete")]
    public async Task<ActionResult<CountResponse>> BulkDelete(DeletePhotosRequest request) =>
        new CountResponse(await Mediator.Send(new DeletePhotosCommand(request.Ids)));
}

[Route("api/services")]
[Authorize(Roles = Roles.Admin)]
public class ServicesController : ApiControllerBase
{
    /// <summary>Photography packages with starting prices. Admins can pass includeInactive=true.</summary>
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<List<ServiceDto>>> GetAll(bool includeInactive = false) =>
        await Mediator.Send(new GetServicesQuery(ActiveOnly: !(includeInactive && User.IsInRole(Roles.Admin))));

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<ServiceDto>> GetById(int id) => await Mediator.Send(new GetServiceByIdQuery(id));

    [HttpPost, Consumes("multipart/form-data")]
    [ProducesResponseType<CreatedResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CreatedResponse>> Create([FromForm] ServiceForm form)
    {
        var id = await Mediator.Send(ToCommand(null, form));
        return CreatedAtAction(nameof(GetById), new { id }, new CreatedResponse(id));
    }

    [HttpPut("{id:int}"), Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(int id, [FromForm] ServiceForm form)
    {
        await Mediator.Send(ToCommand(id, form));
        return NoContent();
    }

    /// <summary>Deletes the service. Existing inquiries keep their data with no service attached.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteServiceCommand(id));
        return NoContent();
    }

    private static SaveServiceCommand ToCommand(int? id, ServiceForm f) =>
        new(id, f.Name, f.ShortDescription, f.Icon, f.StartingPrice, f.DisplayOrder, f.IsActive, f.Image.ToFileUpload());
}
