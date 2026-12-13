using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using BuildLink.Api.Administration;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace BuildLink.Api.Verification;

public static class VerificationDocumentEndpoints
{
    public static void MapVerificationDocumentEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/verification-requests/{id:guid}/documents", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, IObjectStorage storage, IFileScanner scanner, IWebHostEnvironment environment, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var request = await VerificationAccess.ForUser(db, userId).SingleOrDefaultAsync(x => x.Id == id, ct);
            if (request is null) return Results.NotFound();
            if (request.Status != "Pending" || request.RetentionHeld) return Results.Conflict();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (!context.Request.HasFormContentType) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length is <= 0 or > 5_000_000) return Results.BadRequest();
            var scan = await ImageUploadScanner.ScanAsync(file, scanner, environment, ct);
            if (scan == ScanResult.Infected) return Results.BadRequest();
            if (scan != ScanResult.Clean) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (await db.VerificationDocuments.CountAsync(x => x.VerificationRequestId == id, ct) >= 5) return Results.Conflict();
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
            using var encoded = image.Encode(format, 90);
            if (encoded is null || encoded.Size > 10_000_000) return Results.BadRequest();
            var documentId = Guid.NewGuid();
            var key = "verification/" + id.ToString("N") + "/" + documentId.ToString("N");
            var contentType = format == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg";
            await using var encodedStream = encoded.AsStream();
            await using var upload = await DurableUpload.BeginAsync(db, key, userId!, ct);
            await storage.PutAsync(key, encodedStream, contentType, ct);
            db.VerificationDocuments.Add(new VerificationDocument { Id = documentId, VerificationRequestId = id,
                StorageKey = key, ContentType = contentType, CreatedAtUtc = DateTime.UtcNow });
            request.Version = Guid.NewGuid();
            upload.Complete();
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict();
            }
            return Results.Ok(new VerificationDocumentResponse(documentId));
        }).RequireAuthorization().Produces<VerificationDocumentResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503).RequireRateLimiting("uploads").WithMetadata(new RequestSizeLimitAttribute(6_000_000),
            new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 6_000_000 });

        app.MapGet("/api/v1/verification-requests/{id:guid}/documents", async (Guid id, ClaimsPrincipal principal,
            BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await VerificationAccess.ForUser(db, userId).AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
            return Results.Ok(await db.VerificationDocuments.AsNoTracking().Where(x => x.VerificationRequestId == id)
                .OrderBy(x => x.CreatedAtUtc).Select(x => new VerificationDocumentResponse(x.Id)).Take(5).ToListAsync(ct));
        }).RequireAuthorization().Produces<List<VerificationDocumentResponse>>().ProducesProblem(404);

        app.MapGet("/api/v1/verification-documents/{id:guid}/mine", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var document = await (from item in db.VerificationDocuments.AsNoTracking() join request in VerificationAccess.ForUser(db, userId).AsNoTracking() on item.VerificationRequestId equals request.Id
                where item.Id == id select item).SingleOrDefaultAsync(ct);
            if (document is null) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            context.Response.Headers.CacheControl = "no-store"; context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(await storage.GetAsync(document.StorageKey, ct), "application/octet-stream", document.ContentType == "image/png" ? "verification-document.png" : "verification-document.jpg");
        }).RequireAuthorization().Produces(StatusCodes.Status200OK, contentType: "application/octet-stream").ProducesProblem(404).ProducesProblem(503);

        app.MapDelete("/api/v1/verification-documents/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var document = await db.VerificationDocuments.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (document is null) return Results.NotFound();
            var request = await VerificationAccess.ForUser(db, userId).SingleOrDefaultAsync(x => x.Id == document.VerificationRequestId, ct);
            if (request is null) return Results.NotFound();
            if (request.Status != "Pending" || request.RetentionHeld || await db.AccountRetentionHolds.AnyAsync(x => x.UserId == request.UserId, ct)) return Results.Conflict();
            request.Version = Guid.NewGuid();
            db.ScheduleStorageDeletion(document.StorageKey, verificationRequestId: request.Id); db.VerificationDocuments.Remove(document);
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization().Produces(StatusCodes.Status204NoContent).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/verification-requests/{id:guid}/documents", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.VerificationDocuments.AsNoTracking().Where(x => x.VerificationRequestId == id)
                .OrderBy(x => x.CreatedAtUtc).Select(x => new VerificationDocumentResponse(x.Id)).Take(5).ToListAsync(ct)));
        admin.MapGet("/verification-documents/{id:guid}", async (Guid id, ClaimsPrincipal principal, HttpContext context,
            BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            var document = await db.VerificationDocuments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            if (document is null) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "verification.document_accessed", ResourceType = "VerificationDocument", ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync(ct);
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            var extension = document.ContentType == "image/png" ? ".png" : ".jpg";
            return Results.File(await storage.GetAsync(document.StorageKey, ct), "application/octet-stream", "verification-document" + extension);
        });
        admin.MapPost("/verification-documents/{id:guid}/remove", async (Guid id, AdminDocumentRemoval input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var document = await db.VerificationDocuments.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (document is null) return Results.NotFound();
            var request = await db.VerificationRequests.SingleOrDefaultAsync(x => x.Id == document.VerificationRequestId, ct);
            if (request is null) return Results.NotFound();
            if (request.Version != input.Version || request.RetentionHeld || await db.AccountRetentionHolds.AnyAsync(x => x.UserId == request.UserId, ct) || request.Status is not ("Rejected" or "Revoked")) return Results.Conflict();
            request.Version = Guid.NewGuid();
            db.ScheduleStorageDeletion(document.StorageKey, verificationRequestId: request.Id); db.VerificationDocuments.Remove(document);
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Action = "verification.document_removed",
                ResourceType = "VerificationRequest", ResourceId = request.Id.ToString(), Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new { version = request.Version });
        });
    }
}
public sealed record VerificationDocumentResponse(Guid Id);
public sealed record AdminDocumentRemoval(Guid Version, string Reason);
