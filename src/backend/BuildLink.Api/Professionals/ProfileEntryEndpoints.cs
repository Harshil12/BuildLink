using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Professionals;

public static class ProfileEntryEndpoints
{
    private static readonly string[] Kinds = ["Qualification", "Certification", "Registration", "Experience", "Skill", "Software", "Language"];
    public static void MapProfileEntryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/profile-entries/mine", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await (from entry in db.ProfileEntries.AsNoTracking()
                                     join profile in db.ProfessionalProfiles on entry.ProfileId equals profile.Id
                                     where profile.UserId == userId
                                     orderby entry.Kind, entry.Title
                                     select new ProfileEntryResponse(entry.Id, entry.Kind, entry.Title, entry.Organisation, entry.Description, entry.StartYear, entry.EndYear, entry.Version))
                .Take(200).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapGet("/api/v1/profile-entries/mine/page", async (int? page, string? kind, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000 || (kind is not null && !Kinds.Contains(kind))) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = from entry in db.ProfileEntries.AsNoTracking() join profile in db.ProfessionalProfiles.AsNoTracking() on entry.ProfileId equals profile.Id
                        where profile.UserId == userId && (kind == null || entry.Kind == kind) select entry;
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Kind).ThenBy(x => x.Title).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new ProfileEntryResponse(x.Id, x.Kind, x.Title, x.Organisation, x.Description, x.StartYear, x.EndYear, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<ProfileEntryResponse>>();

        app.MapPost("/api/v1/profile-entries", async (ProfileEntryInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(input)) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var profile = await db.ProfessionalProfiles.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (profile is null) return Results.Conflict();
            var entry = new ProfileEntry { Id = Guid.NewGuid(), ProfileId = profile.Id, Kind = input.Kind, Title = input.Title.Trim(),
                Organisation = input.Organisation.Trim(), Description = input.Description.Trim(), StartYear = input.StartYear,
                EndYear = input.EndYear, Version = Guid.NewGuid() };
            db.ProfileEntries.Add(entry);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToResponse(entry));
        }).RequireAuthorization();

        app.MapPut("/api/v1/profile-entries/{id:guid}", async (Guid id, ProfileEntryUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var entry = await (from item in db.ProfileEntries join profile in db.ProfessionalProfiles on item.ProfileId equals profile.Id
                               where item.Id == id && profile.UserId == userId select item).SingleOrDefaultAsync(ct);
            if (entry is null) return Results.NotFound();
            if (!Valid(new ProfileEntryInput(input.Kind, input.Title, input.Organisation, input.Description, input.StartYear, input.EndYear))) return Results.BadRequest();
            if (entry.Version != input.Version) return Results.Conflict();
            entry.Kind = input.Kind; entry.Title = input.Title.Trim(); entry.Organisation = input.Organisation.Trim();
            entry.Description = input.Description.Trim(); entry.StartYear = input.StartYear; entry.EndYear = input.EndYear; entry.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(entry));
        }).RequireAuthorization();

        app.MapDelete("/api/v1/profile-entries/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var entry = await (from item in db.ProfileEntries join profile in db.ProfessionalProfiles on item.ProfileId equals profile.Id
                               where item.Id == id && profile.UserId == userId select item).SingleOrDefaultAsync(ct);
            if (entry is null) return Results.NotFound();
            db.ProfileEntries.Remove(entry);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapGet("/api/v1/professionals/{id:guid}/entries", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await (from entry in db.ProfileEntries.AsNoTracking()
                              join profile in db.ProfessionalProfiles.AsNoTracking() on entry.ProfileId equals profile.Id
                              where profile.Id == id && profile.IsPublished && !profile.IsSuppressed
                              orderby entry.Kind, entry.Title
                              select new PublicProfileEntryResponse(entry.Id, entry.Kind, entry.Title, entry.Organisation, entry.Description, entry.StartYear, entry.EndYear))
                .Take(200).ToListAsync(ct))).AllowAnonymous();
        app.MapGet("/api/v1/professionals/{id:guid}/entries/page", async (Guid id, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var query = from entry in db.ProfileEntries.AsNoTracking() join profile in db.ProfessionalProfiles.AsNoTracking() on entry.ProfileId equals profile.Id
                        where profile.Id == id && profile.IsPublished && !profile.IsSuppressed select entry;
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Kind).ThenBy(x => x.Title).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new PublicProfileEntryResponse(x.Id, x.Kind, x.Title, x.Organisation, x.Description, x.StartYear, x.EndYear)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<PublicProfileEntryResponse>>();
    }
    private static bool Valid(ProfileEntryInput x) => Kinds.Contains(x.Kind) && !string.IsNullOrWhiteSpace(x.Title) && x.Title.Length <= 160 &&
        x.Organisation is not null && x.Organisation.Length <= 160 && x.Description is not null && x.Description.Length <= 2000 &&
        (!x.StartYear.HasValue || x.StartYear is >= 1800 and <= 2100) && (!x.EndYear.HasValue || x.EndYear is >= 1800 and <= 2100) &&
        (!x.StartYear.HasValue || !x.EndYear.HasValue || x.StartYear <= x.EndYear);
    private static ProfileEntryResponse ToResponse(ProfileEntry x) => new(x.Id, x.Kind, x.Title, x.Organisation, x.Description, x.StartYear, x.EndYear, x.Version);
}
public sealed record ProfileEntryInput(string Kind, string Title, string Organisation, string Description, int? StartYear, int? EndYear);
public sealed record ProfileEntryUpdate(string Kind, string Title, string Organisation, string Description, int? StartYear, int? EndYear, Guid Version);
public sealed record ProfileEntryResponse(Guid Id, string Kind, string Title, string Organisation, string Description, int? StartYear, int? EndYear, Guid Version);
public sealed record PublicProfileEntryResponse(Guid Id, string Kind, string Title, string Organisation, string Description, int? StartYear, int? EndYear);
