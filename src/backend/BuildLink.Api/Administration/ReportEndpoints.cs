using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Notifications;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
namespace BuildLink.Api.Administration;
public static class ReportEndpoints
{
    public static void MapReportEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/reports", async (ReportInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.ResourceType is not ("Professional" or "Company" or "Job" or "Portfolio") ||
                string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 2000) return Results.BadRequest();
            var visible = input.ResourceType switch
            {
                "Professional" => await db.ProfessionalProfiles.AnyAsync(x => x.Id == input.ResourceId && x.IsPublished && !x.IsSuppressed, ct),
                "Company" => await db.Companies.AnyAsync(x => x.Id == input.ResourceId && x.IsPublished && !x.IsSuppressed, ct),
                "Job" => await (from job in db.JobListings join company in db.Companies on job.CompanyId equals company.Id
                                where job.Id == input.ResourceId && job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed select job.Id).AnyAsync(ct),
                "Portfolio" => await db.PortfolioProjects.AnyAsync(x => x.Id == input.ResourceId && x.IsPublished && !x.IsSuppressed &&
                    ((x.ProfessionalProfileId != null && db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.IsPublished && !p.IsSuppressed)) ||
                     (x.CompanyId != null && db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed))), ct),
                _ => false
            };
            if (!visible) return Results.NotFound();
            var report = new ContentReport { Id = Guid.NewGuid(), ReporterUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                ResourceType = input.ResourceType, ResourceId = input.ResourceId, Reason = input.Reason.Trim(),
                Status = "Open", ResolutionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
            db.ContentReports.Add(report);
            await db.SaveChangesAsync(ct);
            return Results.Accepted();
        }).RequireAuthorization().RequireRateLimiting("enquiries");

        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/reports", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.ContentReports.AsNoTracking().Where(x => x.Status == "Open").OrderBy(x => x.CreatedAtUtc).Take(100)
                .Select(x => new ReportResponse(x.Id, x.ResourceType, x.ResourceId, x.Reason, x.Status, x.CreatedAtUtc, x.Version)).ToListAsync(ct)));
        admin.MapGet("/reports/page", async (int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            const int pageSize = 25;
            var query = db.ContentReports.AsNoTracking().Where(x => x.Status == "Open");
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
                .Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new ReportResponse(x.Id, x.ResourceType, x.ResourceId, x.Reason, x.Status, x.CreatedAtUtc, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).Produces<PagedResponse<ReportResponse>>();
        admin.MapPost("/reports/{id:guid}/resolve", async (Guid id, ReportResolution input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Status is not ("Resolved" or "Dismissed") || string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > 1000)
                return Results.BadRequest();
            var report = await db.ContentReports.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (report is null) return Results.NotFound();
            if (report.Status != "Open" || report.Version != input.Version) return Results.Conflict();
            report.Status = input.Status; report.ResolutionNote = input.Note.Trim(); report.Version = Guid.NewGuid();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "report." + input.Status.ToLowerInvariant(), ResourceType = "ContentReport", ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            if (report.ReporterUserId is not null) db.AddNotification(report.ReporterUserId, "A content report was reviewed.", "/account/notifications");
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        });
    }
}
public sealed record ReportInput(string ResourceType, Guid ResourceId, string Reason);
public sealed record ReportResolution(string Status, string Note, Guid Version);
public sealed record ReportResponse(Guid Id, string ResourceType, Guid ResourceId, string Reason, string Status, DateTime CreatedAtUtc, Guid Version);
