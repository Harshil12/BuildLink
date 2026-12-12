using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Companies;

public static class CompanySpecialisationEndpoints
{
    public static void MapCompanySpecialisationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{id:guid}/specialisations", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await db.Companies.AnyAsync(x => x.Id == id && x.IsPublished && !x.IsSuppressed, ct)) return Results.NotFound();
            return Results.Ok(await (from link in db.CompanySpecialisations.AsNoTracking() join item in db.Specialisations.AsNoTracking() on link.SpecialisationId equals item.Id
                where link.CompanyId == id && item.IsActive orderby item.Name select new CompanySpecialisationResponse(item.Id, item.Name)).ToListAsync(ct));
        }).AllowAnonymous();
        app.MapGet("/api/v1/companies/{id:guid}/specialisations/mine", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, id, principal, ct)) return Results.NotFound();
            var company = await db.Companies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (company is null) return Results.NotFound();
            return Results.Ok(new CompanySpecialisationSelection(company.Version, await db.CompanySpecialisations.Where(x => x.CompanyId == id).Select(x => x.SpecialisationId).ToListAsync(ct)));
        }).RequireAuthorization();
        app.MapPut("/api/v1/companies/{id:guid}/specialisations", async (Guid id, CompanySpecialisationUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, id, principal, ct)) return Results.NotFound();
            if (input.Specialisations is null || input.Specialisations.Length > 100 || input.Specialisations.Distinct().Count() != input.Specialisations.Length) return Results.BadRequest();
            var company = await db.Companies.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (company is null) return Results.NotFound();
            if (company.Version != input.Version) return Results.Conflict();
            if (await db.Specialisations.CountAsync(x => input.Specialisations.Contains(x.Id) && x.IsActive, ct) != input.Specialisations.Length) return Results.BadRequest();
            var old = await db.CompanySpecialisations.Where(x => x.CompanyId == id).ToListAsync(ct);
            db.CompanySpecialisations.RemoveRange(old.Where(x => !input.Specialisations.Contains(x.SpecialisationId)));
            db.CompanySpecialisations.AddRange(input.Specialisations.Except(old.Select(x => x.SpecialisationId)).Select(item => new CompanySpecialisation { CompanyId = id, SpecialisationId = item }));
            company.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new CompanySpecialisationSelection(company.Version, input.Specialisations.ToList()));
        }).RequireAuthorization();
    }
    private static Task<bool> CanManage(BuildLinkDbContext db, Guid id, ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.CompanyMembers.AnyAsync(x => x.CompanyId == id && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator"), ct);
    }
}
public sealed record CompanySpecialisationResponse(Guid Id, string Name);
public sealed record CompanySpecialisationSelection(Guid Version, List<Guid> Specialisations);
public sealed record CompanySpecialisationUpdate(Guid Version, Guid[] Specialisations);
