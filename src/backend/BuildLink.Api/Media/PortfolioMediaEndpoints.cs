using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using BuildLink.Api.Administration;

namespace BuildLink.Api.Media;

public static class PortfolioMediaEndpoints
{
    public static void MapPortfolioMediaEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/portfolio-projects/{id:guid}/media", async (Guid id, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, IObjectStorage storage, IFileScanner scanner, IWebHostEnvironment environment, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var project = await db.PortfolioProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (project is null || !await CanManage(db, principal, project, ct)) return Results.NotFound();
            if (!context.Request.HasFormContentType) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            var caption = form["caption"].ToString().Trim();
            if (file is null || file.Length is <= 0 or > 5_000_000 || caption.Length > 300) return Results.BadRequest();
            var scan = await ImageUploadScanner.ScanAsync(file, scanner, environment, ct);
            if (scan == ScanResult.Infected) return Results.BadRequest();
            if (scan != ScanResult.Clean) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (await db.PortfolioMedia.CountAsync(x => x.ProjectId == id, ct) >= 20) return Results.Conflict();
            await using var input = file.OpenReadStream();
            using var codec = SKCodec.Create(input);
            if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png) ||
                codec.FrameCount > 1 || codec.Info.Width <= 0 || codec.Info.Height <= 0 ||
                codec.Info.Width > 4000 || codec.Info.Height > 4000 || (long)codec.Info.Width * codec.Info.Height > 16_000_000)
                return Results.BadRequest();
            using var bitmap = SKBitmap.Decode(codec);
            if (bitmap is null) return Results.BadRequest();
            using var image = SKImage.FromBitmap(bitmap);
            var format = codec.EncodedFormat == SKEncodedImageFormat.Png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg;
            using var encoded = image.Encode(format, 85);
            if (encoded is null || encoded.Size > 10_000_000) return Results.BadRequest();
            var mediaId = Guid.NewGuid();
            var key = "portfolio/" + id.ToString("N") + "/" + mediaId.ToString("N");
            var contentType = format == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg";
            await using var encodedStream = encoded.AsStream();
            await using var upload = await DurableUpload.BeginAsync(db, key, principal.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);
            await storage.PutAsync(key, encodedStream, contentType, ct);
            var media = new PortfolioMedia { Id = mediaId, ProjectId = id, StorageKey = key, ContentType = contentType,
                Caption = caption, CreatedAtUtc = DateTime.UtcNow };
            db.PortfolioMedia.Add(media);
            upload.Complete();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new PortfolioMediaResponse(media.Id, media.Caption, media.IsCover));
        }).RequireAuthorization().RequireRateLimiting("uploads").WithMetadata(new RequestSizeLimitAttribute(6_000_000),
            new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 6_000_000 });

        app.MapGet("/api/v1/portfolio-projects/{id:guid}/media", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var visible = await IsPublic(db, id, ct);
            if (!visible) return Results.NotFound();
            return Results.Ok(await db.PortfolioMedia.AsNoTracking().Where(x => x.ProjectId == id)
                .OrderByDescending(x => x.IsCover).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => new PortfolioMediaResponse(x.Id, x.Caption, x.IsCover)).Take(20).ToListAsync(ct));
        }).AllowAnonymous();

        app.MapGet("/api/v1/portfolio-projects/{id:guid}/media/mine", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var project = await db.PortfolioProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (project is null || !await CanManage(db, principal, project, ct)) return Results.NotFound();
            return Results.Ok(await db.PortfolioMedia.AsNoTracking().Where(x => x.ProjectId == id)
                .OrderByDescending(x => x.IsCover).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => new PortfolioMediaResponse(x.Id, x.Caption, x.IsCover)).Take(20).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapPost("/api/v1/portfolio-media/{id:guid}/cover", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var media = await db.PortfolioMedia.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (media is null) return Results.NotFound();
            var project = await db.PortfolioProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == media.ProjectId, ct);
            if (project is null || !await CanManage(db, principal, project, ct)) return Results.NotFound();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.PortfolioMedia.Where(x => x.ProjectId == media.ProjectId && x.IsCover)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.IsCover, false), ct);
            try
            {
                var changed = await db.PortfolioMedia.Where(x => x.Id == id && x.ProjectId == media.ProjectId)
                    .ExecuteUpdateAsync(x => x.SetProperty(m => m.IsCover, true), ct);
                if (changed == 0) return Results.Conflict();
                await transaction.CommitAsync(ct);
                return Results.NoContent();
            }
            catch (Npgsql.PostgresException ex) when (ex.SqlState == "23505") { return Results.Conflict(); }
        }).RequireAuthorization();

        app.MapGet("/api/v1/portfolio-media/{id:guid}/preview", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var media = await db.PortfolioMedia.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (media is null) return Results.NotFound();
            var project = await db.PortfolioProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == media.ProjectId, ct);
            if (project is null || !await CanManage(db, principal, project, ct)) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            return Results.File(await storage.GetAsync(media.StorageKey, ct), media.ContentType, enableRangeProcessing: false);
        }).RequireAuthorization();

        app.MapDelete("/api/v1/portfolio-media/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var media = await db.PortfolioMedia.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (media is null) return Results.NotFound();
            var project = await db.PortfolioProjects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == media.ProjectId, ct);
            if (project is null || !await CanManage(db, principal, project, ct)) return Results.NotFound();
            var ownerUserId = await db.ProfessionalProfiles.Where(x => x.Id == project.ProfessionalProfileId).Select(x => x.UserId).SingleOrDefaultAsync(ct);
            if (ownerUserId is not null && await db.AccountRetentionHolds.AnyAsync(x => x.UserId == ownerUserId, ct)) return Results.Conflict();
            db.ScheduleStorageDeletion(media.StorageKey, ownerUserId: ownerUserId);
            db.PortfolioMedia.Remove(media);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization().Produces(StatusCodes.Status204NoContent).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/portfolio-media/{id:guid}", async (Guid id, BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var media = await db.PortfolioMedia.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (media is null || !await IsPublic(db, media.ProjectId, ct)) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var stream = await storage.GetAsync(media.StorageKey, ct);
            return Results.File(stream, media.ContentType, enableRangeProcessing: false);
        }).AllowAnonymous();
    }

    private static Task<bool> IsPublic(BuildLinkDbContext db, Guid id, CancellationToken ct) =>
        db.PortfolioProjects.AnyAsync(x => x.Id == id && x.IsPublished && !x.IsSuppressed &&
            ((x.ProfessionalProfileId != null && db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.IsPublished && !p.IsSuppressed)) ||
             (x.CompanyId != null && db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed))), ct);

    private static Task<bool> CanManage(BuildLinkDbContext db, ClaimsPrincipal principal, PortfolioProject project, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return project.ProfessionalProfileId.HasValue
            ? db.ProfessionalProfiles.AnyAsync(x => x.Id == project.ProfessionalProfileId && x.UserId == userId, ct)
            : db.CompanyMembers.AnyAsync(x => x.CompanyId == project.CompanyId && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator"), ct);
    }
}
public sealed record PortfolioMediaResponse(Guid Id, string Caption, bool IsCover);
