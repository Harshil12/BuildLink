using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
namespace BuildLink.Api.Professionals;
public static class TaxonomyEndpoints
{
    public static void MapTaxonomyEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/specialisations", async (Guid? categoryId, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var query = db.Specialisations.AsNoTracking().Where(x => x.IsActive);
            if (categoryId.HasValue) query = query.Where(x => x.CategoryId == categoryId);
            return Results.Ok(await query.OrderBy(x => x.Name).Take(500).Select(x => new TaxonomyResponse(x.Id, x.Name, x.CategoryId)).ToListAsync(ct));
        }).AllowAnonymous();
        app.MapGet("/api/v1/skills", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Skills.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Take(500)
                .Select(x => new TaxonomyResponse(x.Id, x.Name, null)).ToListAsync(ct))).AllowAnonymous();

        app.MapGet("/api/v1/specialisations/page", async (Guid? categoryId, string? search, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (page is < 1 or > 1000000 || search?.Length > 100) return Results.BadRequest();
            var query = db.Specialisations.AsNoTracking().Where(x => x.IsActive);
            if (categoryId.HasValue) query = query.Where(x => x.CategoryId == categoryId);
            if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => EF.Functions.ILike(x.Name, "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
            var number = Math.Clamp(page ?? 1, 1, 1000000); const int pageSize = 50;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new TaxonomyResponse(x.Id, x.Name, x.CategoryId)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<TaxonomyResponse>>();
        app.MapGet("/api/v1/skills/page", async (string? search, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (page is < 1 or > 1000000 || search?.Length > 100) return Results.BadRequest();
            var query = db.Skills.AsNoTracking().Where(x => x.IsActive);
            if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => EF.Functions.ILike(x.Name, "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
            var number = Math.Clamp(page ?? 1, 1, 1000000); const int pageSize = 50;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new TaxonomyResponse(x.Id, x.Name, null)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<TaxonomyResponse>>();
        app.MapGet("/api/v1/taxonomy/{kind}/lookup", async (string kind, string? ids, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (kind is not ("skills" or "specialisations")) return Results.NotFound();
            var parts = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length > 100 || parts.Any(x => !Guid.TryParse(x, out _))) return Results.BadRequest();
            var values = parts.Select(Guid.Parse).Distinct().ToArray();
            if (kind == "skills") return Results.Ok(await db.Skills.AsNoTracking().Where(x => values.Contains(x.Id))
                .Select(x => new TaxonomyResponse(x.Id, x.Name, null)).ToListAsync(ct));
            return Results.Ok(await db.Specialisations.AsNoTracking().Where(x => values.Contains(x.Id))
                .Select(x => new TaxonomyResponse(x.Id, x.Name, x.CategoryId)).ToListAsync(ct));
        }).AllowAnonymous().Produces<List<TaxonomyResponse>>();

        app.MapGet("/api/v1/profile-taxonomy/mine", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var profile = await db.ProfessionalProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (profile is null) return Results.NotFound();
            var specialisations = await db.ProfileSpecialisations.Where(x => x.ProfileId == profile.Id).Select(x => x.SpecialisationId).ToListAsync(ct);
            var skills = await db.ProfileSkills.Where(x => x.ProfileId == profile.Id).Select(x => x.SkillId).ToListAsync(ct);
            var additionalCategories = await db.ProfileCategories.Where(x => x.ProfileId == profile.Id && x.CategoryId != profile.CategoryId).Select(x => x.CategoryId).ToListAsync(ct);
            return Results.Ok(new { profile.CategoryId, profile.Version, specialisations, skills, additionalCategories });
        }).RequireAuthorization();

        app.MapPut("/api/v1/profile-categories/mine", async (ProfileCategoriesInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Categories is null || input.Categories.Length > 20 || input.Categories.Distinct().Count() != input.Categories.Length) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var profile = await db.ProfessionalProfiles.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (profile is null) return Results.NotFound();
            if (profile.Version != input.Version) return Results.Conflict();
            if (input.Categories.Contains(profile.CategoryId) || await db.ProfessionalCategories.CountAsync(x => input.Categories.Contains(x.Id) && x.IsActive, ct) != input.Categories.Length) return Results.BadRequest();
            var old = await db.ProfileCategories.Where(x => x.ProfileId == profile.Id).ToListAsync(ct);
            db.ProfileCategories.RemoveRange(old.Where(x => !input.Categories.Contains(x.CategoryId)));
            db.ProfileCategories.AddRange(input.Categories.Except(old.Select(x => x.CategoryId)).Select(id => new ProfileCategory { ProfileId = profile.Id, CategoryId = id }));
            profile.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new { profile.Version });
        }).RequireAuthorization();

        app.MapPut("/api/v1/profile-taxonomy/mine", async (ProfileTaxonomyInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Specialisations is null || input.Skills is null || input.Specialisations.Length > 50 || input.Skills.Length > 100 ||
                input.Specialisations.Distinct().Count() != input.Specialisations.Length || input.Skills.Distinct().Count() != input.Skills.Length)
                return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var profile = await db.ProfessionalProfiles.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (profile is null) return Results.NotFound();
            if (profile.Version != input.Version) return Results.Conflict();
            if (await db.Specialisations.CountAsync(x => input.Specialisations.Contains(x.Id) && x.IsActive && x.CategoryId == profile.CategoryId, ct) != input.Specialisations.Length ||
                await db.Skills.CountAsync(x => input.Skills.Contains(x.Id) && x.IsActive, ct) != input.Skills.Length) return Results.BadRequest();
            var oldSpecialisations = await db.ProfileSpecialisations.Where(x => x.ProfileId == profile.Id).ToListAsync(ct);
            var oldSkills = await db.ProfileSkills.Where(x => x.ProfileId == profile.Id).ToListAsync(ct);
            db.ProfileSpecialisations.RemoveRange(oldSpecialisations.Where(x => !input.Specialisations.Contains(x.SpecialisationId)));
            db.ProfileSkills.RemoveRange(oldSkills.Where(x => !input.Skills.Contains(x.SkillId)));
            db.ProfileSpecialisations.AddRange(input.Specialisations.Except(oldSpecialisations.Select(x => x.SpecialisationId))
                .Select(id => new ProfileSpecialisation { ProfileId = profile.Id, SpecialisationId = id }));
            db.ProfileSkills.AddRange(input.Skills.Except(oldSkills.Select(x => x.SkillId))
                .Select(id => new ProfileSkill { ProfileId = profile.Id, SkillId = id }));
            profile.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new { profile.Version });
        }).RequireAuthorization();

        app.MapGet("/api/v1/professionals/{id:guid}/taxonomy", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await db.ProfessionalProfiles.AnyAsync(x => x.Id == id && x.IsPublished && !x.IsSuppressed, ct)) return Results.NotFound();
            var primaryCategory = await (from profile in db.ProfessionalProfiles.AsNoTracking() join category in db.ProfessionalCategories.AsNoTracking() on profile.CategoryId equals category.Id
                                         where profile.Id == id select category.Name).SingleAsync(ct);
            var specialisations = await (from link in db.ProfileSpecialisations.AsNoTracking() join item in db.Specialisations.AsNoTracking() on link.SpecialisationId equals item.Id
                                         where link.ProfileId == id && item.IsActive orderby item.Name select item.Name).ToListAsync(ct);
            var skills = await (from link in db.ProfileSkills.AsNoTracking() join item in db.Skills.AsNoTracking() on link.SkillId equals item.Id
                                where link.ProfileId == id && item.IsActive orderby item.Name select item.Name).ToListAsync(ct);
            var categories = await (from link in db.ProfileCategories.AsNoTracking() join item in db.ProfessionalCategories.AsNoTracking() on link.CategoryId equals item.Id
                                    join profile in db.ProfessionalProfiles.AsNoTracking() on link.ProfileId equals profile.Id
                                    where link.ProfileId == id && item.IsActive && item.Id != profile.CategoryId orderby item.Name select item.Name).ToListAsync(ct);
            return Results.Ok(new { primaryCategory, specialisations, skills, additionalCategories = categories });
        }).AllowAnonymous();

        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/taxonomy/{kind}/page", async (string kind, string? search, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (kind is not ("skills" or "specialisations")) return Results.NotFound();
            if (page is < 1 or > 1000000 || search?.Length > 100) return Results.BadRequest();
            var pattern = "%" + (search?.Trim() ?? "").Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            var number = page ?? 1; const int pageSize = 50;
            if (kind == "skills")
            {
                var query = db.Skills.AsNoTracking().Where(x => EF.Functions.ILike(x.Name, pattern));
                var total = await query.CountAsync(ct);
                var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                    .Select(x => new AdminTaxonomyResponse(x.Id, x.Name, null, x.IsActive)).ToListAsync(ct);
                return Results.Ok(new { items, page = number, pageSize, total });
            }
            else
            {
                var query = db.Specialisations.AsNoTracking().Where(x => EF.Functions.ILike(x.Name, pattern));
                var total = await query.CountAsync(ct);
                var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                    .Select(x => new AdminTaxonomyResponse(x.Id, x.Name, x.CategoryId, x.IsActive)).ToListAsync(ct);
                return Results.Ok(new { items, page = number, pageSize, total });
            }
        }).Produces<PagedResponse<AdminTaxonomyResponse>>();
        admin.MapGet("/taxonomy", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(new
            {
                specialisations = await db.Specialisations.AsNoTracking().OrderBy(x => x.Name).Take(1000)
                    .Select(x => new AdminTaxonomyResponse(x.Id, x.Name, x.CategoryId, x.IsActive)).ToListAsync(ct),
                skills = await db.Skills.AsNoTracking().OrderBy(x => x.Name).Take(1000)
                    .Select(x => new AdminTaxonomyResponse(x.Id, x.Name, null, x.IsActive)).ToListAsync(ct)
            }));
        admin.MapPost("/taxonomy", async (TaxonomyInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Kind is not ("Skill" or "Specialisation") || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100 ||
                (input.Kind == "Specialisation") != input.CategoryId.HasValue) return Results.BadRequest();
            if (input.CategoryId.HasValue && !await db.ProfessionalCategories.AnyAsync(x => x.Id == input.CategoryId, ct)) return Results.NotFound();
            var id = Guid.NewGuid();
            if (input.Kind == "Skill") db.Skills.Add(new Skill { Id = id, Name = input.Name.Trim() });
            else db.Specialisations.Add(new Specialisation { Id = id, CategoryId = input.CategoryId!.Value, Name = input.Name.Trim() });
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "taxonomy.created", ResourceType = input.Kind, ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new { id });
        });
        admin.MapPut("/taxonomy/{kind}/{id:guid}", async (string kind, Guid id, TaxonomyUpdate input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100) return Results.BadRequest();
            if (kind == "skills")
            {
                var item = await db.Skills.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null) return Results.NotFound();
                item.Name = input.Name.Trim(); item.IsActive = input.IsActive;
            }
            else if (kind == "specialisations")
            {
                var item = await db.Specialisations.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null) return Results.NotFound();
                item.Name = input.Name.Trim(); item.IsActive = input.IsActive;
            }
            else return Results.NotFound();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "taxonomy.updated", ResourceType = kind, ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.NoContent();
        });
    }
}
public sealed record TaxonomyResponse(Guid Id, string Name, Guid? CategoryId);
public sealed record AdminTaxonomyResponse(Guid Id, string Name, Guid? CategoryId, bool IsActive);
public sealed record ProfileTaxonomyInput(Guid Version, Guid[] Specialisations, Guid[] Skills);
public sealed record ProfileCategoriesInput(Guid Version, Guid[] Categories);
public sealed record TaxonomyInput(string Kind, string Name, Guid? CategoryId);
public sealed record TaxonomyUpdate(string Name, bool IsActive);
