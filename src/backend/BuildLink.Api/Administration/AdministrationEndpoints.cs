using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;

namespace BuildLink.Api.Administration;

public sealed record AdminContentResponse(Guid Id, string Name, bool IsPublished, bool IsSuppressed, Guid Version);
public sealed record AdminContentDetail(Guid Id, string Name, string Description, string Context, bool IsPublished, bool IsSuppressed, Guid Version);
public sealed record ModerationDecision(string Action, string Reason, Guid Version);
public sealed record ModerationMedia(Guid Id, string Label);

public static class AdministrationEndpoints
{
    public static void MapAdministrationEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/storage-cleanup", async (BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var pending = await db.StorageDeletions.AsNoTracking().CountAsync(ct);
            var retried = await db.StorageDeletions.AsNoTracking().CountAsync(x => x.Attempts > 0, ct);
            var oldest = await db.StorageDeletions.AsNoTracking().Select(x => (DateTime?)x.CreatedAtUtc).MinAsync(ct);
            var pendingUploads = await db.StorageUploadIntents.AsNoTracking().CountAsync(ct);
            var retriedUploads = await db.StorageUploadIntents.AsNoTracking().CountAsync(x => x.Attempts > 0, ct);
            var unattributedUploads = await db.StorageUploadIntents.AsNoTracking().CountAsync(x => x.OwnerUserId == null && x.DeletionRequestId == null, ct);
            return Results.Ok(new StorageCleanupStatus(pending, retried, oldest, storage.IsConfigured, pendingUploads, retriedUploads, unattributedUploads));
        }).Produces<StorageCleanupStatus>();
        admin.MapGet("/moderation", async (string? kind, string? q, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (kind is not ("professionals" or "companies" or "jobs" or "portfolio") || number is < 1 or > 10000 || q?.Length > 100) return Results.BadRequest();
            var pattern = "%" + (q?.Trim() ?? "").Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            var query = kind switch
            {
                "professionals" => db.ProfessionalProfiles.IgnoreQueryFilters().AsNoTracking().Where(x => EF.Functions.ILike(x.FullName, pattern, "\\"))
                    .Select(x => new { x.Id, Name = x.FullName, x.IsPublished, x.IsSuppressed, x.Version }),
                "companies" => db.Companies.AsNoTracking().Where(x => EF.Functions.ILike(x.Name, pattern, "\\"))
                    .Select(x => new { x.Id, x.Name, x.IsPublished, x.IsSuppressed, x.Version }),
                "jobs" => db.JobListings.AsNoTracking().Where(x => EF.Functions.ILike(x.Title, pattern, "\\"))
                    .Select(x => new { x.Id, Name = x.Title, x.IsPublished, x.IsSuppressed, x.Version }),
                _ => db.PortfolioProjects.AsNoTracking().Where(x => EF.Functions.ILike(x.Title, pattern, "\\"))
                    .Select(x => new { x.Id, Name = x.Title, x.IsPublished, x.IsSuppressed, x.Version })
            };
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new AdminContentResponse(x.Id, x.Name, x.IsPublished, x.IsSuppressed, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).Produces<PagedResponse<AdminContentResponse>>();
        admin.MapGet("/moderation/{kind}/{id:guid}", async (string kind, Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var item = kind switch
            {
                "professionals" => await db.ProfessionalProfiles.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new AdminContentDetail(x.Id, x.FullName, x.Biography, x.Headline + " · " + x.City, x.IsPublished, x.IsSuppressed, x.Version)).SingleOrDefaultAsync(ct),
                "companies" => await db.Companies.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new AdminContentDetail(x.Id, x.Name, x.Description, x.City, x.IsPublished, x.IsSuppressed, x.Version)).SingleOrDefaultAsync(ct),
                "jobs" => await db.JobListings.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new AdminContentDetail(x.Id, x.Title, x.Description, x.City, x.IsPublished, x.IsSuppressed, x.Version)).SingleOrDefaultAsync(ct),
                "portfolio" => await db.PortfolioProjects.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new AdminContentDetail(x.Id, x.Title, x.Description, x.Location, x.IsPublished, x.IsSuppressed, x.Version)).SingleOrDefaultAsync(ct),
                _ => null
            };
            return item is null ? Results.NotFound() : Results.Ok(item);
        });
        admin.MapGet("/moderation/{kind}/{id:guid}/media", async (string kind, Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (kind is not ("professionals" or "companies" or "portfolio")) return Results.NotFound();
            if (kind == "portfolio")
            {
                if (!await db.PortfolioProjects.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
                return Results.Ok(await db.PortfolioMedia.AsNoTracking().Where(x => x.ProjectId == id).OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
                    .Select(x => new ModerationMedia(x.Id, x.Caption)).Take(20).ToListAsync(ct));
            }
            var exists = kind == "professionals" ? await db.ProfessionalProfiles.IgnoreQueryFilters().AnyAsync(x => x.Id == id, ct)
                : await db.Companies.AnyAsync(x => x.Id == id, ct);
            if (!exists) return Results.NotFound();
            return Results.Ok(await db.BrandImages.AsNoTracking().Where(x => kind == "professionals" ? x.ProfessionalProfileId == id : x.CompanyId == id)
                .OrderBy(x => x.Kind).Select(x => new ModerationMedia(x.Id, x.Kind)).ToListAsync(ct));
        });
        admin.MapGet("/moderation/{kind}/{id:guid}/media/{mediaId:guid}", async (string kind, Guid id, Guid mediaId, HttpContext context,
            BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            if (kind is not ("professionals" or "companies" or "portfolio")) return Results.NotFound();
            var item = kind == "portfolio"
                ? await db.PortfolioMedia.AsNoTracking().Where(x => x.Id == mediaId && x.ProjectId == id).Select(x => new { x.StorageKey, x.ContentType }).SingleOrDefaultAsync(ct)
                : await db.BrandImages.AsNoTracking().Where(x => x.Id == mediaId && (kind == "professionals" ? x.ProfessionalProfileId == id : x.CompanyId == id))
                    .Select(x => new { x.StorageKey, x.ContentType }).SingleOrDefaultAsync(ct);
            if (item is null || item.ContentType is not ("image/jpeg" or "image/png")) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(await storage.GetAsync(item.StorageKey, ct), item.ContentType, enableRangeProcessing: false);
        });
        admin.MapPost("/moderation/{kind}/{id:guid}/decision", async (string kind, Guid id, ModerationDecision input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (kind is not ("professionals" or "companies" or "jobs" or "portfolio") || input.Action is not ("unpublish" or "restore") ||
                string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            var suppress = input.Action == "unpublish";
            switch (kind)
            {
                case "professionals":
                    var profile = await db.ProfessionalProfiles.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == id, ct);
                    if (profile is null) return Results.NotFound();
                    if (profile.Version != input.Version || profile.IsSuppressed == suppress) return Results.Conflict();
                    profile.IsSuppressed = suppress; if (suppress) profile.IsPublished = false; profile.Version = Guid.NewGuid(); break;
                case "companies":
                    var company = await db.Companies.SingleOrDefaultAsync(x => x.Id == id, ct);
                    if (company is null) return Results.NotFound();
                    if (company.Version != input.Version || company.IsSuppressed == suppress) return Results.Conflict();
                    company.IsSuppressed = suppress; if (suppress) company.IsPublished = false; company.Version = Guid.NewGuid(); break;
                case "jobs":
                    var job = await db.JobListings.SingleOrDefaultAsync(x => x.Id == id, ct);
                    if (job is null) return Results.NotFound();
                    if (job.Version != input.Version || job.IsSuppressed == suppress) return Results.Conflict();
                    job.IsSuppressed = suppress; if (suppress) job.IsPublished = false; job.Version = Guid.NewGuid(); break;
                default:
                    var project = await db.PortfolioProjects.SingleOrDefaultAsync(x => x.Id == id, ct);
                    if (project is null) return Results.NotFound();
                    if (project.Version != input.Version || project.IsSuppressed == suppress) return Results.Conflict();
                    project.IsSuppressed = suppress; if (suppress) project.IsPublished = false; project.Version = Guid.NewGuid(); break;
            }
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Action = "moderation." + input.Action,
                ResourceType = kind, ResourceId = id.ToString(), Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        });
        admin.MapGet("/users", async (string? q, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000 || q?.Length > 100) return Results.BadRequest();
            var users = db.Users.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var pattern = "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                users = users.Where(x => x.Email != null && EF.Functions.ILike(x.Email, pattern, "\\"));
            }
            var total = await users.CountAsync(ct);
            var items = await users.OrderBy(x => x.Email).ThenBy(x => x.Id).Skip((number - 1) * 50).Take(50)
                .Select(x => new AdminUserResponse(x.Id, x.Email, x.EmailConfirmed,
                    db.AccountModerations.Any(m => m.UserId == x.Id && m.IsSuspended))).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize = 50, total });
        });

        admin.MapPost("/users/{userId}/suspension", async (string userId, SuspensionInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, UserManager<IdentityUser> users, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000 || userId.Length > 450) return Results.BadRequest();
            var actor = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (actor == userId) return Results.BadRequest();
            var user = await users.FindByIdAsync(userId);
            if (user is null || await users.IsInRoleAsync(user, "Administrator")) return Results.NotFound();
            var item = await db.AccountModerations.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (item is null)
            {
                item = new AccountModeration { UserId = userId, IsSuspended = input.IsSuspended, Reason = input.Reason.Trim(), UpdatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
                db.AccountModerations.Add(item);
            }
            else
            {
                item.IsSuspended = input.IsSuspended; item.Reason = input.Reason.Trim(); item.UpdatedAtUtc = DateTime.UtcNow; item.Version = Guid.NewGuid();
            }
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = actor,
                Action = input.IsSuspended ? "user.suspended" : "user.restored", ResourceType = "User", ResourceId = userId, Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.NoContent();
        });
        admin.MapGet("/analytics", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(new
            {
                users = await db.Users.CountAsync(ct),
                companies = await db.Companies.CountAsync(ct),
                publishedProfessionals = await db.ProfessionalProfiles.CountAsync(x => x.IsPublished && !x.IsSuppressed, ct),
                publishedJobs = await (from job in db.JobListings join company in db.Companies on job.CompanyId equals company.Id
                    where job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed select job.Id).CountAsync(ct),
                pendingVerifications = await db.VerificationRequests.CountAsync(x => x.Status == "Pending", ct),
                openReports = await db.ContentReports.CountAsync(x => x.Status == "Open", ct)
            }));
        admin.MapGet("/categories", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.ProfessionalCategories.AsNoTracking().OrderBy(x => x.Name)
                .Select(x => new AdminCategoryResponse(x.Id, x.Name, x.Slug, x.IsActive)).ToListAsync(ct)));

        admin.MapPost("/categories", async (CategoryCreate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100 ||
                string.IsNullOrWhiteSpace(input.Slug) || input.Slug.Length > 100 ||
                !System.Text.RegularExpressions.Regex.IsMatch(input.Slug, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
                return Results.BadRequest();
            var category = new ProfessionalCategory { Id = Guid.NewGuid(), Name = input.Name.Trim(), Slug = input.Slug, IsActive = true };
            db.ProfessionalCategories.Add(category);
            Record(db, principal, "category.created", "ProfessionalCategory", category.Id);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new AdminCategoryResponse(category.Id, category.Name, category.Slug, category.IsActive));
        });

        admin.MapPut("/categories/{id:guid}", async (Guid id, CategoryUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100) return Results.BadRequest();
            var category = await db.ProfessionalCategories.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (category is null) return Results.NotFound();
            category.Name = input.Name.Trim();
            category.IsActive = input.IsActive;
            Record(db, principal, "category.updated", "ProfessionalCategory", id);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new AdminCategoryResponse(category.Id, category.Name, category.Slug, category.IsActive));
        });

        // Legacy actions do not carry a reason or expected version. They are retired rather than bypassing the decision contract.
        admin.MapPost("/professionals/{id:guid}/{action}", (string action) =>
            action is "unpublish" or "restore" ? Results.StatusCode(StatusCodes.Status410Gone) : Results.NotFound());
        admin.MapPost("/companies/{id:guid}/{action}", (string action) =>
            action is "unpublish" or "restore" ? Results.StatusCode(StatusCodes.Status410Gone) : Results.NotFound());
        admin.MapPost("/content/{kind}/{id:guid}/{action}", (string kind, string action) =>
            (kind is "jobs" or "portfolio") && (action is "unpublish" or "restore") ? Results.StatusCode(StatusCodes.Status410Gone) : Results.NotFound());

        admin.MapGet("/audit-logs", async (int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var total = await db.AuditLogs.CountAsync(ct);
            var entries = await db.AuditLogs.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
                .Skip((number - 1) * 50).Take(50)
                .Select(x => new AuditLogResponse(x.Id, x.ActorUserId, x.Action, x.ResourceType, x.ResourceId, x.Detail, x.CreatedAtUtc))
                .ToListAsync(ct);
            return Results.Ok(new { items = entries, page = number, pageSize = 50, total });
        });

    }

    private static void Record(BuildLinkDbContext db, ClaimsPrincipal principal, string action, string type, Guid id) =>
        db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
            Action = action, ResourceType = type, ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
}
public sealed record StorageCleanupStatus(int Pending, int Retried, DateTime? OldestCreatedAtUtc, bool StorageConfigured, int PendingUploads, int RetriedUploads, int UnattributedUploads);

public sealed record CategoryUpdate(string Name, bool IsActive);
public sealed record SuspensionInput(bool IsSuspended, string Reason);
public sealed record AdminUserResponse(string Id, string? Email, bool EmailConfirmed, bool IsSuspended);
public sealed record CategoryCreate(string Name, string Slug);
public sealed record AdminCategoryResponse(Guid Id, string Name, string Slug, bool IsActive);
public sealed record AuditLogResponse(Guid Id, string ActorUserId, string Action, string ResourceType, string ResourceId, string Detail, DateTime CreatedAtUtc);
