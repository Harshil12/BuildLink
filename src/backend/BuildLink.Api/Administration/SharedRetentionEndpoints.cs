using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Administration;

public static class SharedRetentionEndpoints
{
    public static void MapSharedRetentionEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/v1/admin/retention").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/accounts/{userId}/hold", async (string userId, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var hold = await db.AccountRetentionHolds.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
            return hold is null ? Results.NotFound() : Results.Ok(new AccountHoldResponse(hold.UserId, hold.Version, hold.CreatedAtUtc));
        }).Produces<AccountHoldResponse>();
        admin.MapPost("/accounts/{userId}/hold", async (string userId, AccountHoldInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(userId) || userId.Length > 450 || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var hold = await db.AccountRetentionHolds.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (input.Held)
            {
                if (hold is not null || input.Version is not null) return Results.Conflict();
                if (!await db.Users.AnyAsync(x => x.Id == userId, ct)) return Results.NotFound();
                hold = new AccountRetentionHold { UserId = userId, Version = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow };
                db.AccountRetentionHolds.Add(hold);
            }
            else
            {
                if (hold is null) return Results.NotFound();
                if (input.Version != hold.Version) return Results.Conflict();
                db.AccountRetentionHolds.Remove(hold);
            }
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = input.Held ? "retention.account_hold_placed" : "retention.account_hold_released", ResourceType = "Account", ResourceId = userId, Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23503" or "23505" or "40001" }) { return Results.Conflict(); }
            catch (Npgsql.PostgresException ex) when (ex.SqlState == "40001") { return Results.Conflict(); }
            return input.Held ? Results.Ok(new AccountHoldResponse(hold!.UserId, hold.Version, hold.CreatedAtUtc)) : Results.NoContent();
        });
        admin.MapGet("/settings", (IConfiguration configuration) => Results.Ok(new[] { "applications", "enquiries", "audit" }.Select(kind =>
        {
            var settings = SharedRetentionSettings.Read(configuration, kind);
            return new SharedRetentionStatus(kind, settings.Requested && settings.Days.HasValue, settings.Days);
        }).ToArray())).Produces<SharedRetentionStatus[]>();
        admin.MapGet("/{kind}/page", async (string kind, int? page, Guid? id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1; const int pageSize = 25;
            if (number is < 1 or > 10000 || kind is not ("applications" or "enquiries" or "audit")) return Results.BadRequest();
            var query = kind switch
            {
                "applications" => db.JobApplications.AsNoTracking().Where(x => id == null || x.Id == id).Select(x => new { x.Id, Label = x.Status, x.CreatedAtUtc, x.RetentionHeld, x.Version }),
                "enquiries" => db.ProjectEnquiries.AsNoTracking().Where(x => id == null || x.Id == id).Select(x => new { x.Id, Label = x.Status, x.CreatedAtUtc, x.RetentionHeld, x.Version }),
                _ => db.AuditLogs.AsNoTracking().Where(x => id == null || x.Id == id).Select(x => new { x.Id, Label = x.Action, x.CreatedAtUtc, x.RetentionHeld, x.Version })
            };
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return Results.Ok(new PagedResponse<RetentionRecord>(items.Select(x => new RetentionRecord(x.Id, x.Label, x.CreatedAtUtc, x.RetentionHeld, x.Version)).ToList(), number, pageSize, total));
        }).Produces<PagedResponse<RetentionRecord>>();

        admin.MapPost("/{kind}/{id:guid}/hold", async (string kind, Guid id, RetentionHoldInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (kind is not ("applications" or "enquiries" or "audit") || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var version = Guid.NewGuid();
            if (kind == "applications")
            {
                var item = await db.JobApplications.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null) return Results.NotFound();
                if (item.Version != input.Version || item.RetentionHeld == input.Held) return Results.Conflict();
                item.RetentionHeld = input.Held; item.Version = version;
            }
            else if (kind == "enquiries")
            {
                var item = await db.ProjectEnquiries.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null) return Results.NotFound();
                if (item.Version != input.Version || item.RetentionHeld == input.Held) return Results.Conflict();
                item.RetentionHeld = input.Held; item.Version = version;
            }
            else
            {
                var item = await db.AuditLogs.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null) return Results.NotFound();
                if (item.Version != input.Version || item.RetentionHeld == input.Held) return Results.Conflict();
                item.RetentionHeld = input.Held; item.Version = version;
            }
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = input.Held ? "retention.hold_placed" : "retention.hold_released", ResourceType = kind, ResourceId = id.ToString(), Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new { version, retentionHeld = input.Held });
        });
    }
}

public sealed record RetentionRecord(Guid Id, string Label, DateTime CreatedAtUtc, bool RetentionHeld, Guid Version);
public sealed record RetentionHoldInput(Guid Version, bool Held, string Reason);
public sealed record SharedRetentionStatus(string Kind, bool Enabled, int? Days);
public sealed record AccountHoldInput(bool Held, Guid? Version, string Reason);
public sealed record AccountHoldResponse(string UserId, Guid Version, DateTime CreatedAtUtc);
