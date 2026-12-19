using Microsoft.EntityFrameworkCore;
using PhotoStudio.Domain.Entities;

namespace PhotoStudio.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Photo> Photos { get; }
    DbSet<Reel> Reels { get; }
    DbSet<StudioService> StudioServices { get; }
    DbSet<Inquiry> Inquiries { get; }
    DbSet<Feedback> Feedbacks { get; }
    DbSet<ContactMessage> ContactMessages { get; }
    DbSet<Department> Departments { get; }
    DbSet<Employee> Employees { get; }
    DbSet<Attendance> Attendances { get; }
    DbSet<LeaveRequest> LeaveRequests { get; }
    DbSet<EmployeeTransaction> EmployeeTransactions { get; }
    DbSet<CustomerBill> CustomerBills { get; }
    DbSet<CustomerPayment> CustomerPayments { get; }
    DbSet<OnlinePayment> OnlinePayments { get; }
    DbSet<Shoot> Shoots { get; }
    DbSet<ShootAssignment> ShootAssignments { get; }
    DbSet<ClientGallery> ClientGalleries { get; }
    DbSet<GalleryPhoto> GalleryPhotos { get; }
    DbSet<GalleryFace> GalleryFaces { get; }
    DbSet<Equipment> Equipment { get; }
    DbSet<EquipmentLoan> EquipmentLoans { get; }
    DbSet<OutgoingMessage> OutgoingMessages { get; }
    DbSet<AttendanceSetting> AttendanceSettings { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
