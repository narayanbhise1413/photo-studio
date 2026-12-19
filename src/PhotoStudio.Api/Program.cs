using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using PhotoStudio.Api.Infrastructure;
using PhotoStudio.Application;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Infrastructure;
using PhotoStudio.Infrastructure.Identity;
using PhotoStudio.Infrastructure.Persistence;
using PhotoStudio.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

// ── Clean Architecture layers (same Application + Infrastructure as the MVC site) ──
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration); // JWT bearer replaces Identity cookies as the default scheme
builder.Services.AddAuthorization();

builder.Services.Configure<StudioSettings>(builder.Configuration.GetSection(StudioSettings.SectionName));

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// ── CORS: allowed front-end origins from Cors:AllowedOrigins (any origin in Development) ──
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    if (builder.Environment.IsDevelopment() && allowedOrigins.Length == 0) p.AllowAnyOrigin();
    else p.WithOrigins(allowedOrigins);
    p.AllowAnyHeader().AllowAnyMethod();
}));

// ── Rate limiting for login / register and the public contact form (per client IP) ──
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimitPolicies.Auth, ctx => FixedWindowPerIp(ctx, permits: 10));
    o.AddPolicy(RateLimitPolicies.PublicForms, ctx => FixedWindowPerIp(ctx, permits: 5));

    static RateLimitPartition<string> FixedWindowPerIp(HttpContext ctx, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });
});

// Allow bulk image uploads (up to 30 files x 10 MB).
const long maxUpload = 300L * 1024 * 1024;
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxUpload);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxUpload);

builder.Services.AddHealthChecks();

// ── Swagger / OpenAPI with a JWT "Authorize" button ──
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "PhotoStudio API", Version = "v1", Description = "REST API for the Abhi Kolekar Photography studio website." });

    var bearer = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the accessToken from POST /api/auth/login",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    o.AddSecurityDefinition("Bearer", bearer);
    o.AddSecurityRequirement(new OpenApiSecurityRequirement { [bearer] = [] });

    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) o.IncludeXmlComments(xml);
});

var app = builder.Build();

await app.Services.InitialiseDatabaseAsync();

app.UseExceptionHandler();
app.UseStatusCodePages(); // empty 401 / 403 / 404 responses get a problem-details body

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.DocumentTitle = "PhotoStudio API");
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Serve uploaded images from the shared web root, so "/uploads/..." URLs returned by the API resolve here too.
var webRoot = LocalFileStorageService.ResolveWebRoot(app.Environment, app.Services.GetRequiredService<IOptions<StorageSettings>>().Value);
var uploads = Directory.CreateDirectory(Path.Combine(webRoot, "uploads")).FullName;
app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(uploads), RequestPath = "/uploads" });

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Redirect(app.Environment.IsDevelopment() ? "/swagger" : "/health")).ExcludeFromDescription();

app.Run();

namespace PhotoStudio.Api.Infrastructure
{
    public static class RateLimitPolicies
    {
        public const string Auth = "auth";
        public const string PublicForms = "public-forms";
    }
}
