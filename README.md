# Abhi Kolekar Photography – Photo Studio Website

ASP.NET Core MVC (.NET 9) · Clean Architecture · CQRS (MediatR) · EF Core (SQL Server) · ASP.NET Identity · Bootstrap 5

A responsive, animated photography portfolio site (mobile + laptop) with an **Admin panel** and a **Customer area**.

## Run it

```bash
cd src/PhotoStudio.Web
dotnet run
```

Requires SQL Server (Express works: `.\SQLEXPRESS`). Open the URL shown in the console. On first run the database `PhotoStudioDb` is created from the Code First migrations and demo data is seeded automatically. Change `ConnectionStrings:DefaultConnection` in both `appsettings.json` files to use another server.

You can also open `PhotoStudio.sln` in Visual Studio 2022 and press **F5**.

| Role  | Login                                         |
|-------|-----------------------------------------------|
| Admin (Abhishek Kolekar) | `wwwomkar5253kolekar@gmail.com` / `Admin@123` |
| Customer | Register at **/Account/Register**          |

> Change the admin password and email in `appsettings.json` → `AdminUser` **before** the first run.

## Features

**Public website:** hero slider, stats counters, portfolio categories, masonry gallery with lightbox, services & prices, ratings and reviews, About, Contact (with map), floating WhatsApp button.

**Customer:** register/login · send booking inquiries (add / edit / delete) · track status timeline · WhatsApp opens automatically with the inquiry pre-filled · give feedback + 1–5 star rating (add / edit / delete) · edit profile and password.

**Admin:** dashboard with charts · Photos (multi-upload with drag & drop + progress bar, edit / replace image, delete, bulk delete, featured toggle) · Categories CRUD · Services CRUD · Inquiries (filter, search, status update, note, WhatsApp reply) · Feedback (approve / hide / reply / delete) · Customers (search, WhatsApp, delete) · Contact messages.

## Architecture

```
src/
├─ PhotoStudio.Domain          Entities (Category, Photo, StudioService, Inquiry, Feedback, ContactMessage), enums
├─ PhotoStudio.Application     CQRS: Commands / Queries + Handlers + FluentValidation validators,
│                              interfaces (IApplicationDbContext, IFileStorageService, IWhatsAppService, IIdentityService),
│                              pipeline behaviours (validation, performance logging)
├─ PhotoStudio.Infrastructure  EF Core DbContext + migrations, Identity, local image storage, WhatsApp service, seeder
├─ PhotoStudio.Web             MVC controllers (thin – they only send MediatR requests), Areas/Admin, Areas/Customer, views
└─ PhotoStudio.Api             REST API controllers (JWT, Swagger, ProblemDetails) over the same MediatR requests
```

Every feature lives in one file under `Application/Features/<Feature>/` and holds its DTOs, queries, commands, validators and handlers.

## REST API (`PhotoStudio.Api`)

A JWT-secured REST API on top of the same Application + Infrastructure layers – for a mobile app, React/Angular front end or Postman.

```bash
cd src/PhotoStudio.Api
dotnet run
```

Open **http://localhost:5146/swagger**, call `POST /api/auth/login`, click **Authorize** and paste the `accessToken`.
`PhotoStudio.Api.http` has ready-made requests for VS / VS Code / Rider.

The API uses the same SQL Server database as the MVC site (`PhotoStudioDb`) and image folder (`../PhotoStudio.Web/wwwroot/uploads`), so both apps show the same data. Uploaded images are also served by the API at `/uploads/...`.

| Area | Endpoints | Access |
|------|-----------|--------|
| Auth | `POST /api/auth/register`, `POST /api/auth/login` | public (rate limited) |
| Profile | `GET/PUT /api/profile`, `PUT /api/profile/password` | signed in |
| Studio | `GET /api/studio` | public |
| Categories | `GET /api/categories`, `GET /{id}` · `POST`, `PUT /{id}`, `DELETE /{id}` (multipart, `coverImage`) | public · admin |
| Photos | `GET /api/photos?category=&categoryId=&featured=&search=&page=&pageSize=`, `GET /{id}` · `POST` (multipart, `files`), `PUT /{id}`, `PATCH /{id}/featured`, `DELETE /{id}`, `POST /bulk-delete` | public · admin |
| Services | `GET /api/services`, `GET /{id}` · `POST`, `PUT /{id}`, `DELETE /{id}` (multipart, `image`) | public · admin |
| Inquiries | `GET /api/inquiries/mine`, `POST`, `PUT /{id}` · `GET /api/inquiries?status=&search=` , `PATCH /{id}/status` · `GET /{id}`, `DELETE /{id}` | customer · admin · owner/admin |
| Feedback | `GET /api/feedbacks`, `GET /summary` · `GET /mine`, `POST`, `PUT /{id}` · `PATCH /{id}/approval`, `PUT /{id}/reply` · `DELETE /{id}` | public · customer · admin · owner/admin |
| Contact | `POST /api/contact-messages` · `GET`, `PATCH /{id}/read`, `DELETE /{id}` | public (rate limited) · admin |
| Customers | `GET /api/customers?search=`, `DELETE /{id}` | admin |
| Dashboard | `GET /api/dashboard` | admin |
| Health | `GET /health` | public |

Errors are returned as RFC 7807 problem details (`400` with field `errors` for validation, `401`, `403`, `404`, `429`).

**Before production:** set a secret `Jwt:Key` (32+ characters) via environment variable `Jwt__Key` or user-secrets – it is only filled in `appsettings.Development.json` – and list your front-end URLs in `Cors:AllowedOrigins`.

## Database (EF Core Code First)

The schema is defined in code (`Domain/Entities` + `Infrastructure/Persistence/ApplicationDbContext.cs`) and created by the migrations in `Infrastructure/Persistence/Migrations`. Both apps apply pending migrations and seed data on startup.

After changing an entity, add a migration:

```bash
dotnet ef migrations add <Name> --project src/PhotoStudio.Infrastructure --startup-project src/PhotoStudio.Api --output-dir Persistence/Migrations
```

## WhatsApp

1. **Click-to-chat (works out of the box):** after an inquiry is sent, the customer is redirected to WhatsApp with all details pre-filled to the studio number. The admin gets "Reply on WhatsApp" buttons too.
   Set your real number in `appsettings.json`: `Studio:WhatsAppNumber` and `WhatsApp:AdminNumber` (country code + number, e.g. `919876543210`).
2. **Automatic messages (optional):** the server sends messages itself through the **Meta WhatsApp Cloud API**. Create an app at developers.facebook.com → WhatsApp, then set:
   ```json
   "WhatsApp": { "CloudApiEnabled": true, "PhoneNumberId": "...", "AccessToken": "..." }
   ```
   Meta only allows free-form text to users who have messaged you within the last 24 hours. For the first message you may need an approved template.

## Customise

- Studio name, phone, email, address, social links: `appsettings.json` → `Studio`
- Colours and fonts: `wwwroot/css/site.css` (`:root` variables)
- Demo images come from picsum.photos. Upload your own photos from **Admin → Photos → Upload** and delete the demo ones.

