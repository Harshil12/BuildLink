using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using BuildLink.Api.Notifications;
using BuildLink.Api.Administration;

namespace BuildLink.Api.Verification;

public static class VerificationEndpoints
{
    public static void MapVerificationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/verification-requests", async (VerificationInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Type is not ("Identity" or "Professional" or "Company") ||
                (input.Type == "Company") != input.CompanyId.HasValue ||
                input.RegistrationNumber is null || input.RegistrationNumber.Length > 100) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (input.CompanyId.HasValue &&
                !await db.CompanyMembers.AnyAsync(x => x.CompanyId == input.CompanyId && x.UserId == userId && x.Role == "Owner", ct))
                return Results.NotFound();
            if (await db.VerificationRequests.AnyAsync(x => x.Type == input.Type && (x.Status == "Pending" || x.Status == "Approved") &&
                (input.CompanyId.HasValue ? x.CompanyId == input.CompanyId : x.CompanyId == null && x.UserId == userId), ct))
                return Results.Conflict();
            var item = new VerificationRequest { Id = Guid.NewGuid(), UserId = userId, CompanyId = input.CompanyId,
                Type = input.Type, Status = "Pending", RegistrationNumber = input.RegistrationNumber.Trim(),
                DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
            db.VerificationRequests.Add(item);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(ToResponse(item));
        }).RequireAuthorization().Produces<VerificationResponse>().ProducesProblem(400).ProducesProblem(409);

        app.MapGet("/api/v1/verification-requests/mine", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await VerificationAccess.ForUser(db, userId).AsNoTracking()
                .OrderByDescending(x => x.CreatedAtUtc).Take(100)
                .Select(x => new VerificationResponse(x.Id, x.CompanyId, x.Type, x.Status, x.RegistrationNumber,
                    x.DecisionNote, x.CreatedAtUtc, x.DecidedAtUtc, x.Version)).ToListAsync(ct));
        }).RequireAuthorization().Produces<List<VerificationResponse>>();

        app.MapGet("/api/v1/verification-requests/mine/page", async (int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            const int pageSize = 25;
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = VerificationAccess.ForUser(db, userId).AsNoTracking();
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new VerificationResponse(x.Id, x.CompanyId, x.Type, x.Status, x.RegistrationNumber,
                    x.DecisionNote, x.CreatedAtUtc, x.DecidedAtUtc, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<VerificationResponse>>();

        app.MapGet("/api/v1/verification-requests/{id:guid}/history", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await VerificationAccess.ForUser(db, userId).AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
            return Results.Ok(await db.VerificationDecisionHistory.AsNoTracking().Where(x => x.VerificationRequestId == id)
                .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => new VerificationHistoryResponse(x.Status, x.Note, x.CreatedAtUtc)).ToListAsync(ct));
        }).RequireAuthorization().Produces<List<VerificationHistoryResponse>>().ProducesProblem(404);

        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/verification-retention", async (IConfiguration configuration, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var settings = VerificationRetentionSettings.Read(configuration);
            var validDays = settings.Days;
            var enabled = settings.Requested && validDays.HasValue;
            var held = await db.VerificationRequests.AsNoTracking().CountAsync(x => x.RetentionHeld, ct);
            var eligible = 0;
            if (validDays.HasValue)
            {
                var cutoff = DateTime.UtcNow.AddDays(-validDays.Value);
                eligible = await db.VerificationRequests.AsNoTracking().CountAsync(x => !x.RetentionHeld && (x.Status == "Rejected" || x.Status == "Revoked") &&
                    x.DecidedAtUtc != null && x.DecidedAtUtc <= cutoff && db.VerificationDocuments.Any(document => document.VerificationRequestId == x.Id), ct);
            }
            return Results.Ok(new VerificationRetentionStatus(enabled, validDays, held, eligible));
        }).Produces<VerificationRetentionStatus>();
        admin.MapPost("/verification-requests/{id:guid}/retention-hold", async (Guid id, VerificationRetentionHold input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var request = await db.VerificationRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (request is null) return Results.NotFound();
            if (request.Version != input.Version || request.RetentionHeld == input.Held) return Results.Conflict();
            request.RetentionHeld = input.Held; request.Version = Guid.NewGuid();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = input.Held ? "verification.hold_placed" : "verification.hold_released", ResourceType = "VerificationRequest",
                ResourceId = id.ToString(), Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new VerificationHoldResponse(request.Version, request.RetentionHeld));
        }).Produces<VerificationHoldResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);
        admin.MapPost("/verification-requests/{id:guid}/registration-redaction", async (Guid id, VerificationRegistrationRedaction input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Confirmation != "REDACT" || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var item = await db.VerificationRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item is null) return Results.NotFound();
            if (item.Version != input.Version || item.Status is not ("Rejected" or "Revoked") || item.RetentionHeld ||
                string.IsNullOrEmpty(item.RegistrationNumber) || await db.AccountRetentionHolds.AnyAsync(x => x.UserId == item.UserId, ct)) return Results.Conflict();
            item.RegistrationNumber = ""; item.Version = Guid.NewGuid();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "verification.registration_redacted", ResourceType = "VerificationRequest", ResourceId = id.ToString(),
                Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new VerificationRedactionResponse(item.Version));
        }).Produces<VerificationRedactionResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);
        admin.MapGet("/verification-requests/{id:guid}/history", async (Guid id, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await db.VerificationRequests.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
            return Results.Ok(await db.VerificationDecisionHistory.AsNoTracking().Where(x => x.VerificationRequestId == id)
                .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => new AdminVerificationHistoryResponse(x.Status, x.Note, x.CreatedAtUtc, x.ActorUserId)).ToListAsync(ct));
        }).Produces<List<AdminVerificationHistoryResponse>>().ProducesProblem(404);
        admin.MapGet("/verification-requests", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.VerificationRequests.AsNoTracking().Where(x => x.Status == "Pending")
                .OrderBy(x => x.CreatedAtUtc).Take(100)
                .Select(x => new AdminVerificationResponse(x.Id, x.UserId, x.CompanyId, x.Type, x.Status, x.RegistrationNumber, x.CreatedAtUtc, x.Version, x.RetentionHeld)).ToListAsync(ct)));
        admin.MapGet("/verification-requests/reviewed", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.VerificationRequests.AsNoTracking().Where(x => x.Status == "Approved")
                .OrderByDescending(x => x.DecidedAtUtc).Take(100)
                .Select(x => new AdminVerificationResponse(x.Id, x.UserId, x.CompanyId, x.Type, x.Status, x.RegistrationNumber, x.CreatedAtUtc, x.Version, x.RetentionHeld)).ToListAsync(ct)));
        admin.MapGet("/verification-requests/queue/page", async (int? page, string? status, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000 || status is not ("Pending" or "Approved")) return Results.BadRequest();
            const int pageSize = 25;
            var query = db.VerificationRequests.AsNoTracking().Where(x => x.Status == status);
            var total = await query.CountAsync(ct);
            var ordered = status == "Pending" ? query.OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
                : query.OrderByDescending(x => x.DecidedAtUtc).ThenBy(x => x.Id);
            var items = await ordered.Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new AdminVerificationResponse(x.Id, x.UserId, x.CompanyId, x.Type, x.Status, x.RegistrationNumber, x.CreatedAtUtc, x.Version, x.RetentionHeld)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).Produces<PagedResponse<AdminVerificationResponse>>();
        admin.MapGet("/verification-requests/history/page", async (int? page, string? status, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000 || status is not (null or "Approved" or "Rejected" or "Revoked")) return Results.BadRequest();
            var query = db.VerificationRequests.AsNoTracking().Where(x => x.Status != "Pending");
            if (status is not null) query = query.Where(x => x.Status == status);
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.DecidedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new AdminVerificationResponse(x.Id, x.UserId, x.CompanyId, x.Type, x.Status, x.RegistrationNumber, x.CreatedAtUtc, x.Version, x.RetentionHeld)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).Produces<PagedResponse<AdminVerificationResponse>>();
        admin.MapPost("/verification-requests/{id:guid}/decision", async (Guid id, VerificationDecision input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Status is not ("Approved" or "Rejected") || string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > 1000)
                return Results.BadRequest();
            var item = await db.VerificationRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item is null) return Results.NotFound();
            if (item.Status != "Pending" || item.Version != input.Version) return Results.Conflict();
            if (input.Status == "Approved" && (!input.EvidenceReviewed ||
                !await db.VerificationDocuments.AnyAsync(x => x.VerificationRequestId == id, ct))) return Results.BadRequest();
            item.Status = input.Status; item.DecisionNote = input.Note.Trim(); item.DecidedAtUtc = DateTime.UtcNow; item.Version = Guid.NewGuid();
            db.VerificationDecisionHistory.Add(new VerificationDecisionHistory { Id = Guid.NewGuid(), VerificationRequestId = id,
                ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Status = item.Status, Note = item.DecisionNote, CreatedAtUtc = item.DecidedAtUtc.Value });
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "verification." + input.Status.ToLowerInvariant(), ResourceType = "VerificationRequest",
                ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            if (item.UserId is not null && item.UserId != principal.FindFirstValue(ClaimTypes.NameIdentifier))
                db.AddNotification(item.UserId, "Your verification request was reviewed.", "/account/verification");
            else if (item.UserId is null && item.CompanyId.HasValue)
            {
                var owners = await db.CompanyMembers.Where(x => x.CompanyId == item.CompanyId && x.Role == "Owner").Select(x => x.UserId).ToListAsync(ct);
                foreach (var owner in owners.Where(x => x != principal.FindFirstValue(ClaimTypes.NameIdentifier))) db.AddNotification(owner, "Your company's verification request was reviewed.", "/account/verification");
            }
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(item));
        });
        admin.MapPost("/verification-requests/{id:guid}/revoke", async (Guid id, VerificationRevocation input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > 1000) return Results.BadRequest();
            var item = await db.VerificationRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item is null) return Results.NotFound();
            if (item.Status != "Approved" || item.Version != input.Version) return Results.Conflict();
            item.Status = "Revoked"; item.DecisionNote = input.Note.Trim(); item.DecidedAtUtc = DateTime.UtcNow; item.Version = Guid.NewGuid();
            db.VerificationDecisionHistory.Add(new VerificationDecisionHistory { Id = Guid.NewGuid(), VerificationRequestId = id,
                ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Status = item.Status, Note = item.DecisionNote, CreatedAtUtc = item.DecidedAtUtc.Value });
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "verification.revoked", ResourceType = "VerificationRequest", ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            if (item.UserId is not null && item.UserId != principal.FindFirstValue(ClaimTypes.NameIdentifier))
                db.AddNotification(item.UserId, "Your verification status changed.", "/account/verification");
            else if (item.UserId is null && item.CompanyId.HasValue)
            {
                var owners = await db.CompanyMembers.Where(x => x.CompanyId == item.CompanyId && x.Role == "Owner").Select(x => x.UserId).ToListAsync(ct);
                foreach (var owner in owners.Where(x => x != principal.FindFirstValue(ClaimTypes.NameIdentifier))) db.AddNotification(owner, "Your company's verification status changed.", "/account/verification");
            }
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        });
    }
    private static VerificationResponse ToResponse(VerificationRequest x) =>
        new(x.Id, x.CompanyId, x.Type, x.Status, x.RegistrationNumber, x.DecisionNote, x.CreatedAtUtc, x.DecidedAtUtc, x.Version);
}

public sealed record VerificationInput(string Type, Guid? CompanyId, string RegistrationNumber);
public sealed record VerificationDecision(string Status, string Note, Guid Version, bool EvidenceReviewed);
public sealed record VerificationRevocation(string Note, Guid Version);
public sealed record VerificationResponse(Guid Id, Guid? CompanyId, string Type, string Status, string RegistrationNumber, string DecisionNote, DateTime CreatedAtUtc, DateTime? DecidedAtUtc, Guid Version);
public sealed record AdminVerificationResponse(Guid Id, string? UserId, Guid? CompanyId, string Type, string Status, string RegistrationNumber, DateTime CreatedAtUtc, Guid Version, bool RetentionHeld);
public sealed record VerificationRetentionHold(Guid Version, bool Held, string Reason);
public sealed record VerificationRegistrationRedaction(Guid Version, string Confirmation, string Reason);
public sealed record VerificationHoldResponse(Guid Version, bool RetentionHeld);
public sealed record VerificationRedactionResponse(Guid Version);
public sealed record VerificationRetentionStatus(bool Enabled, int? Days, int Held, int Eligible);
public sealed record VerificationHistoryResponse(string Status, string Note, DateTime CreatedAtUtc);
public sealed record AdminVerificationHistoryResponse(string Status, string Note, DateTime CreatedAtUtc, string ActorUserId);
