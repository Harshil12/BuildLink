using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Portfolios;

public static class CollaboratorEndpoints
{
    public static void MapCollaboratorEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/portfolio-projects/{id:guid}/collaborators", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var visible = await db.PortfolioProjects.AnyAsync(x => x.Id == id && x.IsPublished && !x.IsSuppressed &&
                ((x.ProfessionalProfileId != null && db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.IsPublished && !p.IsSuppressed)) ||
                 (x.CompanyId != null && db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed))), ct);
            if (!visible) return Results.NotFound();
            return Results.Ok(await db.ProjectCollaborators.AsNoTracking().Where(x => x.ProjectId == id).OrderBy(x => x.Name).ThenBy(x => x.Id)
                .Select(x => new PublicCollaboratorResponse(x.Name, x.Role)).Take(50).ToListAsync(ct));
        }).AllowAnonymous();
        app.MapGet("/api/v1/portfolio-projects/{id:guid}/collaborators/mine", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, id, principal, ct)) return Results.NotFound();
            return Results.Ok(await db.ProjectCollaborators.AsNoTracking().Where(x => x.ProjectId == id).OrderBy(x => x.Name).ThenBy(x => x.Id)
                .Select(x => new CollaboratorResponse(x.Id, x.Name, x.Role, x.Version)).Take(50).ToListAsync(ct));
        }).RequireAuthorization();
        app.MapPost("/api/v1/portfolio-projects/{id:guid}/collaborators", async (Guid id, CollaboratorInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(input)) return Results.BadRequest();
            if (!await CanManage(db, id, principal, ct)) return Results.NotFound();
            if (await db.ProjectCollaborators.CountAsync(x => x.ProjectId == id, ct) >= 50) return Results.Conflict();
            var item = new ProjectCollaborator { Id = Guid.NewGuid(), ProjectId = id, Name = input.Name.Trim(), Role = input.Role.Trim(), Version = Guid.NewGuid() };
            db.ProjectCollaborators.Add(item); await db.SaveChangesAsync(ct);
            return Results.Ok(new CollaboratorResponse(item.Id, item.Name, item.Role, item.Version));
        }).RequireAuthorization();
        app.MapPut("/api/v1/portfolio-collaborators/{id:guid}", async (Guid id, CollaboratorUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(new CollaboratorInput(input.Name, input.Role))) return Results.BadRequest();
            var item = await db.ProjectCollaborators.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item is null || !await CanManage(db, item.ProjectId, principal, ct)) return Results.NotFound();
            if (item.Version != input.Version) return Results.Conflict();
            item.Name = input.Name.Trim(); item.Role = input.Role.Trim(); item.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new CollaboratorResponse(item.Id, item.Name, item.Role, item.Version));
        }).RequireAuthorization();
        app.MapDelete("/api/v1/portfolio-collaborators/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var item = await db.ProjectCollaborators.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item is null || !await CanManage(db, item.ProjectId, principal, ct)) return Results.NotFound();
            db.ProjectCollaborators.Remove(item);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization();
    }
    private static bool Valid(CollaboratorInput input) => !string.IsNullOrWhiteSpace(input.Name) && input.Name.Length <= 160 && !string.IsNullOrWhiteSpace(input.Role) && input.Role.Length <= 160;
    private static Task<bool> CanManage(BuildLinkDbContext db, Guid id, ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.PortfolioProjects.AnyAsync(x => x.Id == id &&
            (db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
             db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator"))), ct);
    }
}
public sealed record CollaboratorInput(string Name, string Role);
public sealed record CollaboratorUpdate(string Name, string Role, Guid Version);
public sealed record CollaboratorResponse(Guid Id, string Name, string Role, Guid Version);
public sealed record PublicCollaboratorResponse(string Name, string Role);
