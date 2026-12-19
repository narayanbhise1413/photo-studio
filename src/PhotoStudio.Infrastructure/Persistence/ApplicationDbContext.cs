using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Infrastructure.Identity;

namespace PhotoStudio.Infrastructure.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options), IApplicationDbContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<Reel> Reels => Set<Reel>();
    public DbSet<StudioService> StudioServices => Set<StudioService>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<EmployeeTransaction> EmployeeTransactions => Set<EmployeeTransaction>();
    public DbSet<CustomerBill> CustomerBills => Set<CustomerBill>();
    public DbSet<CustomerPayment> CustomerPayments => Set<CustomerPayment>();
    public DbSet<OnlinePayment> OnlinePayments => Set<OnlinePayment>();
    public DbSet<Shoot> Shoots => Set<Shoot>();
    public DbSet<ShootAssignment> ShootAssignments => Set<ShootAssignment>();
    public DbSet<ClientGallery> ClientGalleries => Set<ClientGallery>();
    public DbSet<GalleryPhoto> GalleryPhotos => Set<GalleryPhoto>();
    public DbSet<GalleryFace> GalleryFaces => Set<GalleryFace>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<EquipmentLoan> EquipmentLoans => Set<EquipmentLoan>();
    public DbSet<OutgoingMessage> OutgoingMessages => Set<OutgoingMessage>();
    public DbSet<AttendanceSetting> AttendanceSettings => Set<AttendanceSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(b =>
        {
            b.Property(u => u.FullName).HasMaxLength(100).IsRequired();
            b.Property(u => u.City).HasMaxLength(80);
        });

        builder.Entity<Category>(b =>
        {
            b.Property(c => c.Name).HasMaxLength(80).IsRequired();
            b.Property(c => c.Slug).HasMaxLength(100).IsRequired();
            b.Property(c => c.Description).HasMaxLength(500);
            b.HasIndex(c => c.Name).IsUnique();
            b.HasIndex(c => c.Slug);
        });

        builder.Entity<Photo>(b =>
        {
            b.Property(p => p.Title).HasMaxLength(120).IsRequired();
            b.Property(p => p.Description).HasMaxLength(1000);
            b.Property(p => p.ImageUrl).HasMaxLength(500).IsRequired();
            b.HasOne(p => p.Category).WithMany(c => c.Photos).HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(p => p.IsFeatured);
        });

        builder.Entity<Reel>(b =>
        {
            b.Property(r => r.Title).HasMaxLength(120).IsRequired();
            b.Property(r => r.Description).HasMaxLength(1000);
            b.Property(r => r.VideoUrl).HasMaxLength(500).IsRequired();
            b.Property(r => r.ThumbnailUrl).HasMaxLength(500);
            b.HasIndex(r => new { r.IsActive, r.IsFeatured });
        });

        builder.Entity<StudioService>(b =>
        {
            b.Property(s => s.Name).HasMaxLength(80).IsRequired();
            b.Property(s => s.ShortDescription).HasMaxLength(400);
            b.Property(s => s.Icon).HasMaxLength(60);
            b.Property(s => s.StartingPrice).HasPrecision(18, 2);
        });

        builder.Entity<Inquiry>(b =>
        {
            b.Property(i => i.CustomerId).HasMaxLength(450).IsRequired();
            b.Property(i => i.CustomerName).HasMaxLength(100).IsRequired();
            b.Property(i => i.Email).HasMaxLength(256);
            b.Property(i => i.MobileNumber).HasMaxLength(20).IsRequired();
            b.Property(i => i.EventLocation).HasMaxLength(200);
            b.Property(i => i.Message).HasMaxLength(2000).IsRequired();
            b.Property(i => i.Budget).HasPrecision(18, 2);
            b.HasOne(i => i.StudioService).WithMany(s => s.Inquiries).HasForeignKey(i => i.StudioServiceId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(i => i.CustomerId);
            b.HasIndex(i => i.Status);
        });

        builder.Entity<Feedback>(b =>
        {
            b.Property(f => f.CustomerId).HasMaxLength(450).IsRequired();
            b.Property(f => f.CustomerName).HasMaxLength(100).IsRequired();
            b.Property(f => f.Comment).HasMaxLength(1000).IsRequired();
            b.Property(f => f.AdminReply).HasMaxLength(1000);
            b.ToTable(t => t.HasCheckConstraint("CK_Feedback_Rating", "Rating BETWEEN 1 AND 5"));
        });

        builder.Entity<ContactMessage>(b =>
        {
            b.Property(m => m.Name).HasMaxLength(100).IsRequired();
            b.Property(m => m.MobileNumber).HasMaxLength(20).IsRequired();
            b.Property(m => m.Email).HasMaxLength(256);
            b.Property(m => m.Message).HasMaxLength(1500).IsRequired();
        });

        builder.Entity<Department>(b =>
        {
            b.Property(d => d.Name).HasMaxLength(80).IsRequired();
            b.Property(d => d.Description).HasMaxLength(300);
            b.HasIndex(d => d.Name).IsUnique();
        });

        builder.Entity<Employee>(b =>
        {
            b.Property(e => e.UserId).HasMaxLength(450).IsRequired();
            b.Property(e => e.EmployeeCode).HasMaxLength(20).IsRequired();
            b.Property(e => e.FullName).HasMaxLength(100).IsRequired();
            b.Property(e => e.Email).HasMaxLength(256).IsRequired();
            b.Property(e => e.MobileNumber).HasMaxLength(20).IsRequired();
            b.Property(e => e.Designation).HasMaxLength(80);
            b.Property(e => e.MonthlySalary).HasPrecision(18, 2);
            b.HasOne(e => e.Department).WithMany(d => d.Employees).HasForeignKey(e => e.DepartmentId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(e => e.UserId).IsUnique();
            b.HasIndex(e => e.EmployeeCode);
        });

        builder.Entity<Attendance>(b =>
        {
            b.Property(a => a.Note).HasMaxLength(300);
            b.Property(a => a.AdminRemark).HasMaxLength(300);
            b.Property(a => a.SelfieKey).HasMaxLength(200);
            b.HasOne(a => a.Employee).WithMany(e => e.Attendances).HasForeignKey(a => a.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(a => new { a.EmployeeId, a.Date }).IsUnique(); // one check-in per day
            b.HasIndex(a => a.Status);
        });

        builder.Entity<CustomerBill>(b =>
        {
            b.Property(x => x.CustomerId).HasMaxLength(450);
            b.Property(x => x.CustomerName).HasMaxLength(100).IsRequired();
            b.Property(x => x.MobileNumber).HasMaxLength(20).IsRequired();
            b.Property(x => x.Title).HasMaxLength(120).IsRequired();
            b.Property(x => x.TotalAmount).HasPrecision(18, 2);
            b.Property(x => x.Discount).HasPrecision(18, 2);
            b.Property(x => x.Note).HasMaxLength(500);
            b.HasOne(x => x.Inquiry).WithMany().HasForeignKey(x => x.InquiryId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(x => x.InquiryId).IsUnique(); // one bill per inquiry
            b.HasIndex(x => x.CustomerId);
        });

        builder.Entity<CustomerPayment>(b =>
        {
            b.Property(p => p.Amount).HasPrecision(18, 2);
            b.Property(p => p.Note).HasMaxLength(300);
            b.Property(p => p.GatewayPaymentId).HasMaxLength(60);
            b.HasIndex(p => p.GatewayPaymentId).IsUnique();
            b.HasOne(p => p.CustomerBill).WithMany(x => x.Payments).HasForeignKey(p => p.CustomerBillId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<OnlinePayment>(b =>
        {
            b.Property(p => p.OrderId).HasMaxLength(60).IsRequired();
            b.Property(p => p.Amount).HasPrecision(18, 2);
            b.HasIndex(p => p.OrderId).IsUnique();
        });

        builder.Entity<Shoot>(b =>
        {
            b.Property(s => s.Title).HasMaxLength(120).IsRequired();
            b.Property(s => s.CustomerId).HasMaxLength(450);
            b.Property(s => s.CustomerName).HasMaxLength(100).IsRequired();
            b.Property(s => s.MobileNumber).HasMaxLength(20).IsRequired();
            b.Property(s => s.Location).HasMaxLength(200);
            b.Property(s => s.Note).HasMaxLength(1000);
            b.HasOne(s => s.Inquiry).WithMany().HasForeignKey(s => s.InquiryId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(s => s.Date);
            b.HasIndex(s => s.CustomerId);
        });

        builder.Entity<ShootAssignment>(b =>
        {
            b.Property(a => a.Job).HasMaxLength(60).IsRequired();
            b.Property(a => a.Fee).HasPrecision(18, 2);
            b.HasIndex(a => new { a.ShootId, a.EmployeeId }).IsUnique();
        });

        builder.Entity<ClientGallery>(b =>
        {
            b.Property(g => g.Title).HasMaxLength(120).IsRequired();
            b.Property(g => g.Token).HasMaxLength(40).IsRequired();
            b.Property(g => g.Pin).HasMaxLength(10).IsRequired();
            b.Property(g => g.GuestPin).HasMaxLength(10).IsRequired();
            b.HasOne(g => g.Shoot).WithMany().HasForeignKey(g => g.ShootId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(g => g.Token).IsUnique();
        });

        builder.Entity<GalleryPhoto>(b =>
        {
            b.Property(p => p.FileName).HasMaxLength(200).IsRequired();
            b.Property(p => p.FileKey).HasMaxLength(200).IsRequired();
            b.Property(p => p.PreviewKey).HasMaxLength(200).IsRequired();
            b.HasIndex(p => p.PublicId).IsUnique();
        });

        builder.Entity<GalleryFace>(b => b.Property(f => f.Descriptor).HasMaxLength(512));

        builder.Entity<Equipment>(b =>
        {
            b.Property(e => e.Name).HasMaxLength(100).IsRequired();
            b.Property(e => e.Category).HasMaxLength(60);
            b.Property(e => e.SerialNumber).HasMaxLength(80);
        });

        builder.Entity<EquipmentLoan>(b =>
        {
            b.Property(l => l.Note).HasMaxLength(300);
            b.HasIndex(l => l.EquipmentId).IsUnique().HasFilter("[ReturnedAt] IS NULL"); // one open loan per item
        });

        builder.Entity<OutgoingMessage>(b =>
        {
            b.Property(m => m.Key).HasMaxLength(100).IsRequired();
            b.Property(m => m.CustomerName).HasMaxLength(100).IsRequired();
            b.Property(m => m.MobileNumber).HasMaxLength(20).IsRequired();
            b.Property(m => m.Body).HasMaxLength(1000).IsRequired();
            b.Property(m => m.Parameters).HasMaxLength(1000).IsRequired();
            b.HasIndex(m => m.Key).IsUnique();
            b.HasIndex(m => m.Status);
        });

        builder.Entity<EmployeeTransaction>(b =>
        {
            b.Property(t => t.Amount).HasPrecision(18, 2);
            b.Property(t => t.Note).HasMaxLength(300);
            b.HasOne(t => t.Employee).WithMany(e => e.Transactions).HasForeignKey(t => t.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(t => new { t.EmployeeId, t.Date });
        });

        builder.Entity<LeaveRequest>(b =>
        {
            b.Property(l => l.Reason).HasMaxLength(500).IsRequired();
            b.Property(l => l.AdminRemark).HasMaxLength(300);
            b.HasOne(l => l.Employee).WithMany(e => e.LeaveRequests).HasForeignKey(l => l.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(l => l.Status);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added) entry.Entity.CreatedAt = DateTime.UtcNow;
            if (entry.State == EntityState.Modified) entry.Entity.UpdatedAt = DateTime.UtcNow;
        }
        return base.SaveChangesAsync(cancellationToken);
    }
}
