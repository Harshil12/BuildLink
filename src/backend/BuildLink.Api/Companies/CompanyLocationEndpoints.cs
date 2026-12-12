using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
namespace BuildLink.Api.Companies;
public static class CompanyLocationEndpoints
{
    public static void MapCompanyLocationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/companies/{companyId:guid}/locations/page", async (Guid companyId, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (page is < 1 or > 10000) return Results.BadRequest();
            if (!await db.Companies.AnyAsync(x => x.Id == companyId && x.IsPublished && !x.IsSuppressed, ct)) return Results.NotFound();
            return await LocationPage(db, companyId, page ?? 1, ct);
        }).AllowAnonymous().Produces<PagedResponse<LocationResponse>>();
        app.MapGet("/api/v1/companies/{companyId:guid}/locations/mine/page", async (Guid companyId, int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (page is < 1 or > 10000) return Results.BadRequest();
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            return await LocationPage(db, companyId, page ?? 1, ct);
        }).RequireAuthorization().Produces<PagedResponse<LocationResponse>>();
        app.MapGet("/api/v1/companies/{companyId:guid}/locations", async (Guid companyId, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await db.Companies.AnyAsync(x => x.Id == companyId && x.IsPublished && !x.IsSuppressed, ct)) return Results.NotFound();
            return Results.Ok(await db.CompanyLocations.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.City)
                .Select(x => new LocationResponse(x.Id, x.City, x.State, x.Country)).Take(100).ToListAsync(ct));
        }).AllowAnonymous();
        app.MapGet("/api/v1/companies/{companyId:guid}/locations/mine", async (Guid companyId, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            return Results.Ok(await db.CompanyLocations.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.City)
                .Select(x => new LocationResponse(x.Id, x.City, x.State, x.Country)).Take(100).ToListAsync(ct));
        }).RequireAuthorization();
        app.MapPost("/api/v1/companies/{companyId:guid}/locations", async (Guid companyId, LocationInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(input.City) || input.City.Length > 100 || string.IsNullOrWhiteSpace(input.State) || input.State.Length > 100 ||
                string.IsNullOrWhiteSpace(input.Country) || input.Country.Length > 100) return Results.BadRequest();
            var item = new CompanyLocation { Id = Guid.NewGuid(), CompanyId = companyId, City = input.City.Trim(), State = input.State.Trim(), Country = input.Country.Trim() };
            db.CompanyLocations.Add(item); await db.SaveChangesAsync(ct);
            return Results.Ok(new LocationResponse(item.Id, item.City, item.State, item.Country));
        }).RequireAuthorization();
        app.MapDelete("/api/v1/companies/{companyId:guid}/locations/{id:guid}", async (Guid companyId, Guid id, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var item = await db.CompanyLocations.SingleOrDefaultAsync(x => x.Id == id && x.CompanyId == companyId, ct);
            if (item is null) return Results.NotFound();
            db.CompanyLocations.Remove(item); await db.SaveChangesAsync(ct); return Results.NoContent();
        }).RequireAuthorization();
    }
    private static async Task<IResult> LocationPage(BuildLinkDbContext db, Guid companyId, int page, CancellationToken ct)
    {
        const int pageSize = 25;
        var query = db.CompanyLocations.AsNoTracking().Where(x => x.CompanyId == companyId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.City).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new LocationResponse(x.Id, x.City, x.State, x.Country)).ToListAsync(ct);
        return Results.Ok(new { items, page, pageSize, total });
    }
    private static Task<bool> CanManage(BuildLinkDbContext db, Guid companyId, ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator"), ct);
    }
}
public sealed record LocationInput(string City, string State, string Country);
public sealed record LocationResponse(Guid Id, string City, string State, string Country);
