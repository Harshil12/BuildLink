using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using BuildLink.Api.Administration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class AccountDeletionDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task LimitedDeletionRequiresAdministratorAndRefusesCompanyOwners()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); builder.UseSetting("AccountDeletion:EnableLimitedDeletion", "true");
        });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync("Administrator")) Assert.True((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
        var unique = Guid.NewGuid().ToString("N"); const string password = "Example-password-483!";
        async Task<IdentityUser> CreateUser(string suffix)
        {
            var email = unique + suffix + "@example.invalid";
            var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, password)).Succeeded); return user;
        }
        var admin = await CreateUser("-admin"); var eligible = await CreateUser("-eligible"); var owner = await CreateUser("-owner"); var reporter = await CreateUser("-reporter"); var companyVerifier = await CreateUser("-company-verifier"); var sender = await CreateUser("-sender");
        Assert.True((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
        var company = new Company { Id = Guid.NewGuid(), Name = "Studio", Slug = unique + "-company", City = "Mumbai", Description = "", Version = Guid.NewGuid() };
        db.Companies.Add(company); db.CompanyMembers.Add(new CompanyMember { CompanyId = company.Id, UserId = owner.Id, Role = "Owner" });
        var completedTransfer = new CompanyOwnershipTransfer { Id = Guid.NewGuid(), CompanyId = company.Id, FromUserId = eligible.Id, ToUserId = owner.Id, Status = "Accepted", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var pendingTransfer = new CompanyOwnershipTransfer { Id = Guid.NewGuid(), CompanyId = company.Id, FromUserId = owner.Id, ToUserId = eligible.Id, Status = "Pending", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.CompanyOwnershipTransfers.AddRange(completedTransfer, pendingTransfer);
        var eligibleRequest = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = eligible.Id, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var ownerRequest = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = owner.Id, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var reporterRequest = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = reporter.Id, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var companyVerifierRequest = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = companyVerifier.Id, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.AccountDeletionRequests.AddRange(eligibleRequest, ownerRequest, reporterRequest, companyVerifierRequest);
        var companyVerification = new VerificationRequest { Id = Guid.NewGuid(), UserId = companyVerifier.Id, CompanyId = company.Id, Type = "Company", Status = "Pending", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.VerificationRequests.Add(companyVerification);
        var rejectedVerification = new VerificationRequest { Id = Guid.NewGuid(), UserId = sender.Id, Type = "Professional", Status = "Rejected", RegistrationNumber = "EXAMPLE-123", DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var rejectedDocument = new VerificationDocument { Id = Guid.NewGuid(), VerificationRequestId = rejectedVerification.Id, StorageKey = unique + "/rejected-evidence", ContentType = "image/jpeg", CreatedAtUtc = DateTime.UtcNow };
        db.VerificationRequests.Add(rejectedVerification); db.VerificationDocuments.Add(rejectedDocument);
        db.VerificationDocuments.Add(new VerificationDocument { Id = Guid.NewGuid(), VerificationRequestId = companyVerification.Id, StorageKey = unique + "/company-evidence", ContentType = "image/jpeg", CreatedAtUtc = DateTime.UtcNow });
        db.ContentReports.Add(new ContentReport { Id = Guid.NewGuid(), ReporterUserId = reporter.Id, ResourceType = "Company", ResourceId = company.Id, Reason = "Example", Status = "Open", ResolutionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() });
        var categoryId = await db.ProfessionalCategories.Select(x => x.Id).FirstAsync();
        var profile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = eligible.Id, CategoryId = categoryId, FullName = "Example", Slug = unique + "-profile", Headline = "Designer", City = "Mumbai", State = "Maharashtra", Country = "India", Biography = "", Version = Guid.NewGuid() };
        var project = new PortfolioProject { Id = Guid.NewGuid(), ProfessionalProfileId = profile.Id, Title = "Example", Description = "Work", Location = "Mumbai", Category = "Architecture", Version = Guid.NewGuid() };
        var job = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Example job", Slug = unique + "-job", Description = "Role", City = "Mumbai", EmploymentType = "Full-time", WorkArrangement = "On-site", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var keys = new[] { unique + "/resume", unique + "/photo", unique + "/project", unique + "/verification" };
        db.ProfessionalProfiles.Add(profile); db.PortfolioProjects.Add(project);
        var resume = new ResumeDocument { Id = Guid.NewGuid(), UserId = eligible.Id, StorageKey = keys[0], DisplayName = "resume.pdf", CreatedAtUtc = DateTime.UtcNow };
        db.ResumeDocuments.Add(resume); db.JobListings.Add(job);
        var application = new JobApplication { Id = Guid.NewGuid(), JobId = job.Id, UserId = eligible.Id, Status = "Submitted", CoverLetter = "Private applicant text", ResumeDocumentId = resume.Id, ShareProfileWithEmployer = true, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.JobApplications.Add(application);
        db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application.Id, Status = "Submitted", ActorUserId = eligible.Id, ChangedAtUtc = DateTime.UtcNow });
        var sentEnquiry = new ProjectEnquiry { Id = Guid.NewGuid(), SenderUserId = eligible.Id, CompanyId = company.Id, Title = "Private title", Description = "Private message", Location = "Mumbai", ContactEmail = eligible.Email!, ContactPhone = "+9123456789", PreferredContactMethod = "Phone", ProjectType = "Design", BudgetRange = "", Timeline = "", Status = "Submitted", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var receivedEnquiry = new ProjectEnquiry { Id = Guid.NewGuid(), SenderUserId = sender.Id, ProfessionalProfileId = profile.Id, Title = "Sender project", Description = "Sender's details", Location = "Mumbai", ContactEmail = sender.Email!, ProjectType = "Design", BudgetRange = "", Timeline = "", Status = "Submitted", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.ProjectEnquiries.AddRange(sentEnquiry, receivedEnquiry);
        db.EnquiryStatusHistory.Add(new EnquiryStatusHistory { Id = Guid.NewGuid(), EnquiryId = sentEnquiry.Id, Status = "Submitted", ActorUserId = eligible.Id, ChangedAtUtc = DateTime.UtcNow });
        db.BrandImages.Add(new BrandImage { Id = Guid.NewGuid(), ProfessionalProfileId = profile.Id, Kind = "photo", StorageKey = keys[1], ContentType = "image/jpeg", Version = Guid.NewGuid() });
        db.PortfolioMedia.Add(new PortfolioMedia { Id = Guid.NewGuid(), ProjectId = project.Id, StorageKey = keys[2], ContentType = "image/jpeg", Caption = "", CreatedAtUtc = DateTime.UtcNow });
        var verification = new VerificationRequest { Id = Guid.NewGuid(), UserId = eligible.Id, Type = "Professional", Status = "Pending", RegistrationNumber = "123", DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.VerificationRequests.Add(verification);
        db.VerificationDocuments.Add(new VerificationDocument { Id = Guid.NewGuid(), VerificationRequestId = verification.Id, StorageKey = keys[3], ContentType = "image/jpeg", CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        async Task<HttpClient> Login(IdentityUser user, WebApplicationFactory<Program>? instance = null)
        {
            var client = (instance ?? factory).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
            using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password }); Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); using var signedCsrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf!.RootElement.GetProperty("token").GetString()); return client;
        }
        await using var senderFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => { builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); });
        using var adminClient = await Login(admin); using var ownerClient = await Login(owner); using var eligibleClient = await Login(eligible); using var senderClient = await Login(sender, senderFactory);
        var legacyIntent = new StorageUploadIntent { Id = Guid.NewGuid(), StorageKey = unique + "/legacy", CreatedAtUtc = DateTime.UtcNow };
        db.StorageUploadIntents.Add(legacyIntent); await db.SaveChangesAsync();
        using (var cleanupSummary = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/admin/storage-cleanup"))
        {
            Assert.NotNull(cleanupSummary); Assert.True(cleanupSummary.RootElement.GetProperty("unattributedUploads").GetInt32() >= 1);
        }
        db.StorageUploadIntents.Remove(legacyIntent); await db.SaveChangesAsync();
        using var ownDeletionHistory = await eligibleClient.GetFromJsonAsync<JsonDocument>("/api/v1/account/deletion-requests/page");
        Assert.NotNull(ownDeletionHistory); Assert.Contains(ownDeletionHistory.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == eligibleRequest.Id);
        using var otherDeletionHistory = await senderClient.GetFromJsonAsync<JsonDocument>("/api/v1/account/deletion-requests/page");
        Assert.NotNull(otherDeletionHistory); Assert.DoesNotContain(otherDeletionHistory.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == eligibleRequest.Id);
        var removeEvidence = $"/api/v1/admin/verification-documents/{rejectedDocument.Id}/remove";
        using var deniedEvidenceRemoval = await ownerClient.PostAsJsonAsync(removeEvidence, new { version = rejectedVerification.Version, reason = "Retention" }); Assert.Equal(HttpStatusCode.Forbidden, deniedEvidenceRemoval.StatusCode);
        using var staleEvidenceRemoval = await adminClient.PostAsJsonAsync(removeEvidence, new { version = Guid.NewGuid(), reason = "Retention" }); Assert.Equal(HttpStatusCode.Conflict, staleEvidenceRemoval.StatusCode);
        using var noReasonRemoval = await adminClient.PostAsJsonAsync(removeEvidence, new { version = rejectedVerification.Version, reason = "" }); Assert.Equal(HttpStatusCode.BadRequest, noReasonRemoval.StatusCode);
        using var pendingEvidenceRemoval = await adminClient.PostAsJsonAsync($"/api/v1/admin/verification-documents/{db.VerificationDocuments.Local.First(x => x.VerificationRequestId == companyVerification.Id).Id}/remove", new { version = companyVerification.Version, reason = "Retention" }); Assert.Equal(HttpStatusCode.Conflict, pendingEvidenceRemoval.StatusCode);
        using var evidenceRemoval = await adminClient.PostAsJsonAsync(removeEvidence, new { version = rejectedVerification.Version, reason = "Retention" }); Assert.Equal(HttpStatusCode.OK, evidenceRemoval.StatusCode);
        using var evidenceBody = JsonDocument.Parse(await evidenceRemoval.Content.ReadAsStringAsync()); var redactionVersion = evidenceBody.RootElement.GetProperty("version").GetGuid();
        var redactPath = $"/api/v1/admin/verification-requests/{rejectedVerification.Id}/registration-redaction";
        using var deniedRedaction = await ownerClient.PostAsJsonAsync(redactPath, new { version = redactionVersion, confirmation = "REDACT", reason = "Review" }); Assert.Equal(HttpStatusCode.Forbidden, deniedRedaction.StatusCode);
        using var badRedaction = await adminClient.PostAsJsonAsync(redactPath, new { version = redactionVersion, confirmation = "REDACT", reason = "" }); Assert.Equal(HttpStatusCode.BadRequest, badRedaction.StatusCode);
        using var staleRedaction = await adminClient.PostAsJsonAsync(redactPath, new { version = Guid.NewGuid(), confirmation = "REDACT", reason = "Review" }); Assert.Equal(HttpStatusCode.Conflict, staleRedaction.StatusCode);
        using var holdBeforeRedaction = await adminClient.PostAsJsonAsync($"/api/v1/admin/verification-requests/{rejectedVerification.Id}/retention-hold", new { version = redactionVersion, held = true, reason = "Preserve" }); Assert.Equal(HttpStatusCode.OK, holdBeforeRedaction.StatusCode);
        using var heldBody = JsonDocument.Parse(await holdBeforeRedaction.Content.ReadAsStringAsync()); var heldRedactionVersion = heldBody.RootElement.GetProperty("version").GetGuid();
        using var heldRedaction = await adminClient.PostAsJsonAsync(redactPath, new { version = heldRedactionVersion, confirmation = "REDACT", reason = "Review" }); Assert.Equal(HttpStatusCode.Conflict, heldRedaction.StatusCode);
        using var releaseBeforeRedaction = await adminClient.PostAsJsonAsync($"/api/v1/admin/verification-requests/{rejectedVerification.Id}/retention-hold", new { version = heldRedactionVersion, held = false, reason = "Review complete" }); Assert.Equal(HttpStatusCode.OK, releaseBeforeRedaction.StatusCode);
        using var releasedBody = JsonDocument.Parse(await releaseBeforeRedaction.Content.ReadAsStringAsync()); redactionVersion = releasedBody.RootElement.GetProperty("version").GetGuid();
        using var redaction = await adminClient.PostAsJsonAsync(redactPath, new { version = redactionVersion, confirmation = "REDACT", reason = "Retention review" }); Assert.Equal(HttpStatusCode.OK, redaction.StatusCode);
        Assert.Equal("", (await db.VerificationRequests.AsNoTracking().SingleAsync(x => x.Id == rejectedVerification.Id)).RegistrationNumber);
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "verification.registration_redacted" && x.ResourceId == rejectedVerification.Id.ToString() && x.Detail == "Retention review"));
        Assert.False(await db.VerificationDocuments.AsNoTracking().AnyAsync(x => x.Id == rejectedDocument.Id));
        Assert.True(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == rejectedDocument.StorageKey));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "verification.document_removed" && x.ResourceId == rejectedVerification.Id.ToString() && x.Detail == "Retention"));
        var eligiblePath = $"/api/v1/admin/deletion-requests/{eligibleRequest.Id}/complete";
        var accountHoldPath = $"/api/v1/admin/retention/accounts/{eligible.Id}/hold";
        using var forbiddenAccountHold = await ownerClient.PostAsJsonAsync(accountHoldPath, new { held = true, reason = "Case review" }); Assert.Equal(HttpStatusCode.Forbidden, forbiddenAccountHold.StatusCode);
        using var invalidAccountHold = await adminClient.PostAsJsonAsync(accountHoldPath, new { held = true, reason = "" }); Assert.Equal(HttpStatusCode.BadRequest, invalidAccountHold.StatusCode);
        using var accountHold = await adminClient.PostAsJsonAsync(accountHoldPath, new { held = true, reason = "Case review" }); Assert.Equal(HttpStatusCode.OK, accountHold.StatusCode);
        using var accountHoldBody = JsonDocument.Parse(await accountHold.Content.ReadAsStringAsync()); var accountHoldVersion = accountHoldBody.RootElement.GetProperty("version").GetGuid();
        using var blockedAccount = await adminClient.PostAsJsonAsync(eligiblePath, new { version = eligibleRequest.Version, confirmation = "DELETE", reason = "Test" }); Assert.Equal(HttpStatusCode.Conflict, blockedAccount.StatusCode);
        var accountHeldDocument = await db.VerificationDocuments.AsNoTracking().Where(x => x.VerificationRequestId == verification.Id).Select(x => x.Id).SingleAsync();
        using var blockedDocument = await eligibleClient.DeleteAsync($"/api/v1/verification-documents/{accountHeldDocument}"); Assert.Equal(HttpStatusCode.Conflict, blockedDocument.StatusCode);
        using var staleAccountRelease = await adminClient.PostAsJsonAsync(accountHoldPath, new { held = false, version = Guid.NewGuid(), reason = "Review complete" }); Assert.Equal(HttpStatusCode.Conflict, staleAccountRelease.StatusCode);
        using var releaseAccount = await adminClient.PostAsJsonAsync(accountHoldPath, new { held = false, version = accountHoldVersion, reason = "Review complete" }); Assert.Equal(HttpStatusCode.NoContent, releaseAccount.StatusCode);
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "retention.account_hold_placed" && x.ResourceId == eligible.Id));
        using var denied = await ownerClient.PostAsJsonAsync(eligiblePath, new { version = eligibleRequest.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var blocked = await adminClient.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{ownerRequest.Id}/complete", new { version = ownerRequest.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        using var companyVerificationDeletion = await adminClient.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{companyVerifierRequest.Id}/complete", new { version = companyVerifierRequest.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.NoContent, companyVerificationDeletion.StatusCode);
        var retainedCompanyVerification = await db.VerificationRequests.AsNoTracking().SingleAsync(x => x.Id == companyVerification.Id);
        Assert.Null(retainedCompanyVerification.UserId); Assert.Equal(company.Id, retainedCompanyVerification.CompanyId);
        Assert.True(await db.VerificationDocuments.AsNoTracking().AnyAsync(x => x.VerificationRequestId == companyVerification.Id));
        using var ownerVerification = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/verification-requests/mine/page");
        Assert.NotNull(ownerVerification); Assert.Contains(ownerVerification.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == companyVerification.Id);
        using var ownerEvidence = await ownerClient.GetAsync($"/api/v1/verification-requests/{companyVerification.Id}/documents"); Assert.Equal(HttpStatusCode.OK, ownerEvidence.StatusCode);
        using var strangerEvidence = await senderClient.GetAsync($"/api/v1/verification-requests/{companyVerification.Id}/documents"); Assert.Equal(HttpStatusCode.NotFound, strangerEvidence.StatusCode);
        using var reportDeletion = await adminClient.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{reporterRequest.Id}/complete", new { version = reporterRequest.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.NoContent, reportDeletion.StatusCode);
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.Id == reporter.Id));
        var retainedReport = await db.ContentReports.AsNoTracking().SingleAsync(x => x.ResourceId == company.Id && x.Reason == "Removed on account deletion");
        Assert.Null(retainedReport.ReporterUserId); Assert.Equal("", retainedReport.ResolutionNote);
        using var resolveAnonymized = await adminClient.PostAsJsonAsync($"/api/v1/admin/reports/{retainedReport.Id}/resolve", new { status = "Dismissed", note = "Reviewed", version = retainedReport.Version });
        Assert.Equal(HttpStatusCode.NoContent, resolveAnonymized.StatusCode);
        Assert.False(await db.DeletionCleanupReceipts.AsNoTracking().AnyAsync(x => x.RequestId == ownerRequest.Id));
        using var stale = await adminClient.PostAsJsonAsync(eligiblePath, new { version = Guid.NewGuid(), confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.False(await db.DeletionCleanupReceipts.AsNoTracking().AnyAsync(x => x.RequestId == eligibleRequest.Id));
        var holdPath = $"/api/v1/admin/verification-requests/{verification.Id}/retention-hold";
        using var deniedHold = await ownerClient.PostAsJsonAsync(holdPath, new { version = verification.Version, held = true, reason = "Review" });
        Assert.Equal(HttpStatusCode.Forbidden, deniedHold.StatusCode);
        using var noReasonHold = await adminClient.PostAsJsonAsync(holdPath, new { version = verification.Version, held = true, reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, noReasonHold.StatusCode);
        async Task<HttpResponseMessage> PostWhileRetentionLocked(string path, object input)
        {
            await using var lockScope = factory.Services.CreateAsyncScope();
            var lockDb = lockScope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
            await using var transaction = await lockDb.Database.BeginTransactionAsync();
            await RetentionHoldLock.AcquireAsync(lockDb, CancellationToken.None);
            var pending = adminClient.PostAsJsonAsync(path, input);
            try { Assert.NotSame(pending, await Task.WhenAny(pending, Task.Delay(500))); }
            finally { await transaction.CommitAsync(); }
            return await pending;
        }
        using var placedHold = await PostWhileRetentionLocked(holdPath, new { version = verification.Version, held = true, reason = "Preserve evidence" });
        Assert.Equal(HttpStatusCode.OK, placedHold.StatusCode);
        using var holdBody = JsonDocument.Parse(await placedHold.Content.ReadAsStringAsync()); var holdVersion = holdBody.RootElement.GetProperty("version").GetGuid();
        using var deniedRetentionStatus = await ownerClient.GetAsync("/api/v1/admin/verification-retention"); Assert.Equal(HttpStatusCode.Forbidden, deniedRetentionStatus.StatusCode);
        using var retentionStatus = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/admin/verification-retention");
        Assert.NotNull(retentionStatus); Assert.False(retentionStatus.RootElement.GetProperty("enabled").GetBoolean()); Assert.True(retentionStatus.RootElement.GetProperty("held").GetInt32() >= 1);
        using var heldDeletion = await adminClient.PostAsJsonAsync(eligiblePath, new { version = eligibleRequest.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.Conflict, heldDeletion.StatusCode);
        var verificationDocumentId = await db.VerificationDocuments.AsNoTracking().Where(x => x.VerificationRequestId == verification.Id).Select(x => x.Id).SingleAsync();
        using var heldRemove = await eligibleClient.DeleteAsync($"/api/v1/verification-documents/{verificationDocumentId}"); Assert.Equal(HttpStatusCode.Conflict, heldRemove.StatusCode);
        using var staleHold = await adminClient.PostAsJsonAsync(holdPath, new { version = verification.Version, held = false, reason = "Release" }); Assert.Equal(HttpStatusCode.Conflict, staleHold.StatusCode);
        using var releasedHold = await adminClient.PostAsJsonAsync(holdPath, new { version = holdVersion, held = false, reason = "Review completed" }); Assert.Equal(HttpStatusCode.OK, releasedHold.StatusCode);
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "verification.hold_placed" && x.ResourceId == verification.Id.ToString() && x.Detail == "Preserve evidence"));
        foreach (var heldRecord in new[] { (Kind: "applications", Id: application.Id, Version: application.Version), (Kind: "enquiries", Id: sentEnquiry.Id, Version: sentEnquiry.Version) })
        {
            var path = $"/api/v1/admin/retention/{heldRecord.Kind}/{heldRecord.Id}/hold";
            using var sharedDenied = await ownerClient.PostAsJsonAsync(path, new { version = heldRecord.Version, held = true, reason = "Review" }); Assert.Equal(HttpStatusCode.Forbidden, sharedDenied.StatusCode);
            using var hold = await PostWhileRetentionLocked(path, new { version = heldRecord.Version, held = true, reason = "Preserve shared record" }); Assert.Equal(HttpStatusCode.OK, hold.StatusCode);
            using var body = JsonDocument.Parse(await hold.Content.ReadAsStringAsync()); var sharedVersion = body.RootElement.GetProperty("version").GetGuid();
            using var blockedBySharedHold = await adminClient.PostAsJsonAsync(eligiblePath, new { version = eligibleRequest.Version, confirmation = "DELETE", reason = "Test" }); Assert.Equal(HttpStatusCode.Conflict, blockedBySharedHold.StatusCode);
            using var release = await adminClient.PostAsJsonAsync(path, new { version = sharedVersion, held = false, reason = "Review completed" }); Assert.Equal(HttpStatusCode.OK, release.StatusCode);
        }
        var auditRecord = new AuditLog { Id = Guid.NewGuid(), ActorUserId = admin.Id, Action = "test.audit", ResourceType = "test", ResourceId = unique, CreatedAtUtc = DateTime.UtcNow };
        db.AuditLogs.Add(auditRecord); await db.SaveChangesAsync();
        var auditHoldPath = $"/api/v1/admin/retention/audit/{auditRecord.Id}/hold";
        using var auditHold = await adminClient.PostAsJsonAsync(auditHoldPath, new { version = auditRecord.Version, held = true, reason = "Preserve audit" }); Assert.Equal(HttpStatusCode.OK, auditHold.StatusCode);
        using var auditList = await adminClient.GetFromJsonAsync<JsonDocument>($"/api/v1/admin/retention/audit/page?id={auditRecord.Id}"); Assert.NotNull(auditList);
        Assert.True(Assert.Single(auditList.RootElement.GetProperty("items").EnumerateArray()).GetProperty("retentionHeld").GetBoolean());
        using var deniedSharedSettings = await ownerClient.GetAsync("/api/v1/admin/retention/settings"); Assert.Equal(HttpStatusCode.Forbidden, deniedSharedSettings.StatusCode);
        using var sharedSettings = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/admin/retention/settings"); Assert.NotNull(sharedSettings);
        Assert.All(sharedSettings.RootElement.EnumerateArray(), item => Assert.False(item.GetProperty("enabled").GetBoolean()));
        using var deleted = await adminClient.PostAsJsonAsync(eligiblePath, new { version = eligibleRequest.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.Id == eligible.Id));
        Assert.True(await db.Users.AsNoTracking().AnyAsync(x => x.Id == owner.Id));
        var retainedCompleted = await db.CompanyOwnershipTransfers.AsNoTracking().SingleAsync(x => x.Id == completedTransfer.Id);
        Assert.Null(retainedCompleted.FromUserId); Assert.Equal(owner.Id, retainedCompleted.ToUserId); Assert.Equal("Accepted", retainedCompleted.Status);
        var retainedPending = await db.CompanyOwnershipTransfers.AsNoTracking().SingleAsync(x => x.Id == pendingTransfer.Id);
        Assert.Equal(owner.Id, retainedPending.FromUserId); Assert.Null(retainedPending.ToUserId); Assert.Equal("Cancelled", retainedPending.Status);
        Assert.True(await db.Notifications.AsNoTracking().AnyAsync(x => x.UserId == owner.Id && x.Message == "A company ownership offer was cancelled."));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "deletion.account_removed" && x.ResourceId == eligibleRequest.Id.ToString()));
        Assert.False(await db.ProfessionalProfiles.IgnoreQueryFilters().AsNoTracking().AnyAsync(x => x.Id == profile.Id));
        Assert.False(await db.PortfolioProjects.AsNoTracking().AnyAsync(x => x.Id == project.Id));
        var retainedApplication = await db.JobApplications.AsNoTracking().SingleAsync(x => x.Id == application.Id);
        Assert.Null(retainedApplication.UserId); Assert.Null(retainedApplication.ResumeDocumentId); Assert.Equal("", retainedApplication.CoverLetter); Assert.False(retainedApplication.ShareProfileWithEmployer);
        Assert.True(await db.ApplicationStatusHistory.AsNoTracking().AnyAsync(x => x.ApplicationId == application.Id && x.ActorUserId == "deleted-account"));
        using var employerPage = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/companies/{company.Id}/jobs/{job.Id}/applications/page");
        Assert.NotNull(employerPage);
        var employerItem = Assert.Single(employerPage.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == application.Id);
        Assert.True(employerItem.GetProperty("isAnonymized").GetBoolean()); Assert.Equal("Deleted account", employerItem.GetProperty("fullName").GetString());
        using var advanceRemoved = await ownerClient.PostAsJsonAsync($"/api/v1/companies/{company.Id}/jobs/{job.Id}/applications/{application.Id}/status", new { status = "Under Review", version = retainedApplication.Version });
        Assert.Equal(HttpStatusCode.Conflict, advanceRemoved.StatusCode);
        var retainedSent = await db.ProjectEnquiries.AsNoTracking().SingleAsync(x => x.Id == sentEnquiry.Id);
        Assert.Null(retainedSent.SenderUserId); Assert.Equal("", retainedSent.ContactEmail); Assert.Null(retainedSent.ContactPhone); Assert.Equal("", retainedSent.Description); Assert.Equal("Closed", retainedSent.Status);
        var retainedReceived = await db.ProjectEnquiries.AsNoTracking().SingleAsync(x => x.Id == receivedEnquiry.Id);
        Assert.True(retainedReceived.RecipientRemoved); Assert.Null(retainedReceived.ProfessionalProfileId); Assert.Equal("Sender's details", retainedReceived.Description); Assert.Equal("Closed", retainedReceived.Status);
        Assert.True(await db.EnquiryStatusHistory.AsNoTracking().AnyAsync(x => x.EnquiryId == sentEnquiry.Id && x.Status == "Closed"));
        Assert.True(await db.Notifications.AsNoTracking().AnyAsync(x => x.UserId == owner.Id && x.Message == "An applicant account was removed."));
        Assert.True(await db.Notifications.AsNoTracking().AnyAsync(x => x.UserId == owner.Id && x.Message == "A project enquiry was closed after an account was removed."));
        Assert.True(await db.Notifications.AsNoTracking().AnyAsync(x => x.UserId == sender.Id && x.Message == "A project enquiry was closed after an account was removed."));
        using var sentAfterRemoval = await senderClient.GetFromJsonAsync<JsonDocument>("/api/v1/enquiries/sent/page");
        Assert.NotNull(sentAfterRemoval);
        Assert.Contains(sentAfterRemoval.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == receivedEnquiry.Id && x.GetProperty("recipientRemoved").GetBoolean());
        using var receivedAfterRemoval = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/enquiries/received/page");
        Assert.NotNull(receivedAfterRemoval);
        Assert.Contains(receivedAfterRemoval.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == sentEnquiry.Id && x.GetProperty("senderRemoved").GetBoolean());
        Assert.False(await db.VerificationRequests.AsNoTracking().AnyAsync(x => x.Id == verification.Id));
        Assert.Equal(4, await db.StorageDeletions.AsNoTracking().CountAsync(x => keys.Contains(x.StorageKey)));
        Assert.Equal(4, await db.StorageDeletions.AsNoTracking().CountAsync(x => x.DeletionRequestId == eligibleRequest.Id));
        using var deletedSession = await eligibleClient.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, deletedSession.StatusCode);
        using var deniedCleanup = await ownerClient.GetAsync("/api/v1/admin/storage-cleanup");
        Assert.Equal(HttpStatusCode.Forbidden, deniedCleanup.StatusCode);
        using var cleanupResponse = await adminClient.GetAsync("/api/v1/admin/storage-cleanup");
        Assert.Equal(HttpStatusCode.OK, cleanupResponse.StatusCode);
        using var cleanupStatus = JsonDocument.Parse(await cleanupResponse.Content.ReadAsStringAsync());
        Assert.True(cleanupStatus.RootElement.GetProperty("pending").GetInt32() >= 4);
        Assert.False(cleanupStatus.RootElement.TryGetProperty("storageKey", out _));
        using var deniedReceipts = await ownerClient.GetAsync("/api/v1/admin/deletion-cleanup/page");
        Assert.Equal(HttpStatusCode.Forbidden, deniedReceipts.StatusCode);
        async Task<JsonDocument> Receipts()
        {
            var response = await adminClient.GetAsync("/api/v1/admin/deletion-cleanup/page");
            response.EnsureSuccessStatusCode();
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        }
        using (var receipts = await Receipts())
        {
            var receipt = Assert.Single(receipts.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == eligibleRequest.Id);
            Assert.Equal(4, receipt.GetProperty("filesScheduled").GetInt32());
            Assert.Equal(4, receipt.GetProperty("pending").GetInt32());
            Assert.False(receipt.TryGetProperty("storageKey", out _));
        }
        await db.StorageDeletions.Where(x => x.DeletionRequestId == eligibleRequest.Id && x.StorageKey != keys[0]).ExecuteDeleteAsync();
        await db.StorageDeletions.Where(x => x.DeletionRequestId == eligibleRequest.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.Attempts, 1));
        using (var receipts = await Receipts())
        {
            var receipt = Assert.Single(receipts.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == eligibleRequest.Id);
            Assert.Equal(1, receipt.GetProperty("pending").GetInt32()); Assert.Equal(1, receipt.GetProperty("retried").GetInt32());
        }
        await db.StorageDeletions.Where(x => x.DeletionRequestId == eligibleRequest.Id).ExecuteDeleteAsync();
        using (var receipts = await Receipts())
        {
            var receipt = Assert.Single(receipts.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == eligibleRequest.Id);
            Assert.Equal(0, receipt.GetProperty("pending").GetInt32());
        }

        var successKey = unique + "/cleanup-success"; var retryKey = unique + "/cleanup-retry";
        var created = new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        db.StorageDeletions.AddRange(new StorageDeletion { Id = Guid.NewGuid(), StorageKey = successKey, CreatedAtUtc = created },
            new StorageDeletion { Id = Guid.NewGuid(), StorageKey = retryKey, CreatedAtUtc = created });
        await db.SaveChangesAsync();
        var storage = new TestStorage { FailingKey = retryKey };
        await StorageCleanupService.ProcessBatchAsync(db, storage, NullLogger.Instance, CancellationToken.None);
        Assert.False(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == successKey));
        Assert.Equal(1, await db.StorageDeletions.AsNoTracking().Where(x => x.StorageKey == retryKey).Select(x => x.Attempts).SingleAsync());
        storage.FailingKey = null;
        await StorageCleanupService.ProcessBatchAsync(db, storage, NullLogger.Instance, CancellationToken.None);
        Assert.False(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == retryKey));
        Assert.Equal(2, storage.DeletedKeys.Count(x => x == retryKey));
    }

    private sealed class TestStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public string? FailingKey { get; set; }
        public List<string> DeletedKeys { get; } = [];
        public Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) => throw new NotSupportedException();
        public Task<Stream> GetAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(string key, CancellationToken ct)
        {
            DeletedKeys.Add(key);
            return key == FailingKey ? Task.FromException(new IOException("Simulated failure")) : Task.CompletedTask;
        }
    }
}
