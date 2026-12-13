using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Discovery;

public static class SavedEndpoints
{
    public static void MapSavedEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/saved/{kind}/{id:guid}", async (string kind, Guid id, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            switch (kind)
            {
                case "jobs":
                    var jobVisible = await (from job in db.JobListings join company in db.Companies on job.CompanyId equals company.Id
                                            where job.Id == id && job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed select job.Id).AnyAsync(ct);
                    if (!jobVisible) return Results.NotFound();
                    if (!await db.SavedJobs.AnyAsync(x => x.UserId == userId && x.JobId == id, ct))
                        db.SavedJobs.Add(new SavedJob { UserId = userId, JobId = id, CreatedAtUtc = DateTime.UtcNow });
                    break;
                case "professionals":
                    if (!await db.ProfessionalProfiles.AnyAsync(x => x.Id == id && x.IsPublished && !x.IsSuppressed, ct)) return Results.NotFound();
                    if (!await db.SavedProfessionals.AnyAsync(x => x.UserId == userId && x.ProfileId == id, ct))
                        db.SavedProfessionals.Add(new SavedProfessional { UserId = userId, ProfileId = id, CreatedAtUtc = DateTime.UtcNow });
                    break;
                case "companies":
                    if (!await db.Companies.AnyAsync(x => x.Id == id && x.IsPublished && !x.IsSuppressed, ct)) return Results.NotFound();
                    if (!await db.SavedCompanies.AnyAsync(x => x.UserId == userId && x.CompanyId == id, ct))
                        db.SavedCompanies.Add(new SavedCompany { UserId = userId, CompanyId = id, CreatedAtUtc = DateTime.UtcNow });
                    break;
                default: return Results.NotFound();
            }
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { }
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapDelete("/api/v1/saved/{kind}/{id:guid}", async (string kind, Guid id, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            switch (kind)
            {
                case "jobs":
                    var job = await db.SavedJobs.FindAsync([userId, id], ct);
                    if (job is not null) db.SavedJobs.Remove(job);
                    break;
                case "professionals":
                    var profile = await db.SavedProfessionals.FindAsync([userId, id], ct);
                    if (profile is not null) db.SavedProfessionals.Remove(profile);
                    break;
                case "companies":
                    var company = await db.SavedCompanies.FindAsync([userId, id], ct);
                    if (company is not null) db.SavedCompanies.Remove(company);
                    break;
                default: return Results.NotFound();
            }
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapGet("/api/v1/saved", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var jobs = await (from saved in db.SavedJobs.AsNoTracking() join job in db.JobListings.AsNoTracking() on saved.JobId equals job.Id
                              join company in db.Companies.AsNoTracking() on job.CompanyId equals company.Id
                              where saved.UserId == userId && job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed
                              orderby saved.CreatedAtUtc descending select new SavedItem(job.Id, job.Title, job.City)).Take(100).ToListAsync(ct);
            var professionals = await (from saved in db.SavedProfessionals.AsNoTracking() join profile in db.ProfessionalProfiles.AsNoTracking() on saved.ProfileId equals profile.Id
                                       where saved.UserId == userId && profile.IsPublished && !profile.IsSuppressed
                                       orderby saved.CreatedAtUtc descending select new SavedItem(profile.Id, profile.FullName, profile.City)).Take(100).ToListAsync(ct);
            var companies = await (from saved in db.SavedCompanies.AsNoTracking() join company in db.Companies.AsNoTracking() on saved.CompanyId equals company.Id
                                   where saved.UserId == userId && company.IsPublished && !company.IsSuppressed
                                   orderby saved.CreatedAtUtc descending select new SavedItem(company.Id, company.Name, company.City)).Take(100).ToListAsync(ct);
            return Results.Ok(new { jobs, professionals, companies });
        }).RequireAuthorization();

        app.MapGet("/api/v1/saved/{kind}/page", async (string kind, int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = kind switch
            {
                "jobs" => from saved in db.SavedJobs.AsNoTracking() join job in db.JobListings.AsNoTracking() on saved.JobId equals job.Id
                          join company in db.Companies.AsNoTracking() on job.CompanyId equals company.Id
                          where saved.UserId == userId && job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed
                          select new { job.Id, Name = job.Title, job.City, saved.CreatedAtUtc },
                "professionals" => from saved in db.SavedProfessionals.AsNoTracking() join profile in db.ProfessionalProfiles.AsNoTracking() on saved.ProfileId equals profile.Id
                                   where saved.UserId == userId && profile.IsPublished && !profile.IsSuppressed
                                   select new { profile.Id, Name = profile.FullName, profile.City, saved.CreatedAtUtc },
                "companies" => from saved in db.SavedCompanies.AsNoTracking() join company in db.Companies.AsNoTracking() on saved.CompanyId equals company.Id
                               where saved.UserId == userId && company.IsPublished && !company.IsSuppressed
                               select new { company.Id, Name = company.Name, company.City, saved.CreatedAtUtc },
                _ => null
            };
            if (query is null) return Results.NotFound();
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
                .Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new SavedItem(x.Id, x.Name, x.City)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<SavedItem>>();
    }
}
public sealed record SavedItem(Guid Id, string Name, string City);
