using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Features.Feedbacks;

public record FeedbackDto(int Id, string CustomerId, string CustomerName, int Rating, string Comment, bool IsApproved,
    string? AdminReply, DateTime CreatedAt);

public record RatingSummaryDto(double Average, int Count, int[] Distribution) // Distribution[0] = 5 stars ... [4] = 1 star
{
    public int Percent(int stars) => Count == 0 ? 0 : (int)Math.Round(Distribution[5 - stars] * 100.0 / Count);
}

// ───────────── Queries ─────────────

public record GetFeedbacksQuery(bool? Approved = null, int? Take = null) : IRequest<List<FeedbackDto>>;

public class GetFeedbacksQueryHandler(IApplicationDbContext db) : IRequestHandler<GetFeedbacksQuery, List<FeedbackDto>>
{
    public Task<List<FeedbackDto>> Handle(GetFeedbacksQuery r, CancellationToken ct)
    {
        var q = db.Feedbacks.AsNoTracking().AsQueryable();
        if (r.Approved.HasValue) q = q.Where(f => f.IsApproved == r.Approved);
        q = q.OrderByDescending(f => f.CreatedAt);
        if (r.Take.HasValue) q = q.Take(r.Take.Value);

        return q.Select(f => new FeedbackDto(f.Id, f.CustomerId, f.CustomerName, f.Rating, f.Comment, f.IsApproved, f.AdminReply, f.CreatedAt))
            .ToListAsync(ct);
    }
}

public record GetMyFeedbacksQuery : IRequest<List<FeedbackDto>>;

public class GetMyFeedbacksQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetMyFeedbacksQuery, List<FeedbackDto>>
{
    public Task<List<FeedbackDto>> Handle(GetMyFeedbacksQuery r, CancellationToken ct) =>
        db.Feedbacks.AsNoTracking().Where(f => f.CustomerId == user.UserId).OrderByDescending(f => f.CreatedAt)
            .Select(f => new FeedbackDto(f.Id, f.CustomerId, f.CustomerName, f.Rating, f.Comment, f.IsApproved, f.AdminReply, f.CreatedAt))
            .ToListAsync(ct);
}

public record GetFeedbackByIdQuery(int Id) : IRequest<FeedbackDto>;

public class GetFeedbackByIdQueryHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<GetFeedbackByIdQuery, FeedbackDto>
{
    public async Task<FeedbackDto> Handle(GetFeedbackByIdQuery r, CancellationToken ct)
    {
        var f = await db.Feedbacks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException(nameof(Feedback), r.Id);
        if (!user.IsStaff && f.CustomerId != user.UserId) throw new ForbiddenAccessException();
        return new FeedbackDto(f.Id, f.CustomerId, f.CustomerName, f.Rating, f.Comment, f.IsApproved, f.AdminReply, f.CreatedAt);
    }
}

/// <summary>Average rating + star distribution of approved reviews.</summary>
public record GetRatingSummaryQuery : IRequest<RatingSummaryDto>;

public class GetRatingSummaryQueryHandler(IApplicationDbContext db) : IRequestHandler<GetRatingSummaryQuery, RatingSummaryDto>
{
    public async Task<RatingSummaryDto> Handle(GetRatingSummaryQuery r, CancellationToken ct)
    {
        var groups = await db.Feedbacks.AsNoTracking().Where(f => f.IsApproved)
            .GroupBy(f => f.Rating).Select(g => new { Rating = g.Key, Count = g.Count() }).ToListAsync(ct);

        var distribution = new int[5];
        foreach (var g in groups.Where(g => g.Rating is >= 1 and <= 5)) distribution[5 - g.Rating] = g.Count;

        var count = distribution.Sum();
        var average = count == 0 ? 0 : groups.Sum(g => g.Rating * g.Count) / (double)count;
        return new RatingSummaryDto(Math.Round(average, 1), count, distribution);
    }
}

// ───────────── Commands ─────────────

public record CreateFeedbackCommand(int Rating, string Comment) : IRequest<int>;

public class CreateFeedbackCommandValidator : AbstractValidator<CreateFeedbackCommand>
{
    public CreateFeedbackCommandValidator()
    {
        RuleFor(x => x.Rating).InclusiveBetween(1, 5).WithMessage("Please select a rating from 1 to 5 stars.");
        RuleFor(x => x.Comment).NotEmpty().MinimumLength(10).MaximumLength(1000);
    }
}

public class CreateFeedbackCommandHandler(IApplicationDbContext db, ICurrentUserService user, IIdentityService identity)
    : IRequestHandler<CreateFeedbackCommand, int>
{
    public async Task<int> Handle(CreateFeedbackCommand r, CancellationToken ct)
    {
        var customer = await identity.GetUserAsync(user.UserId ?? "") ?? throw new ForbiddenAccessException();
        var feedback = new Feedback
        {
            CustomerId = customer.Id,
            CustomerName = customer.FullName,
            Rating = r.Rating,
            Comment = r.Comment.Trim()
        };
        db.Feedbacks.Add(feedback);
        await db.SaveChangesAsync(ct);
        return feedback.Id;
    }
}

public record UpdateMyFeedbackCommand(int Id, int Rating, string Comment) : IRequest;

public class UpdateMyFeedbackCommandValidator : AbstractValidator<UpdateMyFeedbackCommand>
{
    public UpdateMyFeedbackCommandValidator()
    {
        RuleFor(x => x.Rating).InclusiveBetween(1, 5).WithMessage("Please select a rating from 1 to 5 stars.");
        RuleFor(x => x.Comment).NotEmpty().MinimumLength(10).MaximumLength(1000);
    }
}

public class UpdateMyFeedbackCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<UpdateMyFeedbackCommand>
{
    public async Task Handle(UpdateMyFeedbackCommand r, CancellationToken ct)
    {
        var f = await db.Feedbacks.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Feedback), r.Id);
        if (f.CustomerId != user.UserId) throw new ForbiddenAccessException();

        f.Rating = r.Rating;
        f.Comment = r.Comment.Trim();
        f.IsApproved = false; // edited reviews go back to moderation
        f.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}

public record SetFeedbackApprovalCommand(int Id, bool Approved) : IRequest;

public class SetFeedbackApprovalCommandHandler(IApplicationDbContext db) : IRequestHandler<SetFeedbackApprovalCommand>
{
    public async Task Handle(SetFeedbackApprovalCommand r, CancellationToken ct)
    {
        var f = await db.Feedbacks.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Feedback), r.Id);
        f.IsApproved = r.Approved;
        await db.SaveChangesAsync(ct);
    }
}

public record ReplyFeedbackCommand(int Id, string? Reply) : IRequest;

public class ReplyFeedbackCommandHandler(IApplicationDbContext db) : IRequestHandler<ReplyFeedbackCommand>
{
    public async Task Handle(ReplyFeedbackCommand r, CancellationToken ct)
    {
        var f = await db.Feedbacks.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Feedback), r.Id);
        f.AdminReply = string.IsNullOrWhiteSpace(r.Reply) ? null : r.Reply.Trim();
        await db.SaveChangesAsync(ct);
    }
}

public record DeleteFeedbackCommand(int Id) : IRequest;

public class DeleteFeedbackCommandHandler(IApplicationDbContext db, ICurrentUserService user) : IRequestHandler<DeleteFeedbackCommand>
{
    public async Task Handle(DeleteFeedbackCommand r, CancellationToken ct)
    {
        var f = await db.Feedbacks.FindAsync([r.Id], ct) ?? throw new NotFoundException(nameof(Feedback), r.Id);
        if (!user.IsStaff && f.CustomerId != user.UserId) throw new ForbiddenAccessException();
        db.Feedbacks.Remove(f);
        await db.SaveChangesAsync(ct);
    }
}
