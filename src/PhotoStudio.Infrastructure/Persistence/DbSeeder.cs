using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PhotoStudio.Application.Common;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Domain.Entities;
using PhotoStudio.Infrastructure.Identity;

namespace PhotoStudio.Infrastructure.Persistence;

/// <summary>Applies migrations and seeds roles, the admin account and demo content on first run.</summary>
public static class DbSeeder
{
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DbSeeder));
        var db = sp.GetRequiredService<ApplicationDbContext>();

        try
        {
            await db.Database.MigrateAsync();

            // The website and the API start together: the lock lets only one of them seed a new database, the other waits.
            // It belongs to the connection, so the connection stays open until seeding is done.
            await db.Database.OpenConnectionAsync();
            try
            {
                await db.Database.ExecuteSqlRawAsync("""
                    DECLARE @result int;
                    EXEC @result = sp_getapplock @Resource = 'PhotoStudio.Seed', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 25000;
                    IF @result < 0 THROW 50000, 'Timed out waiting for another app to finish seeding the database.', 1;
                    """);
                await SeedIdentityAsync(sp);
                await SeedContentAsync(db);
                await db.Database.ExecuteSqlRawAsync("EXEC sp_releaseapplock @Resource = 'PhotoStudio.Seed', @LockOwner = 'Session';");
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while initialising the database.");
            throw;
        }
    }

    private static async Task SeedIdentityAsync(IServiceProvider sp)
    {
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var config = sp.GetRequiredService<IConfiguration>().GetSection("AdminUser");

        foreach (var role in new[] { Roles.Admin, Roles.Customer, Roles.Employee, Roles.Manager })
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        var email = config["Email"] ?? "wwwomkar5253kolekar@gmail.com";
        if (await userManager.FindByEmailAsync(email) is null)
        {
            var admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = config["FullName"] ?? "Abhishek Kolekar",
                PhoneNumber = config["Mobile"],
                City = "Phaltan"
            };
            var result = await userManager.CreateAsync(admin, config["Password"] ?? "Admin@123");
            if (result.Succeeded) await userManager.AddToRoleAsync(admin, Roles.Admin);
        }
    }

    private static string Img(string seed, int w = 900, int h = 1200) => $"https://picsum.photos/seed/{seed}/{w}/{h}";

    private static async Task SeedContentAsync(ApplicationDbContext db)
    {
        if (!await db.Categories.AnyAsync())
        {
            var categories = new (string Name, string Desc)[]
            {
                ("Wedding", "Timeless wedding stories – rituals, emotions and celebrations."),
                ("Pre-Wedding", "Cinematic couple shoots at breathtaking locations."),
                ("Maternity", "Graceful portraits celebrating motherhood."),
                ("New Born", "Soft, safe and adorable baby portraits."),
                ("Portfolio", "Professional model and actor portfolios."),
                ("Commercial", "Product and brand photography that sells.")
            };

            var order = 1;
            foreach (var (name, desc) in categories)
            {
                var category = new Category { Name = name, Slug = SlugHelper.ToSlug(name), Description = desc, DisplayOrder = order++ };
                for (var i = 1; i <= 6; i++)
                {
                    var portrait = i % 3 != 0;
                    category.Photos.Add(new Photo
                    {
                        Title = $"{name} Story {i}",
                        ImageUrl = Img($"{category.Slug}{i}", portrait ? 900 : 1200, portrait ? 1200 : 800),
                        IsFeatured = i <= 2,
                        DisplayOrder = i
                    });
                }
                db.Categories.Add(category);
            }
        }

        if (!await db.StudioServices.AnyAsync())
        {
            db.StudioServices.AddRange(
                new StudioService { Name = "Wedding", Icon = "bi-heart-fill", StartingPrice = 75000, DisplayOrder = 1, ImageUrl = Img("svc-wedding", 800, 600), ShortDescription = "Complete candid + traditional coverage of your big day with a premium album." },
                new StudioService { Name = "Pre-Wedding", Icon = "bi-camera-reels-fill", StartingPrice = 25000, DisplayOrder = 2, ImageUrl = Img("svc-prewed", 800, 600), ShortDescription = "Story-driven couple shoot with cinematic teaser video." },
                new StudioService { Name = "Maternity", Icon = "bi-flower1", StartingPrice = 12000, DisplayOrder = 3, ImageUrl = Img("svc-maternity", 800, 600), ShortDescription = "Elegant studio or outdoor maternity portraits." },
                new StudioService { Name = "New Born & Baby", Icon = "bi-balloon-heart-fill", StartingPrice = 10000, DisplayOrder = 4, ImageUrl = Img("svc-baby", 800, 600), ShortDescription = "Gentle, themed new-born shoots with props." },
                new StudioService { Name = "Commercial Product", Icon = "bi-bag-fill", StartingPrice = 8000, DisplayOrder = 5, ImageUrl = Img("svc-product", 800, 600), ShortDescription = "E-commerce and catalogue product photography." },
                new StudioService { Name = "Portfolio Shoot", Icon = "bi-person-bounding-box", StartingPrice = 9000, DisplayOrder = 6, ImageUrl = Img("svc-portfolio", 800, 600), ShortDescription = "Model, actor and personal branding portfolios." },
                new StudioService { Name = "Corporate Headshots", Icon = "bi-briefcase-fill", StartingPrice = 5000, DisplayOrder = 7, ImageUrl = Img("svc-corporate", 800, 600), ShortDescription = "Professional headshots for teams and LinkedIn." },
                new StudioService { Name = "Other Events", Icon = "bi-stars", StartingPrice = 7000, DisplayOrder = 8, ImageUrl = Img("svc-events", 800, 600), ShortDescription = "Birthdays, engagements, festivals and corporate events." });
        }

        if (!await db.Feedbacks.AnyAsync())
        {
            db.Feedbacks.AddRange(
                new Feedback { CustomerId = "seed", CustomerName = "Priya & Rohan", Rating = 5, IsApproved = true, Comment = "Our wedding photos are pure magic! Every emotion was captured beautifully. Highly recommended." },
                new Feedback { CustomerId = "seed", CustomerName = "Sneha Patil", Rating = 5, IsApproved = true, Comment = "The maternity shoot was so comfortable and the pictures came out stunning. Thank you!" },
                new Feedback { CustomerId = "seed", CustomerName = "Amit Deshmukh", Rating = 4, IsApproved = true, Comment = "Very professional team for our product catalogue shoot. Quick delivery and great quality." });
        }

        await db.SaveChangesAsync();
    }
}
