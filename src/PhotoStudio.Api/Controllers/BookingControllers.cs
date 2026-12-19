using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PhotoStudio.Api.Contracts;
using PhotoStudio.Api.Infrastructure;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Contact;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Dashboard;
using PhotoStudio.Application.Features.Feedbacks;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Api.Controllers;

[Route("api/inquiries")]
[Authorize]
public class InquiriesController : ApiControllerBase
{
    /// <summary>Admin: all inquiries, paged, filtered by status and name / mobile / email search.</summary>
    [HttpGet, Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<PaginatedList<InquiryDto>>> GetAll(InquiryStatus? status = null, string? search = null,
        int page = 1, int pageSize = 15) =>
        await Mediator.Send(new GetInquiriesQuery(status, search, page, Math.Clamp(pageSize, 1, 100)));

    /// <summary>The signed-in customer's own inquiries.</summary>
    [HttpGet("mine"), Authorize(Roles = Roles.Customer)]
    public async Task<ActionResult<List<InquiryDto>>> GetMine() => await Mediator.Send(new GetMyInquiriesQuery());

    /// <summary>One inquiry (admins: any; customers: their own).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<InquiryDto>> GetById(int id) => await Mediator.Send(new GetInquiryByIdQuery(id));

    /// <summary>Customer: sends a booking inquiry. The response holds a WhatsApp click-to-chat link to the studio.</summary>
    [HttpPost, Authorize(Roles = Roles.Customer)]
    [ProducesResponseType<InquiryResult>(StatusCodes.Status201Created)]
    public async Task<ActionResult<InquiryResult>> Create(CreateInquiryCommand command)
    {
        var result = await Mediator.Send(command);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    /// <summary>Customer: edits their own inquiry while it is still New.</summary>
    [HttpPut("{id:int}"), Authorize(Roles = Roles.Customer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(int id, UpdateInquiryRequest r)
    {
        await Mediator.Send(new UpdateMyInquiryCommand(id, r.ServiceId, r.EventDate, r.EventLocation, r.Budget, r.Message, r.MobileNumber));
        return NoContent();
    }

    /// <summary>Admin: changes the status / note. Returns a WhatsApp link to notify the customer.</summary>
    [HttpPatch("{id:int}/status"), Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<WhatsAppLinkResponse>> UpdateStatus(int id, UpdateInquiryStatusRequest r) =>
        new WhatsAppLinkResponse(await Mediator.Send(new UpdateInquiryStatusCommand(id, r.Status, r.AdminNote, r.NotifyCustomer)));

    /// <summary>Admins can delete any inquiry; customers only their own New or Cancelled ones.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteInquiryCommand(id));
        return NoContent();
    }
}

[Route("api/feedbacks")]
[Authorize]
public class FeedbacksController : ApiControllerBase
{
    /// <summary>Reviews. Public callers always get approved reviews; admins can filter with approved=true/false or omit it for all.</summary>
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<List<FeedbackDto>>> GetAll(bool? approved = null, int? take = null) =>
        await Mediator.Send(new GetFeedbacksQuery(User.IsInRole(Roles.Admin) ? approved : true, take is > 0 ? take : null));

    /// <summary>Average rating and star distribution of approved reviews.</summary>
    [HttpGet("summary"), AllowAnonymous]
    public async Task<ActionResult<RatingSummaryDto>> GetSummary() => await Mediator.Send(new GetRatingSummaryQuery());

    [HttpGet("mine"), Authorize(Roles = Roles.Customer)]
    public async Task<ActionResult<List<FeedbackDto>>> GetMine() => await Mediator.Send(new GetMyFeedbacksQuery());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<FeedbackDto>> GetById(int id) => await Mediator.Send(new GetFeedbackByIdQuery(id));

    /// <summary>Customer: posts a review (1–5 stars). It is shown publicly once an admin approves it.</summary>
    [HttpPost, Authorize(Roles = Roles.Customer)]
    [ProducesResponseType<CreatedResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CreatedResponse>> Create(CreateFeedbackCommand command)
    {
        var id = await Mediator.Send(command);
        return CreatedAtAction(nameof(GetById), new { id }, new CreatedResponse(id));
    }

    /// <summary>Customer: edits their own review (it goes back to moderation).</summary>
    [HttpPut("{id:int}"), Authorize(Roles = Roles.Customer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(int id, UpdateFeedbackRequest r)
    {
        await Mediator.Send(new UpdateMyFeedbackCommand(id, r.Rating, r.Comment));
        return NoContent();
    }

    [HttpPatch("{id:int}/approval"), Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetApproval(int id, FeedbackApprovalRequest r)
    {
        await Mediator.Send(new SetFeedbackApprovalCommand(id, r.Approved));
        return NoContent();
    }

    /// <summary>Admin: sets the public reply. An empty reply removes it.</summary>
    [HttpPut("{id:int}/reply"), Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reply(int id, FeedbackReplyRequest r)
    {
        await Mediator.Send(new ReplyFeedbackCommand(id, r.Reply));
        return NoContent();
    }

    /// <summary>Admins can delete any review; customers only their own.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteFeedbackCommand(id));
        return NoContent();
    }
}

[Route("api/contact-messages")]
[Authorize(Roles = Roles.Admin)]
public class ContactMessagesController : ApiControllerBase
{
    /// <summary>Public quick-contact form. Returns a WhatsApp click-to-chat link to the studio.</summary>
    [HttpPost, AllowAnonymous, EnableRateLimiting(RateLimitPolicies.PublicForms)]
    public async Task<ActionResult<WhatsAppLinkResponse>> Create(CreateContactMessageCommand command) =>
        new WhatsAppLinkResponse(await Mediator.Send(command));

    /// <summary>Admin: all messages, unread first.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ContactMessageDto>>> GetAll() => await Mediator.Send(new GetContactMessagesQuery());

    /// <summary>Admin: toggles the read flag.</summary>
    [HttpPatch("{id:int}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ToggleRead(int id)
    {
        await Mediator.Send(new MarkContactMessageReadCommand(id));
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await Mediator.Send(new DeleteContactMessageCommand(id));
        return NoContent();
    }
}

[Route("api/customers")]
[Authorize(Roles = Roles.Admin)]
public class CustomersController : ApiControllerBase
{
    /// <summary>Admin: registered customers with their inquiry / feedback counts.</summary>
    [HttpGet]
    public async Task<ActionResult<List<CustomerDto>>> GetAll(string? search = null) => await Mediator.Send(new GetCustomersQuery(search));

    /// <summary>Admin: deletes a customer together with their inquiries and feedback.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(string id)
    {
        var result = await Mediator.Send(new DeleteCustomerCommand(id));
        return result.Succeeded ? NoContent() : Failure(result);
    }
}

[Route("api/dashboard")]
[Authorize(Roles = Roles.Admin)]
public class DashboardController : ApiControllerBase
{
    /// <summary>Admin: totals, recent inquiries and chart data.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get() => await Mediator.Send(new GetDashboardQuery());
}
