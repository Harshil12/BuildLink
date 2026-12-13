using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
namespace BuildLink.Api.Notifications;
public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/notifications", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await db.Notifications.AsNoTracking().Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(100)
                .Select(x => new NotificationResponse(x.Id, x.Message, x.Path, x.CreatedAtUtc, x.IsRead)).ToListAsync(ct));
        }).RequireAuthorization();
        app.MapPost("/api/v1/notifications/{id:guid}/read", async (Guid id, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var notification = await db.Notifications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (notification is null) return Results.NotFound();
            notification.IsRead = true;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();
        app.MapGet("/api/v1/notifications/page", async (int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = db.Notifications.AsNoTracking().Where(x => x.UserId == userId);
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new NotificationResponse(x.Id, x.Message, x.Path, x.CreatedAtUtc, x.IsRead)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<NotificationResponse>>();
        app.MapPost("/api/v1/notifications/read-all", async (ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            await db.Notifications.Where(x => x.UserId == userId && !x.IsRead).ExecuteUpdateAsync(x => x.SetProperty(n => n.IsRead, true), ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }
    public static void AddNotification(this BuildLinkDbContext db, string userId, string message, string path) =>
        db.Notifications.Add(new Notification { Id = Guid.NewGuid(), UserId = userId, Message = message,
            Path = path, CreatedAtUtc = DateTime.UtcNow });
}
public sealed record NotificationResponse(Guid Id, string Message, string Path, DateTime CreatedAtUtc, bool IsRead);
