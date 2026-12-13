using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using BuildLink.Api.Administration;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Recruitment;

public static class ResumeEndpoints
{
    public static void MapResumeEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/account/resumes", async (ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, IObjectStorage storage, IFileScanner scanner, IWebHostEnvironment environment, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (!scanner.IsConfigured && !environment.IsDevelopment()) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (!context.Request.HasFormContentType) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            var name = form["name"].ToString().Trim();
            if (file is null || file.Length is < 8 or > 5_000_000 || string.IsNullOrWhiteSpace(name) || name.Length > 160)
                return Results.BadRequest();
            if (await db.ResumeDocuments.CountAsync(x => x.UserId == userId, ct) >= 10) return Results.Conflict();
            await using var stream = new MemoryStream();
            await file.CopyToAsync(stream, ct);
            var bytes = stream.ToArray();
            // Signature validation is not malware scanning; downloads are forced attachments.
            if (!bytes.AsSpan().StartsWith("%PDF-"u8) || !System.Text.Encoding.ASCII.GetString(bytes.AsSpan(Math.Max(0, bytes.Length - 1024))).Contains("%%EOF", StringComparison.Ordinal))
                return Results.BadRequest();
            if (scanner.IsConfigured)
            {
                var scan = await scanner.ScanAsync(bytes, ct);
                if (scan == ScanResult.Infected) return Results.BadRequest();
                if (scan != ScanResult.Clean) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
            stream.Position = 0;
            var id = Guid.NewGuid();
            var key = "resumes/" + Guid.NewGuid().ToString("N");
            await using var upload = await DurableUpload.BeginAsync(db, key, userId, ct);
            await storage.PutAsync(key, stream, "application/octet-stream", ct);
            var resume = new ResumeDocument { Id = id, UserId = userId, StorageKey = key, DisplayName = name, CreatedAtUtc = DateTime.UtcNow };
            db.ResumeDocuments.Add(resume);
            upload.Complete();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ResumeResponse(resume.Id, resume.DisplayName, resume.CreatedAtUtc));
        }).RequireAuthorization().RequireRateLimiting("uploads").WithMetadata(new RequestSizeLimitAttribute(6_000_000),
            new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 6_000_000 });

        app.MapGet("/api/v1/account/resumes", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await db.ResumeDocuments.AsNoTracking().Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAtUtc).Select(x => new ResumeResponse(x.Id, x.DisplayName, x.CreatedAtUtc)).Take(10).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapDelete("/api/v1/account/resumes/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var resume = await db.ResumeDocuments.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (resume is null) return Results.NotFound();
            if (await db.AccountRetentionHolds.AnyAsync(x => x.UserId == userId, ct)) return Results.Conflict();
            if (await db.JobApplications.AnyAsync(x => x.ResumeDocumentId == id, ct)) return Results.Conflict();
            db.ScheduleStorageDeletion(resume.StorageKey, ownerUserId: userId);
            db.ResumeDocuments.Remove(resume);
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23503" }) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization().Produces(StatusCodes.Status204NoContent).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/account/resumes/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var resume = await db.ResumeDocuments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (resume is null) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(await storage.GetAsync(resume.StorageKey, ct), "application/octet-stream", "resume.pdf");
        }).RequireAuthorization();

        app.MapGet("/api/v1/companies/{companyId:guid}/jobs/{jobId:guid}/applications/{applicationId:guid}/resume",
            async (Guid companyId, Guid jobId, Guid applicationId, ClaimsPrincipal principal, HttpContext context,
                BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId &&
                (x.Role == "Owner" || x.Role == "Administrator" || x.Role == "Recruiter"), ct)) return Results.NotFound();
            var resume = await (from application in db.JobApplications.AsNoTracking()
                                join job in db.JobListings.AsNoTracking() on application.JobId equals job.Id
                                join document in db.ResumeDocuments.AsNoTracking() on application.ResumeDocumentId equals document.Id
                                where application.Id == applicationId && job.Id == jobId && job.CompanyId == companyId &&
                                    application.Status != "Withdrawn" && document.UserId == application.UserId
                                select document).SingleOrDefaultAsync(ct);
            if (resume is null) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = userId!, Action = "application.resume_accessed",
                ResourceType = "JobApplication", ResourceId = applicationId.ToString(), CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync(ct);
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(await storage.GetAsync(resume.StorageKey, ct), "application/octet-stream", "resume.pdf");
        }).RequireAuthorization();
    }
}
public sealed record ResumeResponse(Guid Id, string DisplayName, DateTime CreatedAtUtc);
