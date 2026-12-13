using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Discovery;

public static class SitemapEndpoints
{
    public static void MapSitemapEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/discovery/sitemap/{resource}", async (string resource, int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (resource is not ("professionals" or "companies" or "jobs") || number is < 1 or > 50000) return Results.BadRequest();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var query = resource switch
            {
                "professionals" => db.ProfessionalProfiles.AsNoTracking().Where(x => x.IsPublished && !x.IsSuppressed).Select(x => new { x.Id, x.Slug }),
                "companies" => db.Companies.AsNoTracking().Where(x => x.IsPublished && !x.IsSuppressed).Select(x => new { x.Id, x.Slug }),
                _ => from job in db.JobListings.AsNoTracking() join company in db.Companies.AsNoTracking() on job.CompanyId equals company.Id
                     where job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed &&
                           (job.ApplicationDeadline == null || job.ApplicationDeadline >= today)
                     select new { job.Id, job.Slug }
            };
            const int pageSize = 1000;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize).Select(x => x.Slug).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).AllowAnonymous().Produces<PagedResponse<string>>();
    }
}
