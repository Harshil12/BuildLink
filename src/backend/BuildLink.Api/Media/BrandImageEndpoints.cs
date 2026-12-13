using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
namespace BuildLink.Api.Media;
public static class BrandImageEndpoints
{
    public static void MapBrandImageEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/brand-images/{ownerType}/{ownerId:guid}/metadata", async (string ownerType, Guid ownerId,
            ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (ownerType is not ("professionals" or "companies")) return Results.NotFound();
            var visible = ownerType == "professionals"
                ? await db.ProfessionalProfiles.AnyAsync(x => x.Id == ownerId && x.IsPublished && !x.IsSuppressed, ct)
                : await db.Companies.AnyAsync(x => x.Id == ownerId && x.IsPublished && !x.IsSuppressed, ct);
            if (!visible && (!principal.Identity?.IsAuthenticated ?? true || !await CanManage(db, principal, ownerType, ownerId, ct))) return Results.NotFound();
            return Results.Ok(await db.BrandImages.AsNoTracking().Where(x => ownerType == "professionals" ? x.ProfessionalProfileId == ownerId : x.CompanyId == ownerId)
                .Select(x => x.Kind).ToListAsync(ct));
        }).AllowAnonymous();
        app.MapPost("/api/v1/brand-images/{ownerType}/{ownerId:guid}/{kind}", async (string ownerType, Guid ownerId, string kind,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, IObjectStorage storage, IFileScanner scanner, IWebHostEnvironment environment, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(ownerType, kind) || !await CanManage(db, principal, ownerType, ownerId, ct)) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (!context.Request.HasFormContentType) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length is <= 0 or > 5_000_000) return Results.BadRequest();
            var scan = await ImageUploadScanner.ScanAsync(file, scanner, environment, ct);
            if (scan == ScanResult.Infected) return Results.BadRequest();
            if (scan != ScanResult.Clean) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            await using var input = file.OpenReadStream();
            using var codec = SKCodec.Create(input);
            if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png) || codec.FrameCount != 1 ||
                codec.Info.Width <= 0 || codec.Info.Height <= 0 || codec.Info.Width > 4000 || codec.Info.Height > 4000 ||
                (long)codec.Info.Width * codec.Info.Height > 16_000_000) return Results.BadRequest();
            using var bitmap = SKBitmap.Decode(codec);
            if (bitmap is null) return Results.BadRequest();
            using var image = SKImage.FromBitmap(bitmap);
            var format = codec.EncodedFormat == SKEncodedImageFormat.Png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg;
            using var encoded = image.Encode(format, 85);
            if (encoded is null || encoded.Size > 10_000_000) return Results.BadRequest();
            var key = "brand/" + ownerId.ToString("N") + "/" + Guid.NewGuid().ToString("N");
            var contentType = format == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg";
            await using var encodedStream = encoded.AsStream();
            await using var upload = await DurableUpload.BeginAsync(db, key, principal.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);
            await storage.PutAsync(key, encodedStream, contentType, ct);
            var existing = await Find(db, ownerType, ownerId, kind).SingleOrDefaultAsync(ct);
            if (existing is null)
            {
                existing = new BrandImage { Id = Guid.NewGuid(), ProfessionalProfileId = ownerType == "professionals" ? ownerId : null,
                    CompanyId = ownerType == "companies" ? ownerId : null, Kind = kind, StorageKey = key, ContentType = contentType, Version = Guid.NewGuid() };
                db.BrandImages.Add(existing);
            }
            else
            {
                db.ScheduleStorageDeletion(existing.StorageKey);
                existing.StorageKey = key; existing.ContentType = contentType; existing.Version = Guid.NewGuid();
            }
            upload.Complete();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("uploads").WithMetadata(new RequestSizeLimitAttribute(6_000_000),
            new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 6_000_000 });

        app.MapGet("/api/v1/brand-images/{ownerType}/{ownerId:guid}/{kind}", async (string ownerType, Guid ownerId, string kind,
            ClaimsPrincipal principal, HttpContext context, BuildLinkDbContext db, IObjectStorage storage, CancellationToken ct) =>
        {
            if (!Valid(ownerType, kind)) return Results.NotFound();
            var visible = ownerType == "professionals"
                ? await db.ProfessionalProfiles.AnyAsync(x => x.Id == ownerId && x.IsPublished && !x.IsSuppressed, ct)
                : await db.Companies.AnyAsync(x => x.Id == ownerId && x.IsPublished && !x.IsSuppressed, ct);
            if (!visible && (!principal.Identity?.IsAuthenticated ?? true || !await CanManage(db, principal, ownerType, ownerId, ct))) return Results.NotFound();
            var image = await Find(db, ownerType, ownerId, kind).AsNoTracking().SingleOrDefaultAsync(ct);
            if (image is null) return Results.NotFound();
            if (!storage.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(await storage.GetAsync(image.StorageKey, ct), image.ContentType);
        }).AllowAnonymous();

        app.MapDelete("/api/v1/brand-images/{ownerType}/{ownerId:guid}/{kind}", async (string ownerType, Guid ownerId, string kind,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!Valid(ownerType, kind) || !await CanManage(db, principal, ownerType, ownerId, ct)) return Results.NotFound();
            var image = await Find(db, ownerType, ownerId, kind).SingleOrDefaultAsync(ct);
            if (image is null) return Results.NotFound();
            db.ScheduleStorageDeletion(image.StorageKey); db.BrandImages.Remove(image);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization();
    }
    private static bool Valid(string type, string kind) =>
        (type == "professionals" && kind is "photo" or "cover") || (type == "companies" && kind is "logo" or "cover");
    private static IQueryable<BrandImage> Find(BuildLinkDbContext db, string type, Guid id, string kind) =>
        db.BrandImages.Where(x => x.Kind == kind && (type == "professionals" ? x.ProfessionalProfileId == id : x.CompanyId == id));
    private static Task<bool> CanManage(BuildLinkDbContext db, ClaimsPrincipal principal, string type, Guid id, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return type == "professionals" ? db.ProfessionalProfiles.AnyAsync(x => x.Id == id && x.UserId == userId, ct) :
            db.CompanyMembers.AnyAsync(x => x.CompanyId == id && x.UserId == userId && (x.Role == "Owner" || x.Role == "Administrator"), ct);
    }
}
