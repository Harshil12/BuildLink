using System.Security.Claims;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using BuildLink.Api.Notifications;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
namespace BuildLink.Api.Identity;
public static class DeletionRequestEndpoints
{
    public static void MapDeletionRequestEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/account/deletion-readiness", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var ownedCompanies = await (from member in db.CompanyMembers.AsNoTracking() join company in db.Companies.AsNoTracking() on member.CompanyId equals company.Id
                where member.UserId == userId && member.Role == "Owner" orderby company.Name
                select new DeletionOwnedCompany(company.Id, company.Name)).ToListAsync(ct);
            return Results.Ok(new DeletionReadiness(ownedCompanies, principal.IsInRole("Administrator")));
        }).RequireAuthorization();
        app.MapGet("/api/v1/account/deletion-requests", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(await db.AccountDeletionRequests.AsNoTracking().Where(x => x.UserId == userId)
                .OrderByDescending(x => x.CreatedAtUtc).Take(20)
                .Select(x => new DeletionResponse(x.Id, x.Status, x.CreatedAtUtc, x.Version)).ToListAsync(ct));
        }).RequireAuthorization();
        app.MapGet("/api/v1/account/deletion-requests/page", async (int? page, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            if (page is < 1 or > 10000) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var number = page ?? 1; const int pageSize = 20;
            var query = db.AccountDeletionRequests.AsNoTracking().Where(x => x.UserId == userId);
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new DeletionResponse(x.Id, x.Status, x.CreatedAtUtc, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).RequireAuthorization().Produces<PagedResponse<DeletionResponse>>();
        app.MapPost("/api/v1/account/deletion-requests", async (ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var request = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = userId, Status = "Pending", Note = "",
                CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
            db.AccountDeletionRequests.Add(request);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new DeletionResponse(request.Id, request.Status, request.CreatedAtUtc, request.Version));
        }).RequireAuthorization().RequireRateLimiting("enquiries");
        app.MapPost("/api/v1/account/deletion-requests/{id:guid}/cancel", async (Guid id, DeletionVersion input,
            ClaimsPrincipal principal, HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var request = await db.AccountDeletionRequests.SingleOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
            if (request is null) return Results.NotFound();
            if (request.Status is not ("Pending" or "In Review") || request.Version != input.Version) return Results.Conflict();
            request.Status = "Cancelled"; request.Version = Guid.NewGuid();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = userId!, Action = "deletion.cancelled", ResourceType = "AccountDeletionRequest", ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.Ok(new DeletionResponse(request.Id, request.Status, request.CreatedAtUtc, request.Version));
        }).RequireAuthorization();

        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization("PlatformAdministrator");
        admin.MapGet("/deletion-requests", async (BuildLinkDbContext db, CancellationToken ct) =>
            Results.Ok(await db.AccountDeletionRequests.AsNoTracking().Where(x => x.Status == "Pending" || x.Status == "In Review")
                .OrderBy(x => x.CreatedAtUtc).Take(100)
                .Select(x => new AdminDeletionResponse(x.Id, x.UserId, x.Status, x.CreatedAtUtc, x.Version)).ToListAsync(ct)));
        admin.MapGet("/deletion-requests/page", async (int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            const int pageSize = 25;
            var query = db.AccountDeletionRequests.AsNoTracking().Where(x => x.Status == "Pending" || x.Status == "In Review");
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new AdminDeletionResponse(x.Id, x.UserId, x.Status, x.CreatedAtUtc, x.Version)).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).Produces<PagedResponse<AdminDeletionResponse>>();
        admin.MapGet("/deletion-cleanup/page", async (int? page, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var number = page ?? 1;
            if (number is < 1 or > 10000) return Results.BadRequest();
            const int pageSize = 25;
            var query = db.DeletionCleanupReceipts.AsNoTracking();
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.RequestId).Skip((number - 1) * pageSize).Take(pageSize)
                .Select(x => new DeletionCleanupResponse(x.RequestId, x.CreatedAtUtc, x.FilesScheduled,
                    db.StorageDeletions.Count(item => item.DeletionRequestId == x.RequestId),
                    db.StorageDeletions.Count(item => item.DeletionRequestId == x.RequestId && item.Attempts > 0), x.UploadsAssociated,
                    db.StorageUploadIntents.Count(item => item.DeletionRequestId == x.RequestId),
                    db.StorageUploadIntents.Count(item => item.DeletionRequestId == x.RequestId && item.Attempts > 0))).ToListAsync(ct);
            return Results.Ok(new { items, page = number, pageSize, total });
        }).Produces<PagedResponse<DeletionCleanupResponse>>();
        admin.MapGet("/deletion-requests/{id:guid}/impact", async (Guid id, ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var request = await db.AccountDeletionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && (x.Status == "Pending" || x.Status == "In Review"), ct);
            if (request is null) return Results.NotFound();
            var userId = request.UserId;
            var profileId = await db.ProfessionalProfiles.IgnoreQueryFilters().AsNoTracking().Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
            var ownedCompanies = await db.CompanyMembers.CountAsync(x => x.UserId == userId && x.Role == "Owner", ct);
            var memberships = await db.CompanyMembers.CountAsync(x => x.UserId == userId, ct);
            var applications = await db.JobApplications.CountAsync(x => x.UserId == userId, ct);
            var sentEnquiries = await db.ProjectEnquiries.CountAsync(x => x.SenderUserId == userId, ct);
            var receivedEnquiries = profileId.HasValue ? await db.ProjectEnquiries.CountAsync(x => x.ProfessionalProfileId == profileId, ct) : 0;
            var verificationRequests = await db.VerificationRequests.CountAsync(x => x.UserId == userId, ct);
            var resumes = await db.ResumeDocuments.CountAsync(x => x.UserId == userId, ct);
            var projects = profileId.HasValue ? await db.PortfolioProjects.CountAsync(x => x.ProfessionalProfileId == profileId, ct) : 0;
            var reports = await db.ContentReports.CountAsync(x => x.ReporterUserId == userId, ct);
            var ownershipTransfers = await db.CompanyOwnershipTransfers.CountAsync(x => x.FromUserId == userId || x.ToUserId == userId, ct);
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Action = "deletion.impact_viewed", ResourceType = "AccountDeletionRequest", ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new DeletionImpact(profileId.HasValue, ownedCompanies, memberships, applications, sentEnquiries, receivedEnquiries, verificationRequests, resumes, projects, reports, ownershipTransfers));
        });
        admin.MapPost("/deletion-requests/{id:guid}/review", async (Guid id, DeletionVersion input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            var request = await db.AccountDeletionRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (request is null) return Results.NotFound();
            if (request.Status != "Pending" || request.Version != input.Version) return Results.Conflict();
            request.Status = "In Review"; request.Version = Guid.NewGuid();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Action = "deletion.review_started", ResourceType = "AccountDeletionRequest", ResourceId = id.ToString(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            return Results.NoContent();
        });
        admin.MapGet("/deletion-journal/status", async (IDeletionJournal journal, IConfiguration config, CancellationToken ct) =>
        {
            if (!journal.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            try { return Results.Ok(new { configured = true, prepared = await journal.CountPreparedAsync(ct), replayEnabled = config.GetValue<bool>("DeletionJournal:EnableReplay") }); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Results.Problem(statusCode: 503, detail: "The deletion journal is unavailable."); }
        });
        admin.MapGet("/deletion-journal/committed/page", async (DateTimeOffset? after, int? page, IDeletionJournal journal, CancellationToken ct) =>
        {
            if (!journal.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (page is < 1 or > 10000) return Results.BadRequest();
            try { return Results.Ok(await journal.ListCommittedAsync(after, page ?? 1, ct)); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Results.Problem(statusCode: 503, detail: "The deletion journal is unavailable."); }
        }).Produces<DeletionJournalPage>();
        admin.MapGet("/deletion-journal/prepared/page", async (int? page, IDeletionJournal journal, CancellationToken ct) =>
        {
            if (!journal.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (page is < 1 or > 10000) return Results.BadRequest();
            try { return Results.Ok(await journal.ListPreparedAsync(page ?? 1, ct)); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Results.Problem(statusCode: 503, detail: "The deletion journal is unavailable."); }
        }).Produces<PreparedDeletionJournalPage>();
        admin.MapPost("/deletion-journal/{id:guid}/prepare-replay", async (Guid id, DeletionReplayInput input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, BuildLinkDbContext db, IConfiguration config, IDeletionJournal journal, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!config.GetValue<bool>("DeletionJournal:EnableReplay") || !journal.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (input.Confirmation != "RESTORE" || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            CommittedDeletion? entry;
            try { entry = await journal.FindCommittedAsync(id, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Results.Problem(statusCode: 503, detail: "The deletion journal is unavailable."); }
            if (entry is null) return Results.NotFound();
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (await db.DeletionCleanupReceipts.AnyAsync(x => x.RequestId == id, ct)) return Results.Conflict();
            if (!await db.Users.AnyAsync(x => x.Id == entry.UserId, ct)) return Results.Conflict();
            var request = await db.AccountDeletionRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (request is not null && (request.UserId != entry.UserId || request.Status is not ("Pending" or "In Review"))) return Results.Conflict();
            if (await db.AccountDeletionRequests.AnyAsync(x => x.UserId == entry.UserId && x.Id != id && (x.Status == "Pending" || x.Status == "In Review"), ct)) return Results.Conflict();
            if (request is null)
            {
                request = new AccountDeletionRequest { Id = id, UserId = entry.UserId, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid(), JournalReplay = true };
                db.AccountDeletionRequests.Add(request);
            }
            else { request.Status = "In Review"; request.Version = Guid.NewGuid(); request.JournalReplay = true; }
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Action = "deletion.replay_prepared",
                ResourceType = "AccountDeletionRequest", ResourceId = id.ToString(), Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
            try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" or "40001" }) { return Results.Conflict(); }
            catch (Npgsql.PostgresException ex) when (ex.SqlState == "40001") { return Results.Conflict(); }
            return Results.Ok(new DeletionResponse(request.Id, request.Status, request.CreatedAtUtc, request.Version));
        });
        admin.MapPost("/deletion-requests/{id:guid}/complete", async (Guid id, DeletionCompletion input, ClaimsPrincipal principal,
            HttpContext context, IAntiforgery antiforgery, UserManager<IdentityUser> users, BuildLinkDbContext db, IConfiguration config,
            IDeletionJournal journal, IHostEnvironment environment, ILoggerFactory loggerFactory, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (!config.GetValue<bool>("AccountDeletion:EnableLimitedDeletion")) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if ((!environment.IsDevelopment() || config.GetValue<bool>("DeletionJournal:Required") || !string.IsNullOrWhiteSpace(config["DeletionJournal:ConnectionString"])) && !journal.IsConfigured)
                return Results.Problem(statusCode: 503, detail: "An independent deletion journal is required.");
            if (input.Confirmation != "DELETE" || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) return Results.BadRequest();
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            try
            {
                var request = await db.AccountDeletionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
                if (request is null) return Results.NotFound();
                if (request.Status != "In Review" || request.Version != input.Version) return Results.Conflict();
                var user = await users.FindByIdAsync(request.UserId);
                if (user is null || await users.IsInRoleAsync(user, "Administrator")) return Results.Problem(statusCode: 409, detail: "Administrator accounts cannot be deleted through this workflow.");
                if (await db.AccountRetentionHolds.AnyAsync(x => x.UserId == user.Id, ct))
                    return Results.Problem(statusCode: 409, detail: "The account is under retention hold.");
                CommittedDeletion? replay = null;
                if (request.JournalReplay)
                {
                    if (!config.GetValue<bool>("DeletionJournal:EnableReplay") || !journal.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                    try { replay = await journal.FindCommittedAsync(id, ct); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception) { return Results.Problem(statusCode: 503, detail: "The deletion journal is unavailable."); }
                    if (replay is null || replay.UserId != user.Id) return Results.Conflict();
                }
                await using (var command = db.Database.GetDbConnection().CreateCommand())
                {
                    command.Transaction = transaction.GetDbTransaction();
                    command.CommandText = "SELECT pg_try_advisory_xact_lock(hashtextextended(@key, 0))";
                    var parameter = command.CreateParameter(); parameter.ParameterName = "key"; parameter.Value = "account-upload:" + user.Id; command.Parameters.Add(parameter);
                    if (await command.ExecuteScalarAsync(ct) is not true) return Results.Problem(statusCode: 409, detail: "An upload is in progress. Retry deletion after it finishes.");
                }
                var profileId = await db.ProfessionalProfiles.IgnoreQueryFilters().Where(x => x.UserId == user.Id).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
                var blocked = await db.CompanyMembers.AnyAsync(x => x.UserId == user.Id && x.Role == "Owner", ct);
                if (blocked) return Results.Problem(statusCode: 409, detail: "Shared or retained records require a separate resolution before this account can be deleted.");
                if (await db.VerificationRequests.AnyAsync(x => x.UserId == user.Id && x.RetentionHeld, ct))
                    return Results.Problem(statusCode: 409, detail: "A verification request is under retention hold.");
                if (await db.JobApplications.AnyAsync(x => x.RetentionHeld && (x.UserId == user.Id || db.ApplicationStatusHistory.Any(h => h.ApplicationId == x.Id && h.ActorUserId == user.Id)), ct) ||
                    await db.ProjectEnquiries.AnyAsync(x => x.RetentionHeld && (x.SenderUserId == user.Id || (profileId != null && x.ProfessionalProfileId == profileId) || db.EnquiryStatusHistory.Any(h => h.EnquiryId == x.Id && h.ActorUserId == user.Id)), ct))
                    return Results.Problem(statusCode: 409, detail: "A shared record is under retention hold.");
                var keys = await db.ResumeDocuments.Where(x => x.UserId == user.Id).Select(x => x.StorageKey).ToListAsync(ct);
                keys.AddRange(await (from document in db.VerificationDocuments join verification in db.VerificationRequests on document.VerificationRequestId equals verification.Id
                    where verification.UserId == user.Id && verification.CompanyId == null select document.StorageKey).ToListAsync(ct));
                if (profileId.HasValue)
                {
                    keys.AddRange(await db.BrandImages.Where(x => x.ProfessionalProfileId == profileId).Select(x => x.StorageKey).ToListAsync(ct));
                    keys.AddRange(await (from media in db.PortfolioMedia join project in db.PortfolioProjects on media.ProjectId equals project.Id
                        where project.ProfessionalProfileId == profileId select media.StorageKey).ToListAsync(ct));
                }
                if (replay is not null) keys.AddRange(replay.StorageKeys);
                var distinctKeys = keys.Distinct().ToArray();
                if (journal.IsConfigured && replay is null)
                {
                    var pendingUploadKeys = await db.StorageUploadIntents.Where(x => x.OwnerUserId == user.Id).Select(x => x.StorageKey).ToListAsync(ct);
                    try { await journal.PrepareAsync(id, user.Id, distinctKeys.Concat(pendingUploadKeys).Distinct().ToArray(), ct); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception) { return Results.Problem(statusCode: 503, detail: "The deletion journal is unavailable."); }
                }
                var receipt = new DeletionCleanupReceipt { RequestId = id, CreatedAtUtc = DateTime.UtcNow, FilesScheduled = distinctKeys.Length };
                db.DeletionCleanupReceipts.Add(receipt);
                foreach (var key in distinctKeys) db.ScheduleStorageDeletion(key, id);
                await db.SaveChangesAsync(ct);
                receipt.UploadsAssociated = await db.StorageUploadIntents.Where(x => x.OwnerUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.OwnerUserId, (string?)null).SetProperty(x => x.DeletionRequestId, id), ct);
                var deletedRequest = await db.AccountDeletionRequests.Where(x => x.Id == id && x.Version == input.Version && x.Status == "In Review").ExecuteDeleteAsync(ct);
                if (deletedRequest != 1) return Results.Conflict();
                await db.AccountDeletionRequests.Where(x => x.UserId == user.Id).ExecuteDeleteAsync(ct);
                await db.ContentReports.Where(x => x.ReporterUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.ReporterUserId, (string?)null)
                        .SetProperty(x => x.Reason, "Removed on account deletion").SetProperty(x => x.ResolutionNote, "")
                        .SetProperty(x => x.Version, Guid.NewGuid()), ct);
                var applicationManagers = await (from application in db.JobApplications.AsNoTracking()
                    join job in db.JobListings.AsNoTracking() on application.JobId equals job.Id
                    join member in db.CompanyMembers.AsNoTracking() on job.CompanyId equals member.CompanyId
                    where application.UserId == user.Id && (member.Role == "Owner" || member.Role == "Administrator" || member.Role == "Recruiter")
                    select member.UserId).Distinct().ToListAsync(ct);
                foreach (var manager in applicationManagers.Where(x => x != user.Id)) db.AddNotification(manager, "An applicant account was removed.", "/account/jobs");
                await db.JobApplications.Where(x => x.UserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.UserId, (string?)null).SetProperty(x => x.CoverLetter, "")
                        .SetProperty(x => x.ResumeDocumentId, (Guid?)null).SetProperty(x => x.ShareProfileWithEmployer, false)
                        .SetProperty(x => x.Version, Guid.NewGuid()), ct);
                await db.ApplicationStatusHistory.Where(x => x.ActorUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.ActorUserId, "deleted-account"), ct);
                var closingEnquiries = await db.ProjectEnquiries.AsNoTracking().Where(x => x.Status != "Closed" &&
                    (x.SenderUserId == user.Id || (profileId != null && x.ProfessionalProfileId == profileId))).Select(x => x.Id).ToListAsync(ct);
                var notifyEnquiryUsers = await (from enquiry in db.ProjectEnquiries.AsNoTracking()
                    join profile in db.ProfessionalProfiles.IgnoreQueryFilters().AsNoTracking() on enquiry.ProfessionalProfileId equals profile.Id
                    where enquiry.SenderUserId == user.Id && enquiry.Status != "Closed" select profile.UserId).ToListAsync(ct);
                notifyEnquiryUsers.AddRange(await (from enquiry in db.ProjectEnquiries.AsNoTracking()
                    join member in db.CompanyMembers.AsNoTracking() on enquiry.CompanyId equals member.CompanyId
                    where enquiry.SenderUserId == user.Id && enquiry.Status != "Closed" && (member.Role == "Owner" || member.Role == "Administrator")
                    select member.UserId).ToListAsync(ct));
                if (profileId.HasValue)
                    notifyEnquiryUsers.AddRange(await db.ProjectEnquiries.AsNoTracking().Where(x => x.ProfessionalProfileId == profileId && x.Status != "Closed" && x.SenderUserId != null)
                        .Select(x => x.SenderUserId!).ToListAsync(ct));
                foreach (var recipient in notifyEnquiryUsers.Where(x => x != user.Id).Distinct())
                    db.AddNotification(recipient, "A project enquiry was closed after an account was removed.", "/account/enquiries");
                db.EnquiryStatusHistory.AddRange(closingEnquiries.Select(enquiryId => new EnquiryStatusHistory { Id = Guid.NewGuid(), EnquiryId = enquiryId,
                    Status = "Closed", ActorUserId = "deleted-account", ChangedAtUtc = DateTime.UtcNow }));
                await db.ProjectEnquiries.Where(x => x.SenderUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.SenderUserId, (string?)null).SetProperty(x => x.Title, "Removed on account deletion")
                        .SetProperty(x => x.Description, "").SetProperty(x => x.Location, "").SetProperty(x => x.ContactEmail, "")
                        .SetProperty(x => x.ContactPhone, (string?)null).SetProperty(x => x.PreferredContactMethod, (string?)null)
                        .SetProperty(x => x.ProjectType, "").SetProperty(x => x.BudgetRange, "").SetProperty(x => x.Timeline, "")
                        .SetProperty(x => x.Status, "Closed").SetProperty(x => x.Version, Guid.NewGuid()), ct);
                if (profileId.HasValue)
                    await db.ProjectEnquiries.Where(x => x.ProfessionalProfileId == profileId)
                        .ExecuteUpdateAsync(set => set.SetProperty(x => x.ProfessionalProfileId, (Guid?)null).SetProperty(x => x.RecipientRemoved, true)
                            .SetProperty(x => x.Status, "Closed").SetProperty(x => x.Version, Guid.NewGuid()), ct);
                await db.EnquiryStatusHistory.Where(x => x.ActorUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.ActorUserId, "deleted-account"), ct);
                var transferRecipients = await db.CompanyOwnershipTransfers.AsNoTracking()
                    .Where(x => (x.FromUserId == user.Id || x.ToUserId == user.Id) && x.Status == "Pending")
                    .Select(x => x.FromUserId == user.Id ? x.ToUserId : x.FromUserId).Where(x => x != null && x != user.Id).Distinct().ToListAsync(ct);
                await db.CompanyOwnershipTransfers.Where(x => (x.FromUserId == user.Id || x.ToUserId == user.Id) && x.Status == "Pending")
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, "Cancelled").SetProperty(x => x.Version, Guid.NewGuid()), ct);
                await db.CompanyOwnershipTransfers.Where(x => x.FromUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.FromUserId, (string?)null), ct);
                await db.CompanyOwnershipTransfers.Where(x => x.ToUserId == user.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.ToUserId, (string?)null), ct);
                foreach (var recipient in transferRecipients) db.AddNotification(recipient!, "A company ownership offer was cancelled.", "/account/companies");
                await db.CompanyMembers.Where(x => x.UserId == user.Id).ExecuteDeleteAsync(ct);
                await db.VerificationRequests.Where(x => x.UserId == user.Id && x.CompanyId != null)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.UserId, (string?)null).SetProperty(x => x.Version, Guid.NewGuid()), ct);
                await db.VerificationRequests.Where(x => x.UserId == user.Id && x.CompanyId == null).ExecuteDeleteAsync(ct);
                await db.ResumeDocuments.Where(x => x.UserId == user.Id).ExecuteDeleteAsync(ct);
                db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!, Action = "deletion.account_removed",
                    ResourceType = "AccountDeletionRequest", ResourceId = id.ToString(), Detail = input.Reason.Trim(), CreatedAtUtc = DateTime.UtcNow });
                await db.SaveChangesAsync(ct);
                var result = await users.DeleteAsync(user);
                if (!result.Succeeded) return Results.Problem(statusCode: 409, detail: "The account could not be deleted.");
                await transaction.CommitAsync(ct);
                if (journal.IsConfigured && replay is null)
                {
                    try { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await journal.MarkCommittedAsync(id, timeout.Token); }
                    catch (Exception) { loggerFactory.CreateLogger("DeletionJournal").LogWarning("A completed deletion awaits journal reconciliation."); }
                }
                return Results.NoContent();
            }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23503" or "40001" }) { return Results.Conflict(); }
            catch (Npgsql.PostgresException ex) when (ex.SqlState is "23503" or "40001") { return Results.Conflict(); }
        });
    }
}
public sealed record DeletionVersion(Guid Version);
public sealed record DeletionCompletion(Guid Version, string Confirmation, string Reason);
public sealed record DeletionReplayInput(string Confirmation, string Reason);
public sealed record DeletionResponse(Guid Id, string Status, DateTime CreatedAtUtc, Guid Version);
public sealed record AdminDeletionResponse(Guid Id, string UserId, string Status, DateTime CreatedAtUtc, Guid Version);
public sealed record DeletionOwnedCompany(Guid Id, string Name);
public sealed record DeletionReadiness(List<DeletionOwnedCompany> OwnedCompanies, bool IsAdministrator);
public sealed record DeletionImpact(bool HasProfile, int OwnedCompanies, int Memberships, int Applications, int SentEnquiries, int ReceivedEnquiries, int VerificationRequests, int Resumes, int Projects, int Reports, int OwnershipTransfers);
public sealed record DeletionCleanupResponse(Guid RequestId, DateTime CreatedAtUtc, int FilesScheduled, int Pending, int Retried, int UploadsAssociated, int UploadsPending, int UploadsRetried);
