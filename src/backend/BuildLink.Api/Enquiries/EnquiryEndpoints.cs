using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using BuildLink.Api.Notifications;

namespace BuildLink.Api.Enquiries;

public static class EnquiryEndpoints
{
    private static readonly Dictionary<string, string[]> Transitions = new()
    {
        ["Submitted"] = ["Viewed", "Responded", "Declined"],
        ["Viewed"] = ["Responded", "Declined"],
        ["Responded"] = ["Accepted", "Declined", "Closed"],
        ["Accepted"] = ["Closed"],
        ["Declined"] = ["Closed"]
    };

    public static void MapEnquiryEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/enquiries", async (EnquiryInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.ProfessionalProfileId.HasValue == input.CompanyId.HasValue ||
                string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 160 ||
                string.IsNullOrWhiteSpace(input.Description) || input.Description.Length > 5000 ||
                string.IsNullOrWhiteSpace(input.Location) || input.Location.Length > 160 ||
                string.IsNullOrWhiteSpace(input.ContactEmail) || input.ContactEmail.Length > 256 ||
                string.IsNullOrWhiteSpace(input.ProjectType) || input.ProjectType.Length > 100 ||
                input.BudgetRange is null || input.BudgetRange.Length > 100 ||
                input.Timeline is null || input.Timeline.Length > 100 ||
                input.PreferredContactMethod is not (null or "Email" or "Phone") ||
                (input.ContactPhone?.Length ?? 0) > 30 ||
                (input.PreferredContactMethod == "Phone" && (string.IsNullOrWhiteSpace(input.ContactPhone) ||
                    input.ContactPhone.Count(char.IsDigit) < 7 || input.ContactPhone.Any(c => !char.IsAsciiDigit(c) && c is not ('+' or '-' or ' ' or '(' or ')')))) ||
                !System.Net.Mail.MailAddress.TryCreate(input.ContactEmail.Trim(), out var address) ||
                address.Address != input.ContactEmail.Trim()) return Results.BadRequest();
            var recipientExists = input.ProfessionalProfileId.HasValue
                ? await db.ProfessionalProfiles.AnyAsync(x => x.Id == input.ProfessionalProfileId && x.IsPublished && !x.IsSuppressed && x.AcceptsEnquiries, ct)
                : await db.Companies.AnyAsync(x => x.Id == input.CompanyId && x.IsPublished && !x.IsSuppressed && x.AcceptsEnquiries, ct);
            if (!recipientExists) return Results.NotFound();
            var sender = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var now = DateTime.UtcNow;
            var enquiry = new ProjectEnquiry { Id = Guid.NewGuid(), SenderUserId = sender,
                ProfessionalProfileId = input.ProfessionalProfileId, CompanyId = input.CompanyId,
                Title = input.Title.Trim(), Description = input.Description.Trim(), Location = input.Location.Trim(), ContactEmail = input.ContactEmail.Trim(),
                PreferredContactMethod = input.PreferredContactMethod ?? "Email", ContactPhone = input.PreferredContactMethod == "Phone" ? input.ContactPhone!.Trim() : null,
                ProjectType = input.ProjectType.Trim(), BudgetRange = input.BudgetRange.Trim(), Timeline = input.Timeline.Trim(),
                Status = "Submitted", CreatedAtUtc = now, Version = Guid.NewGuid() };
            db.ProjectEnquiries.Add(enquiry);
            db.EnquiryStatusHistory.Add(new EnquiryStatusHistory { Id = Guid.NewGuid(), EnquiryId = enquiry.Id,
                Status = enquiry.Status, ActorUserId = sender, ChangedAtUtc = now });
            var recipients = input.ProfessionalProfileId.HasValue
                ? await db.ProfessionalProfiles.Where(x => x.Id == input.ProfessionalProfileId).Select(x => x.UserId).ToListAsync(ct)
                : await db.CompanyMembers.Where(x => x.CompanyId == input.CompanyId && (x.Role == "Owner" || x.Role == "Administrator"))
                    .Select(x => x.UserId).ToListAsync(ct);
            foreach (var recipient in recipients.Distinct().Where(x => x != sender))
                db.AddNotification(recipient, "You received a project enquiry.", "/account/enquiries");
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToResponse(enquiry));
        }).RequireAuthorization().RequireRateLimiting("enquiries");

        app.MapGet("/api/v1/enquiries/sent", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await db.ProjectEnquiries.AsNoTracking().Where(x => x.SenderUserId == userId)
                .OrderByDescending(x => x.CreatedAtUtc).Select(x => new EnquiryResponse(x.Id, x.ProfessionalProfileId, x.CompanyId,
                    x.Title, x.Description, x.Location, x.ContactEmail, x.ProjectType, x.BudgetRange, x.Timeline, x.Status, x.CreatedAtUtc, x.Version, x.PreferredContactMethod, x.ContactPhone, x.SenderUserId == null, x.RecipientRemoved)).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapGet("/api/v1/enquiries/received", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var enquiries = db.ProjectEnquiries.AsNoTracking().Where(x =>
                db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
                db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator")));
            return Results.Ok(await enquiries.OrderByDescending(x => x.CreatedAtUtc)
                .Select(x => new EnquiryResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description,
                    x.Location, x.ContactEmail, x.ProjectType, x.BudgetRange, x.Timeline, x.Status, x.CreatedAtUtc, x.Version, x.PreferredContactMethod, x.ContactPhone, x.SenderUserId == null, x.RecipientRemoved)).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapGet("/api/v1/enquiries/{box}/page", async (string box, int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (box is not ("sent" or "received") || number is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = db.ProjectEnquiries.AsNoTracking();
            query = box == "sent" ? query.Where(x => x.SenderUserId == userId) : query.Where(x =>
                db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
                db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator")));
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new EnquiryResponse(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description, x.Location, x.ContactEmail,
                    x.ProjectType, x.BudgetRange, x.Timeline, x.Status, x.CreatedAtUtc, x.Version, x.PreferredContactMethod, x.ContactPhone, x.SenderUserId == null, x.RecipientRemoved)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<EnquiryResponse>>();

        app.MapGet("/api/v1/enquiries/{id:guid}/history", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var allowed = await db.ProjectEnquiries.AsNoTracking().AnyAsync(x => x.Id == id && (x.SenderUserId == userId ||
                db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
                db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator"))), ct);
            if (!allowed) return Results.NotFound();
            return Results.Ok(await db.EnquiryStatusHistory.AsNoTracking().Where(x => x.EnquiryId == id).OrderBy(x => x.ChangedAtUtc).ThenBy(x => x.Id)
                .Select(x => new EnquiryHistoryResponse(x.Status, x.ChangedAtUtc)).ToListAsync(ct));
        }).RequireAuthorization();

        app.MapPost("/api/v1/enquiries/{id:guid}/status", async (Guid id, EnquiryStatusInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (string.IsNullOrWhiteSpace(input.Status)) return Results.BadRequest();
            var enquiry = await db.ProjectEnquiries.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (enquiry is null) return Results.NotFound();
            var isRecipient = await db.ProfessionalProfiles.AnyAsync(p => p.Id == enquiry.ProfessionalProfileId && p.UserId == userId, ct) ||
                await db.CompanyMembers.AnyAsync(m => m.CompanyId == enquiry.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator"), ct);
            var senderClosing = enquiry.SenderUserId == userId && input.Status == "Closed" && enquiry.Status != "Closed";
            if (!isRecipient && enquiry.SenderUserId != userId) return Results.NotFound();
            var validRecipientTransition = isRecipient &&
                Transitions.TryGetValue(enquiry.Status, out var allowed) && allowed.Contains(input.Status);
            if (enquiry.Version != input.Version || !(senderClosing || validRecipientTransition)) return Results.Conflict();
            enquiry.Status = input.Status; enquiry.Version = Guid.NewGuid();
            db.EnquiryStatusHistory.Add(new EnquiryStatusHistory { Id = Guid.NewGuid(), EnquiryId = id,
                Status = enquiry.Status, ActorUserId = userId, ChangedAtUtc = DateTime.UtcNow });
            if (enquiry.SenderUserId is not null && enquiry.SenderUserId != userId)
                db.AddNotification(enquiry.SenderUserId, "A project enquiry was updated.", "/account/enquiries");
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(enquiry));
        }).RequireAuthorization();
    }

    private static EnquiryResponse ToResponse(ProjectEnquiry x) =>
        new(x.Id, x.ProfessionalProfileId, x.CompanyId, x.Title, x.Description, x.Location, x.ContactEmail, x.ProjectType, x.BudgetRange, x.Timeline, x.Status, x.CreatedAtUtc, x.Version, x.PreferredContactMethod, x.ContactPhone, x.SenderUserId == null, x.RecipientRemoved);
}

public sealed record EnquiryInput(Guid? ProfessionalProfileId, Guid? CompanyId, string Title, string Description, string Location, string ContactEmail, string ProjectType, string BudgetRange, string Timeline, string? PreferredContactMethod = null, string? ContactPhone = null);
public sealed record EnquiryStatusInput(string Status, Guid Version);
public sealed record EnquiryHistoryResponse(string Status, DateTime ChangedAtUtc);
public sealed record EnquiryResponse(Guid Id, Guid? ProfessionalProfileId, Guid? CompanyId, string Title, string Description, string Location, string ContactEmail, string ProjectType, string BudgetRange, string Timeline, string Status, DateTime CreatedAtUtc, Guid Version, string? PreferredContactMethod, string? ContactPhone, bool SenderRemoved, bool RecipientRemoved);
