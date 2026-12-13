using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Administration;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using BuildLink.Api.Media;

namespace BuildLink.Api.Portfolios;

public static class PortfolioEndpoints
{
    public static void MapPortfolioEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/portfolio-projects", async (PortfolioInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(input) || !input.HasPublicationRights) return Results.BadRequest();
            if (!await CanManage(db, principal, input.ProfessionalProfileId, input.CompanyId, ct)) return Results.NotFound();
            var project = new PortfolioProject { Id = Guid.NewGuid(), ProfessionalProfileId = input.ProfessionalProfileId,
                CompanyId = input.CompanyId, Title = input.Title.Trim(), Description = input.Description.Trim(),
                Location = input.Location.Trim(), Category = input.Category.Trim(), CompletionYear = input.CompletionYear,
                ProjectStatus = input.ProjectStatus, Services = input.Services?.Trim(), Collaborators = input.Collaborators?.Trim(), AreaSquareMetres = input.AreaSquareMetres,
                IsPublished = false, Version = Guid.NewGuid() };
            db.PortfolioProjects.Add(project);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToResponse(project));
        }).RequireAuthorization();

        app.MapPut("/api/v1/portfolio-projects/{id:guid}", async (Guid id, PortfolioUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var project = await db.PortfolioProjects.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (project is null || !await CanManage(db, principal, project.ProfessionalProfileId, project.CompanyId, ct)) return Results.NotFound();
            if (!Valid(new PortfolioInput(project.ProfessionalProfileId, project.CompanyId, input.Title, input.Description,
                    input.Location, input.Category, input.CompletionYear, input.HasPublicationRights, input.ProjectStatus, input.Services, input.Collaborators, input.AreaSquareMetres)) || !input.HasPublicationRights) return Results.BadRequest();
            if (project.Version != input.Version || (project.IsSuppressed && input.IsPublished)) return Results.Conflict();
            project.Title = input.Title.Trim(); project.Description = input.Description.Trim(); project.Location = input.Location.Trim();
            project.Category = input.Category.Trim(); project.CompletionYear = input.CompletionYear;
            project.ProjectStatus = input.ProjectStatus; project.Services = input.Services?.Trim(); project.Collaborators = input.Collaborators?.Trim(); project.AreaSquareMetres = input.AreaSquareMetres;
            project.IsPublished = input.IsPublished; project.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(project));
        }).RequireAuthorization();

        app.MapGet("/api/v1/portfolio-projects/mine", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var projects = db.PortfolioProjects.AsNoTracking().Where(x =>
                db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
                db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator")));
            return Results.Ok(await projects.OrderBy(x => x.Title).ThenBy(x => x.Id)
                .Select(x => new PortfolioResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description,
                    x.Location, x.Category, x.CompletionYear, x.IsPublished, x.Version, x.ProjectStatus, x.Services, x.Collaborators, x.AreaSquareMetres)).Take(200).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapGet("/api/v1/portfolio-projects/mine/page", async (int? page, Guid? professionalProfileId, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            const int pageSize = 25;
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = db.PortfolioProjects.AsNoTracking().Where(x =>
                db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
                db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator")));
            if (professionalProfileId.HasValue) query = query.Where(x => x.ProfessionalProfileId == professionalProfileId);
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Title).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new PortfolioResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description,
                    x.Location, x.Category, x.CompletionYear, x.IsPublished, x.Version, x.ProjectStatus, x.Services, x.Collaborators, x.AreaSquareMetres)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<PortfolioResponse>>();

        app.MapDelete("/api/v1/portfolio-projects/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var project = await db.PortfolioProjects.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (project is null || !await CanManage(db, principal, project.ProfessionalProfileId, project.CompanyId, ct)) return Results.NotFound();
            var ownerUserId = await db.ProfessionalProfiles.Where(x => x.Id == project.ProfessionalProfileId).Select(x => x.UserId).SingleOrDefaultAsync(ct);
            if (ownerUserId is not null && await db.AccountRetentionHolds.AnyAsync(x => x.UserId == ownerUserId, ct)) return Results.Conflict();
            var keys = await db.PortfolioMedia.Where(x => x.ProjectId == id).Select(x => x.StorageKey).ToListAsync(ct);
            foreach (var key in keys) db.ScheduleStorageDeletion(key, ownerUserId: ownerUserId);
            db.PortfolioProjects.Remove(project);
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization().Produces(StatusCodes.Status204NoContent).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/portfolio-projects/{id:guid}", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var project = await db.PortfolioProjects.AsNoTracking().Where(x => x.Id == id && x.IsPublished && !x.IsSuppressed &&
                    ((x.ProfessionalProfileId != null && db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.IsPublished && !p.IsSuppressed)) ||
                     (x.CompanyId != null && db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed))))
                .Select(x => new PublicPortfolioResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description, x.Location, x.Category, x.CompletionYear, x.ProjectStatus, x.Services, x.Collaborators, x.AreaSquareMetres, db.PortfolioMedia.Where(m => m.ProjectId == x.Id && m.IsCover).Select(m => (Guid?)m.Id).FirstOrDefault()))
                .SingleOrDefaultAsync(ct);
            return project is null ? Results.NotFound() : Results.Ok(project);
        }).AllowAnonymous().Produces<PublicPortfolioResponse>();

        app.MapGet("/api/v1/portfolio-projects", async (Guid? professionalProfileId, Guid? companyId, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (professionalProfileId.HasValue == companyId.HasValue) return Results.BadRequest();
            var projects = db.PortfolioProjects.AsNoTracking().Where(x => x.IsPublished && !x.IsSuppressed &&
                ((professionalProfileId != null && x.ProfessionalProfileId == professionalProfileId &&
                  db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.IsPublished && !p.IsSuppressed)) ||
                 (companyId != null && x.CompanyId == companyId &&
                  db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed))));
            return Results.Ok(await projects.OrderBy(x => x.Title).ThenBy(x => x.Id).Take(100)
                .Select(x => new PublicPortfolioResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description, x.Location, x.Category, x.CompletionYear, x.ProjectStatus, x.Services, x.Collaborators, x.AreaSquareMetres, db.PortfolioMedia.Where(m => m.ProjectId == x.Id && m.IsCover).Select(m => (Guid?)m.Id).FirstOrDefault())).ToListAsync(ct));
        }).AllowAnonymous();

        app.MapGet("/api/v1/portfolio-projects/page", async (Guid? professionalProfileId, Guid? companyId, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (professionalProfileId.HasValue == companyId.HasValue || number is < 1 or > 10000) return Results.BadRequest();
            const int pageSize = 25;
            var query = db.PortfolioProjects.AsNoTracking().Where(x => x.IsPublished && !x.IsSuppressed &&
                ((professionalProfileId != null && x.ProfessionalProfileId == professionalProfileId &&
                  db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.IsPublished && !p.IsSuppressed)) ||
                 (companyId != null && x.CompanyId == companyId &&
                  db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed))));
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Title).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new PublicPortfolioResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description, x.Location, x.Category, x.CompletionYear, x.ProjectStatus, x.Services, x.Collaborators, x.AreaSquareMetres, db.PortfolioMedia.Where(m => m.ProjectId == x.Id && m.IsCover).Select(m => (Guid?)m.Id).FirstOrDefault())).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<PublicPortfolioResponse>>();
    }

    private static async Task<bool> CanManage(BuildLinkDbContext db, ClaimsPrincipal principal, Guid? profileId, Guid? companyId, CancellationToken ct)
    {
        if (profileId.HasValue == companyId.HasValue) return false;
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return profileId.HasValue
            ? await db.ProfessionalProfiles.AnyAsync(x => x.Id == profileId && x.UserId == userId, ct)
            : await db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator"), ct);
    }
    private static bool Valid(PortfolioInput x) =>
        x.ProfessionalProfileId.HasValue != x.CompanyId.HasValue &&
        !string.IsNullOrWhiteSpace(x.Title) && x.Title.Length <= 160 &&
        !string.IsNullOrWhiteSpace(x.Description) && x.Description.Length <= 5000 &&
        !string.IsNullOrWhiteSpace(x.Location) && x.Location.Length <= 160 &&
        !string.IsNullOrWhiteSpace(x.Category) && x.Category.Length <= 100 &&
        (!x.CompletionYear.HasValue || x.CompletionYear is >= 1800 and <= 2100) &&
        (x.ProjectStatus is null or "" or "Planned" or "In progress" or "Completed") &&
        (x.Services?.Length ?? 0) <= 1000 && (x.Collaborators?.Length ?? 0) <= 1000 &&
        (!x.AreaSquareMetres.HasValue || x.AreaSquareMetres is > 0 and <= 999999999999.99m);
    private static PortfolioResponse ToResponse(PortfolioProject x) =>
        new(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description, x.Location, x.Category, x.CompletionYear, x.IsPublished, x.Version, x.ProjectStatus, x.Services, x.Collaborators, x.AreaSquareMetres);
}

public sealed record PortfolioInput(Guid? ProfessionalProfileId, Guid? CompanyId, string Title, string Description, string Location, string Category, int? CompletionYear, bool HasPublicationRights, string? ProjectStatus = null, string? Services = null, string? Collaborators = null, decimal? AreaSquareMetres = null);
public sealed record PortfolioUpdate(string Title, string Description, string Location, string Category, int? CompletionYear, bool HasPublicationRights, bool IsPublished, Guid Version, string? ProjectStatus = null, string? Services = null, string? Collaborators = null, decimal? AreaSquareMetres = null);
public sealed record PortfolioResponse(Guid Id, Guid? ProfessionalProfileId, Guid? CompanyId, string Title, string Description, string Location, string Category, int? CompletionYear, bool IsPublished, Guid Version, string? ProjectStatus, string? Services, string? Collaborators, decimal? AreaSquareMetres);
public sealed record PublicPortfolioResponse(Guid Id, Guid? ProfessionalProfileId, Guid? CompanyId, string Title, string Description, string Location, string Category, int? CompletionYear, string? ProjectStatus, string? Services, string? Collaborators, decimal? AreaSquareMetres, Guid? CoverMediaId);
