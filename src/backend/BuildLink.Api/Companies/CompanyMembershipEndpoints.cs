using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Notifications;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace BuildLink.Api.Companies;
public static class CompanyMembershipEndpoints
{
    public static void MapCompanyMembershipEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/companies/{companyId:guid}/invitations", async (Guid companyId, CompanyInviteInput input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, UserManager<IdentityUser> users,
            BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var actor = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await IsOwner(db, companyId, actor, ct)) return Results.NotFound();
            if (input.Role is not ("Administrator" or "Recruiter") || string.IsNullOrWhiteSpace(input.Email) ||
                input.Email.Length > 256 || !System.Net.Mail.MailAddress.TryCreate(input.Email.Trim(), out var address) ||
                address.Address != input.Email.Trim()) return Results.BadRequest();
            var target = await users.FindByEmailAsync(input.Email.Trim());
            if (target is null || !target.EmailConfirmed || await db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == target.Id, ct))
                return Results.Accepted();
            if (await db.CompanyInvitations.AnyAsync(x => x.CompanyId == companyId && x.UserId == target.Id && x.Status == "Pending", ct))
                return Results.Accepted();
            var invitation = new CompanyInvitation { Id = Guid.NewGuid(), CompanyId = companyId, UserId = target.Id,
                Role = input.Role, Status = "Pending", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
            db.CompanyInvitations.Add(invitation);
            db.AddNotification(target.Id, "You received a company membership invitation.", "/account/invitations");
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { }
            return Results.Accepted();
        }).RequireAuthorization().RequireRateLimiting("enquiries");

        app.MapGet("/api/v1/companies/{companyId:guid}/members", async (Guid companyId, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await IsOwner(db, companyId, principal.FindFirstValue(ClaimTypes.NameIdentifier), ct)) return Results.NotFound();
            var members = await (from member in db.CompanyMembers.AsNoTracking()
                                 join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                                 where member.CompanyId == companyId orderby user.Email
                                 select new CompanyMemberResponse(user.Id, user.Email!, member.Role)).Take(200).ToListAsync(ct);
            return Results.Ok(members);
        }).RequireAuthorization();

        app.MapGet("/api/v1/companies/{companyId:guid}/members/page", async (Guid companyId, int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await IsOwner(db, companyId, principal.FindFirstValue(ClaimTypes.NameIdentifier), ct)) return Results.NotFound();
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var query = from member in db.CompanyMembers.AsNoTracking() join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                        where member.CompanyId == companyId select new { UserId = user.Id, user.Email, member.Role };
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Email).ThenBy(x => x.UserId).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new CompanyMemberResponse(x.UserId, x.Email!, x.Role)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<CompanyMemberResponse>>();

        app.MapGet("/api/v1/companies/{companyId:guid}/invitations", async (Guid companyId, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await IsOwner(db, companyId, principal.FindFirstValue(ClaimTypes.NameIdentifier), ct)) return Results.NotFound();
            return Results.Ok(await (from invite in db.CompanyInvitations.AsNoTracking()
                                     join user in db.Users.AsNoTracking() on invite.UserId equals user.Id
                                     where invite.CompanyId == companyId && invite.Status == "Pending"
                                     orderby invite.CreatedAtUtc descending
                                     select new PendingCompanyInvitation(invite.Id, user.Email!, invite.Role, invite.Version)).Take(100).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapGet("/api/v1/companies/{companyId:guid}/invitations/page", async (Guid companyId, int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await IsOwner(db, companyId, principal.FindFirstValue(ClaimTypes.NameIdentifier), ct)) return Results.NotFound();
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var query = from invite in db.CompanyInvitations.AsNoTracking() join user in db.Users.AsNoTracking() on invite.UserId equals user.Id
                        where invite.CompanyId == companyId && invite.Status == "Pending"
                        select new { invite.Id, user.Email, invite.Role, invite.Version, invite.CreatedAtUtc };
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new PendingCompanyInvitation(x.Id, x.Email!, x.Role, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<PendingCompanyInvitation>>();

        app.MapPost("/api/v1/companies/{companyId:guid}/invitations/{id:guid}/revoke", async (Guid companyId, Guid id,
            InvitationVersion input, ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await IsOwner(db, companyId, principal.FindFirstValue(ClaimTypes.NameIdentifier), ct)) return Results.NotFound();
            var invite = await db.CompanyInvitations.SingleOrDefaultAsync(x => x.Id == id && x.CompanyId == companyId, ct);
            if (invite is null) return Results.NotFound();
            if (invite.Status != "Pending" || invite.Version != input.Version) return Results.Conflict();
            invite.Status = "Revoked"; invite.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapDelete("/api/v1/companies/{companyId:guid}/members/{userId}", async (Guid companyId, string userId, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await IsOwner(db, companyId, principal.FindFirstValue(ClaimTypes.NameIdentifier), ct)) return Results.NotFound();
            var member = await db.CompanyMembers.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.UserId == userId, ct);
            if (member is null || member.Role == "Owner") return Results.NotFound();
            db.CompanyMembers.Remove(member);
            db.AddNotification(userId, "Your company membership was removed.", "/account/companies");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapPut("/api/v1/companies/{companyId:guid}/members/{userId}/role", async (Guid companyId, string userId, CompanyRoleChange input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var actor = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await IsOwner(db, companyId, actor, ct)) return Results.NotFound();
            if (input.Role is not ("Administrator" or "Recruiter") || input.CurrentRole is not ("Administrator" or "Recruiter")) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var changed = await db.CompanyMembers.Where(x => x.CompanyId == companyId && x.UserId == userId && x.Role == input.CurrentRole)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.Role, input.Role), ct);
            if (changed == 0) return Results.Conflict();
            if (input.Role != input.CurrentRole)
            {
                db.AddNotification(userId, "Your company role changed.", "/account/companies");
                db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = actor!, Action = "company.member.role_changed", ResourceType = "Company",
                    ResourceId = companyId.ToString(), Detail = "Member " + userId + ": " + input.CurrentRole + " to " + input.Role, CreatedAtUtc = DateTime.UtcNow });
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization();

        app.MapGet("/api/v1/account/invitations", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await (from invite in db.CompanyInvitations.AsNoTracking()
                                     join company in db.Companies.AsNoTracking() on invite.CompanyId equals company.Id
                                     where invite.UserId == userId && invite.Status == "Pending"
                                     orderby invite.CreatedAtUtc descending
                                     select new CompanyInvitationResponse(invite.Id, company.Name, invite.Role, invite.Version)).Take(100).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapGet("/api/v1/account/invitations/page", async (int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = from invite in db.CompanyInvitations.AsNoTracking() join company in db.Companies.AsNoTracking() on invite.CompanyId equals company.Id
                        where invite.UserId == userId && invite.Status == "Pending"
                        select new { invite.Id, CompanyName = company.Name, invite.Role, invite.Version, invite.CreatedAtUtc };
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new CompanyInvitationResponse(x.Id, x.CompanyName, x.Role, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<CompanyInvitationResponse>>();

        app.MapPost("/api/v1/account/invitations/{id:guid}/respond", async (Guid id, InvitationDecision input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.Decision is not ("Accept" or "Decline")) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var invitation = await db.CompanyInvitations.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (invitation is null) return Results.NotFound();
            if (invitation.Status != "Pending" || invitation.Version != input.Version) return Results.Conflict();
            invitation.Status = input.Decision == "Accept" ? "Accepted" : "Declined";
            invitation.Version = Guid.NewGuid();
            if (input.Decision == "Accept")
                db.CompanyMembers.Add(new CompanyMember { CompanyId = invitation.CompanyId, UserId = userId, Role = invitation.Role });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.NoContent();
        }).RequireAuthorization();
    }
    private static Task<bool> IsOwner(BuildLinkDbContext db, Guid companyId, string? userId, CancellationToken ct) =>
        db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId && x.Role == "Owner", ct);
}
public sealed record CompanyInviteInput(string Email, string Role);
public sealed record CompanyRoleChange(string CurrentRole, string Role);
public sealed record CompanyMemberResponse(string UserId, string Email, string Role);
public sealed record CompanyInvitationResponse(Guid Id, string CompanyName, string Role, Guid Version);
public sealed record InvitationDecision(string Decision, Guid Version);
public sealed record InvitationVersion(Guid Version);
public sealed record PendingCompanyInvitation(Guid Id, string Email, string Role, Guid Version);
