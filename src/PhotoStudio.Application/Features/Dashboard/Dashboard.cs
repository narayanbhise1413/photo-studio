using MediatR;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Application.Features.Dashboard;

public record ChartPoint(string Label, int Value);

public record DashboardDto(
    int TotalPhotos, int TotalCategories, int TotalServices, int TotalCustomers,
    int TotalInquiries, int NewInquiries, int ConfirmedInquiries, int PendingFeedbacks,
    double AverageRating, int UnreadMessages,
    List<InquiryDto> RecentInquiries, List<ChartPoint> InquiriesByMonth, List<ChartPoint> InquiriesByService,
    int ActiveEmployees, int CheckedInToday, int PendingAttendance, int PendingLeaves);

public record GetDashboardQuery : IRequest<DashboardDto>;

public class GetDashboardQueryHandler(IApplicationDbContext db, IIdentityService identity) : IRequestHandler<GetDashboardQuery, DashboardDto>
{
    public async Task<DashboardDto> Handle(GetDashboardQuery r, CancellationToken ct)
    {
        var customers = (await identity.GetCustomersAsync(null)).Count;
        var today = StudioClock.Today;
        var approvedRatings = await db.Feedbacks.Where(f => f.IsApproved).Select(f => f.Rating).ToListAsync(ct);

        var since = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-5);
        var recentDates = await db.Inquiries.Where(i => i.CreatedAt >= since).Select(i => i.CreatedAt).ToListAsync(ct);
        var byMonth = Enumerable.Range(0, 6).Select(n => since.AddMonths(n))
            .Select(m => new ChartPoint(m.ToString("MMM yy"), recentDates.Count(d => d.Year == m.Year && d.Month == m.Month)))
            .ToList();

        var byService = await db.Inquiries
            .GroupBy(i => i.StudioService != null ? i.StudioService.Name : "General")
            .Select(g => new ChartPoint(g.Key, g.Count()))
            .ToListAsync(ct);

        return new DashboardDto(
            await db.Photos.CountAsync(ct),
            await db.Categories.CountAsync(ct),
            await db.StudioServices.CountAsync(ct),
            customers,
            await db.Inquiries.CountAsync(ct),
            await db.Inquiries.CountAsync(i => i.Status == InquiryStatus.New, ct),
            await db.Inquiries.CountAsync(i => i.Status == InquiryStatus.Confirmed, ct),
            await db.Feedbacks.CountAsync(f => !f.IsApproved, ct),
            approvedRatings.Count == 0 ? 0 : Math.Round(approvedRatings.Average(), 1),
            await db.ContactMessages.CountAsync(m => !m.IsRead, ct),
            await db.Inquiries.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(6).Select(InquiryDto.Projection).ToListAsync(ct),
            byMonth,
            byService.OrderByDescending(p => p.Value).ToList(),
            await db.Employees.CountAsync(e => e.IsActive, ct),
            await db.Attendances.CountAsync(a => a.Date == today && a.Status != AttendanceStatus.Rejected, ct),
            await db.Attendances.CountAsync(a => a.Status == AttendanceStatus.Pending, ct),
            await db.LeaveRequests.CountAsync(l => l.Status == LeaveStatus.Pending, ct));
    }
}
