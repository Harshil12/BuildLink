using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Notifications;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Companies;

public static class CompanyOwnershipEndpoints
{
    public static void MapCompanyOwnershipEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/companies/{companyId:guid}/ownership-transfer", async (Guid companyId, OwnershipTransferInput input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var actor = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (!await db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == actor && x.Role == "Owner", ct)) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(input.UserId) || input.UserId == actor ||
                !await db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == input.UserId && x.Role != "Owner", ct) ||
                await db.AccountModerations.AnyAsync(x => x.UserId == input.UserId && x.IsSuspended, ct)) return Results.BadRequest();
            var transfer = new CompanyOwnershipTransfer { Id = Guid.NewGuid(), CompanyId = companyId, FromUserId = actor,
                ToUserId = input.UserId, Status = "Pending", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
            db.CompanyOwnershipTransfers.Add(transfer);
            db.AddNotification(input.UserId, "A company owner offered to transfer ownership to you.", "/account/invitations");
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new OwnershipTransferResponse(transfer.Id, companyId, "", transfer.Version));
        }).RequireAuthorization().Produces<OwnershipTransferResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/account/ownership-transfers", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await (from transfer in db.CompanyOwnershipTransfers.AsNoTracking() join company in db.Companies.AsNoTracking() on transfer.CompanyId equals company.Id
                where transfer.ToUserId == userId && transfer.Status == "Pending" orderby transfer.CreatedAtUtc descending
                select new OwnershipTransferResponse(transfer.Id, company.Id, company.Name, transfer.Version)).Take(100).ToListAsync(ct));
        }).RequireAuthorization().Produces<List<OwnershipTransferResponse>>();

        app.MapGet("/api/v1/account/ownership-transfers/page", async (int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = from transfer in db.CompanyOwnershipTransfers.AsNoTracking() join company in db.Companies.AsNoTracking() on transfer.CompanyId equals company.Id
                        where transfer.ToUserId == userId && transfer.Status == "Pending"
                        select new { transfer.Id, CompanyId = company.Id, CompanyName = company.Name, transfer.Version, transfer.CreatedAtUtc };
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new OwnershipTransferResponse(x.Id, x.CompanyId, x.CompanyName, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<OwnershipTransferResponse>>();

        app.MapGet("/api/v1/companies/{companyId:guid}/ownership-transfer", async (Guid companyId, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId && x.Role == "Owner", ct)) return Results.NotFound();
            var transfer = await db.CompanyOwnershipTransfers.AsNoTracking().Where(x => x.CompanyId == companyId && x.Status == "Pending")
                .Select(x => new PendingOwnershipTransfer(x.Id, x.ToUserId!, x.Version)).SingleOrDefaultAsync(ct);
            return transfer is null ? Results.NoContent() : Results.Ok(transfer);
        }).RequireAuthorization().Produces<PendingOwnershipTransfer>().Produces(StatusCodes.Status204NoContent).ProducesProblem(404);

        app.MapPost("/api/v1/ownership-transfers/{id:guid}/respond", async (Guid id, OwnershipTransferDecision input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Decision is not ("Accept" or "Decline" or "Cancel")) return Results.BadRequest();
            var actor = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var transfer = await db.CompanyOwnershipTransfers.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (transfer is null || (input.Decision == "Cancel" ? transfer.FromUserId != actor : transfer.ToUserId != actor)) return Results.NotFound();
            if (transfer.Status != "Pending" || transfer.Version != input.Version) return Results.Conflict();
            if (input.Decision == "Accept")
            {
                if (await db.AccountModerations.AnyAsync(x => x.UserId == actor && x.IsSuspended, ct)) return Results.Conflict();
                var owner = await db.CompanyMembers.SingleOrDefaultAsync(x => x.CompanyId == transfer.CompanyId && x.UserId == transfer.FromUserId && x.Role == "Owner", ct);
                var recipient = await db.CompanyMembers.SingleOrDefaultAsync(x => x.CompanyId == transfer.CompanyId && x.UserId == actor && x.Role != "Owner", ct);
                if (owner is null || recipient is null) return Results.Conflict();
                owner.Role = "Administrator"; recipient.Role = "Owner";
                db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = actor, Action = "company.ownership.transferred", ResourceType = "Company",
                    ResourceId = transfer.CompanyId.ToString(), Detail = "Previous owner: " + transfer.FromUserId, CreatedAtUtc = DateTime.UtcNow });
            }
            transfer.Status = input.Decision switch { "Accept" => "Accepted", "Decline" => "Declined", _ => "Cancelled" };
            transfer.Version = Guid.NewGuid();
            var notifyUser = input.Decision == "Cancel" ? transfer.ToUserId : transfer.FromUserId;
            if (notifyUser is null) return Results.Conflict();
            db.AddNotification(notifyUser, "A company ownership transfer was " + transfer.Status.ToLowerInvariant() + ".", "/account/companies");
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (Npgsql.PostgresException ex) when (ex.SqlState == "40001") { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "40001" }) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization().Produces(StatusCodes.Status204NoContent).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);
    }
}
public sealed record OwnershipTransferInput(string UserId);
public sealed record OwnershipTransferDecision(string Decision, Guid Version);
public sealed record OwnershipTransferResponse(Guid Id, Guid CompanyId, string CompanyName, Guid Version);
public sealed record PendingOwnershipTransfer(Guid Id, string ToUserId, Guid Version);
