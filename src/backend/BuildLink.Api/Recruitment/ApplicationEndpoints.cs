using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using BuildLink.Api.Notifications;

namespace BuildLink.Api.Recruitment;

public static class ApplicationEndpoints
{
    private static readonly Dictionary<string, string[]> Transitions = new()
    {
        ["Submitted"] = ["Under Review", "Shortlisted", "Rejected"],
        ["Under Review"] = ["Shortlisted", "Rejected"],
        ["Shortlisted"] = ["Interview", "Rejected"],
        ["Interview"] = ["Offered", "Rejected"],
        ["Offered"] = ["Hired", "Rejected"]
    };

    public static void MapApplicationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/v1/jobs/{jobId:guid}/applications", async (Guid jobId, ApplyInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (input.CoverLetter is null || input.CoverLetter.Length > 5000) return Results.BadRequest();
            if (!await db.ProfessionalProfiles.AnyAsync(x => x.UserId == userId, ct)) return Results.Problem(statusCode: 409, detail: "A professional profile is required.");
            if (input.ResumeDocumentId.HasValue &&
                !await db.ResumeDocuments.AnyAsync(x => x.Id == input.ResumeDocumentId && x.UserId == userId, ct)) return Results.BadRequest();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var visible = await (from job in db.JobListings join company in db.Companies on job.CompanyId equals company.Id
                                 where job.Id == jobId && job.IsPublished && !job.IsSuppressed && company.IsPublished && !company.IsSuppressed &&
                                     (job.ApplicationDeadline == null || job.ApplicationDeadline >= today) select job.Id).AnyAsync(ct);
            if (!visible) return Results.NotFound();
            var now = DateTime.UtcNow;
            var application = new JobApplication { Id = Guid.NewGuid(), JobId = jobId, UserId = userId, Status = "Submitted",
                CoverLetter = input.CoverLetter.Trim(), ResumeDocumentId = input.ResumeDocumentId, ShareProfileWithEmployer = input.ShareProfileWithEmployer, CreatedAtUtc = now, Version = Guid.NewGuid() };
            db.JobApplications.Add(application);
            db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application.Id,
                Status = application.Status, ActorUserId = userId, ChangedAtUtc = now });
            var managers = await (from job in db.JobListings join member in db.CompanyMembers on job.CompanyId equals member.CompanyId
                                  where job.Id == jobId && (member.Role == "Owner" || member.Role == "Administrator" || member.Role == "Recruiter")
                                  select member.UserId).Distinct().ToListAsync(ct);
            foreach (var manager in managers.Where(x => x != userId))
                db.AddNotification(manager, "A job received a new application.", "/account/jobs");
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(ToResponse(application));
        }).RequireAuthorization().Produces<ApplicationResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/applications/mine", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await db.JobApplications.AsNoTracking().Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Select(x => new ApplicationResponse(x.Id, x.JobId, x.Status, x.CoverLetter, x.CreatedAtUtc, x.Version, x.ShareProfileWithEmployer)).ToListAsync(ct));
        }).RequireAuthorization().Produces<List<ApplicationResponse>>();

        app.MapGet("/api/v1/applications/mine/page", async (int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var query = db.JobApplications.AsNoTracking().Where(x => x.UserId == userId);
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new ApplicationResponse(x.Id, x.JobId, x.Status, x.CoverLetter, x.CreatedAtUtc, x.Version, x.ShareProfileWithEmployer)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<ApplicationResponse>>();

        app.MapPost("/api/v1/applications/{id:guid}/revoke-profile-sharing", async (Guid id, VersionInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var application = await db.JobApplications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (application is null) return Results.NotFound();
            if (application.Version != input.Version || !application.ShareProfileWithEmployer) return Results.Conflict();
            application.ShareProfileWithEmployer = false; application.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(application));
        }).RequireAuthorization().Produces<ApplicationResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/applications/{id:guid}/history", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var allowed = await (from application in db.JobApplications.AsNoTracking() join job in db.JobListings.AsNoTracking() on application.JobId equals job.Id
                where application.Id == id && (application.UserId == userId || db.CompanyMembers.Any(member => member.CompanyId == job.CompanyId && member.UserId == userId &&
                    (member.Role == "Owner" || member.Role == "Administrator" || member.Role == "Recruiter"))) select application.Id).AnyAsync(ct);
            if (!allowed) return Results.NotFound();
            return Results.Ok(await db.ApplicationStatusHistory.AsNoTracking().Where(x => x.ApplicationId == id).OrderBy(x => x.ChangedAtUtc).ThenBy(x => x.Id)
                .Select(x => new ApplicationHistoryResponse(x.Status, x.ChangedAtUtc)).ToListAsync(ct));
        }).RequireAuthorization().Produces<List<ApplicationHistoryResponse>>().ProducesProblem(404);

        app.MapPost("/api/v1/applications/{id:guid}/withdraw", async (Guid id, VersionInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var application = await db.JobApplications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (application is null) return Results.NotFound();
            if (application.Version != input.Version || application.Status is "Withdrawn" or "Hired" or "Rejected") return Results.Conflict();
            application.Status = "Withdrawn"; application.Version = Guid.NewGuid();
            db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = id,
                Status = application.Status, ActorUserId = userId, ChangedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(application));
        }).RequireAuthorization().Produces<ApplicationResponse>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(409);

        app.MapGet("/api/v1/companies/{companyId:guid}/jobs/{jobId:guid}/applications", async (Guid companyId, Guid jobId,
            ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            if (!await db.JobListings.AnyAsync(x => x.Id == jobId && x.CompanyId == companyId, ct)) return Results.NotFound();
            var applications = await (from application in db.JobApplications.AsNoTracking()
                                      join candidate in db.ProfessionalProfiles.AsNoTracking() on application.UserId equals candidate.UserId into profiles
                                      from profile in profiles.DefaultIfEmpty()
                                      where application.JobId == jobId
                                      orderby application.CreatedAtUtc descending
                                      select new EmployerApplicationResponse(application.Id, application.Status, application.CoverLetter,
                                          application.CreatedAtUtc, application.Version, profile != null ? profile.FullName : application.UserId == null ? "Deleted account" : "Unavailable profile", profile != null ? profile.Headline : "", application.ResumeDocumentId != null && application.Status != "Withdrawn",
                                          profile != null && profile.IsPublished && !profile.IsSuppressed && application.Status != "Withdrawn" ? profile.Slug : null,
                                          application.ShareProfileWithEmployer && application.Status != "Withdrawn", application.UserId == null)).ToListAsync(ct);
            return Results.Ok(applications);
        }).RequireAuthorization();

        app.MapGet("/api/v1/companies/{companyId:guid}/jobs/{jobId:guid}/applications/page", async (Guid companyId, Guid jobId, int? page,
            ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            if (!await CanManage(db, companyId, principal, ct) || !await db.JobListings.AnyAsync(x => x.Id == jobId && x.CompanyId == companyId, ct)) return Results.NotFound();
            var query = from application in db.JobApplications.AsNoTracking() join candidate in db.ProfessionalProfiles.AsNoTracking() on application.UserId equals candidate.UserId into profiles
                        from profile in profiles.DefaultIfEmpty() where application.JobId == jobId select new { application, profile };
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.application.CreatedAtUtc).ThenBy(x => x.application.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new EmployerApplicationResponse(x.application.Id, x.application.Status, x.application.CoverLetter, x.application.CreatedAtUtc,
                    x.application.Version, x.profile != null ? x.profile.FullName : x.application.UserId == null ? "Deleted account" : "Unavailable profile", x.profile != null ? x.profile.Headline : "", x.application.ResumeDocumentId != null && x.application.Status != "Withdrawn",
                    x.profile != null && x.profile.IsPublished && !x.profile.IsSuppressed && x.application.Status != "Withdrawn" ? x.profile.Slug : null,
                    x.application.ShareProfileWithEmployer && x.application.Status != "Withdrawn", x.application.UserId == null)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<EmployerApplicationResponse>>();

        app.MapGet("/api/v1/companies/{companyId:guid}/jobs/{jobId:guid}/applications/{id:guid}/profile", async (Guid companyId, Guid jobId, Guid id,
            ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var profile = await (from application in db.JobApplications.AsNoTracking()
                join job in db.JobListings.AsNoTracking() on application.JobId equals job.Id
                join candidate in db.ProfessionalProfiles.AsNoTracking() on application.UserId equals candidate.UserId
                where application.Id == id && job.Id == jobId && job.CompanyId == companyId && application.Status != "Withdrawn" && application.ShareProfileWithEmployer
                select new { candidate.Id, candidate.FullName, candidate.Headline, candidate.City, candidate.State, candidate.Country, candidate.YearsExperience, candidate.Biography, candidate.Website }).SingleOrDefaultAsync(ct);
            if (profile is null) return Results.NotFound();
            var entries = await db.ProfileEntries.AsNoTracking().Where(x => x.ProfileId == profile.Id).OrderBy(x => x.Kind).ThenBy(x => x.Title)
                .Select(x => new CandidateEntryResponse(x.Kind, x.Title, x.Organisation, x.Description, x.StartYear, x.EndYear)).Take(200).ToListAsync(ct);
            return Results.Ok(new CandidateProfileResponse(profile.FullName, profile.Headline, profile.City, profile.State, profile.Country, profile.YearsExperience, profile.Biography, profile.Website, entries));
        }).RequireAuthorization();

        app.MapGet("/api/v1/companies/{companyId:guid}/jobs/{jobId:guid}/applications/{id:guid}/profile/entries/page", async (Guid companyId, Guid jobId, Guid id, int? page,
            ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var profileId = await (from application in db.JobApplications.AsNoTracking()
                join job in db.JobListings.AsNoTracking() on application.JobId equals job.Id
                join candidate in db.ProfessionalProfiles.AsNoTracking() on application.UserId equals candidate.UserId
                where application.Id == id && job.Id == jobId && job.CompanyId == companyId && application.Status != "Withdrawn" && application.ShareProfileWithEmployer
                select (Guid?)candidate.Id).SingleOrDefaultAsync(ct);
            if (profileId is null) return Results.NotFound();
            var query = db.ProfileEntries.AsNoTracking().Where(x => x.ProfileId == profileId);
            const int pageSize = 25;
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Kind).ThenBy(x => x.Title).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new CandidateEntryResponse(x.Kind, x.Title, x.Organisation, x.Description, x.StartYear, x.EndYear)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<CandidateEntryResponse>>();

        app.MapPost("/api/v1/companies/{companyId:guid}/jobs/{jobId:guid}/applications/{id:guid}/status",
            async (Guid companyId, Guid jobId, Guid id, ApplicationStatusInput input, ClaimsPrincipal principal,
                HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!await CanManage(db, companyId, principal, ct)) return Results.NotFound();
            var application = await (from item in db.JobApplications join job in db.JobListings on item.JobId equals job.Id
                                     where item.Id == id && job.Id == jobId && job.CompanyId == companyId select item).SingleOrDefaultAsync(ct);
            if (application is null) return Results.NotFound();
            if (application.UserId is null || application.Version != input.Version || input.Status is null ||
                !Transitions.TryGetValue(application.Status, out var allowed) || !allowed.Contains(input.Status)) return Results.Conflict();
            application.Status = input.Status; application.Version = Guid.NewGuid();
            db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = id,
                Status = application.Status, ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, ChangedAtUtc = DateTime.UtcNow });
            if (application.UserId != principal.FindFirstValue(ClaimTypes.NameIdentifier))
                db.AddNotification(application.UserId, "Your job application status changed.", "/account/applications");
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(ToResponse(application));
        }).RequireAuthorization();
    }

    private static Task<bool> CanManage(BuildLinkDbContext db, Guid companyId, ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return db.CompanyMembers.AnyAsync(x => x.CompanyId == companyId && x.UserId == userId &&
            (x.Role == "Owner" || x.Role == "Administrator" || x.Role == "Recruiter"), ct);
    }
    private static ApplicationResponse ToResponse(JobApplication x) => new(x.Id, x.JobId, x.Status, x.CoverLetter, x.CreatedAtUtc, x.Version, x.ShareProfileWithEmployer);
}

public sealed record ApplyInput(string CoverLetter, Guid? ResumeDocumentId, bool ShareProfileWithEmployer = false);
public sealed record VersionInput(Guid Version);
public sealed record ApplicationStatusInput(string Status, Guid Version);
public sealed record ApplicationResponse(Guid Id, Guid JobId, string Status, string CoverLetter, DateTime CreatedAtUtc, Guid Version, bool ShareProfileWithEmployer);
public sealed record EmployerApplicationResponse(Guid Id, string Status, string CoverLetter, DateTime CreatedAtUtc, Guid Version, string FullName, string Headline, bool HasResume, string? PublicProfileSlug, bool HasSharedProfile, bool IsAnonymized);
public sealed record CandidateEntryResponse(string Kind, string Title, string Organisation, string Description, int? StartYear, int? EndYear);
public sealed record CandidateProfileResponse(string FullName, string Headline, string City, string State, string Country, int? YearsExperience, string Biography, string? Website, List<CandidateEntryResponse> Entries);
public sealed record ApplicationHistoryResponse(string Status, DateTime ChangedAtUtc);
