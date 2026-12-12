using BuildLink.Api.Administration;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class SharedRecordRetentionDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task OnlyExpiredTerminalUnheldRecordsWithKnownFinalDatesAreRemoved()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => { builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var now = DateTime.UtcNow; var unique = Guid.NewGuid().ToString("N");
        var heldUser = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = unique + "@example.invalid" };
        db.Users.Add(heldUser); db.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = heldUser.Id, Version = Guid.NewGuid(), CreatedAtUtc = now });
        var company = new Company { Id = Guid.NewGuid(), Name = "Retention test", Slug = unique, City = "Mumbai", Description = "", Version = Guid.NewGuid() };
        var job = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Test", Slug = unique + "-job", Description = "Test", City = "Mumbai", EmploymentType = "Full-time", WorkArrangement = "On-site", CreatedAtUtc = now.AddDays(-300), Version = Guid.NewGuid() };
        db.Companies.Add(company); db.JobListings.Add(job);
        JobApplication Application(string status, bool held = false) => new() { Id = Guid.NewGuid(), JobId = job.Id, UserId = null, Status = status, CoverLetter = "", CreatedAtUtc = now.AddDays(-300), Version = Guid.NewGuid(), RetentionHeld = held };
        var oldApp = Application("Rejected"); var heldApp = Application("Rejected", true); var recentApp = Application("Withdrawn"); var unknownApp = Application("Hired"); var activeApp = Application("Submitted");
        var accountHeldApp = Application("Rejected"); accountHeldApp.UserId = heldUser.Id;
        db.JobApplications.AddRange(oldApp, heldApp, recentApp, unknownApp, activeApp, accountHeldApp);
        foreach (var entry in new[] { (oldApp, 100), (heldApp, 100), (recentApp, 5), (accountHeldApp, 100) })
            db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = entry.Item1.Id, Status = entry.Item1.Status, ActorUserId = "test", ChangedAtUtc = now.AddDays(-entry.Item2) });
        ProjectEnquiry Enquiry(string status, bool held = false) => new() { Id = Guid.NewGuid(), SenderUserId = null, CompanyId = company.Id, Title = "Test", Description = "Test", Location = "Mumbai", ContactEmail = "", ProjectType = "Test", BudgetRange = "", Timeline = "", Status = status, CreatedAtUtc = now.AddDays(-300), Version = Guid.NewGuid(), RetentionHeld = held };
        var oldEnquiry = Enquiry("Closed"); var heldEnquiry = Enquiry("Closed", true); var unknownEnquiry = Enquiry("Closed"); var activeEnquiry = Enquiry("Submitted");
        var accountHeldEnquiry = Enquiry("Closed"); accountHeldEnquiry.SenderUserId = heldUser.Id;
        db.ProjectEnquiries.AddRange(oldEnquiry, heldEnquiry, unknownEnquiry, activeEnquiry, accountHeldEnquiry);
        foreach (var entry in new[] { oldEnquiry, heldEnquiry, accountHeldEnquiry }) db.EnquiryStatusHistory.Add(new EnquiryStatusHistory { Id = Guid.NewGuid(), EnquiryId = entry.Id, Status = "Closed", ActorUserId = "test", ChangedAtUtc = now.AddDays(-100) });
        AuditLog Audit(int age, bool held = false) => new() { Id = Guid.NewGuid(), ActorUserId = "test", Action = "test", ResourceType = "test", ResourceId = unique, CreatedAtUtc = now.AddDays(-age), RetentionHeld = held };
        var oldAudit = Audit(100); var heldAudit = Audit(100, true); var recentAudit = Audit(5);
        var accountHeldAudit = Audit(100); accountHeldAudit.ActorUserId = heldUser.Id;
        db.AuditLogs.AddRange(oldAudit, heldAudit, recentAudit, accountHeldAudit);
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await SharedRecordRetentionService.ProcessBatchAsync(db, "applications", 90, now, CancellationToken.None);
        await SharedRecordRetentionService.ProcessBatchAsync(db, "enquiries", 90, now, CancellationToken.None);
        await SharedRecordRetentionService.ProcessBatchAsync(db, "audit", 90, now, CancellationToken.None);
        Assert.False(await db.JobApplications.AsNoTracking().AnyAsync(x => x.Id == oldApp.Id));
        Assert.True(await db.JobApplications.AsNoTracking().AnyAsync(x => x.Id == accountHeldApp.Id));
        foreach (var item in new[] { heldApp, recentApp, unknownApp, activeApp }) Assert.True(await db.JobApplications.AsNoTracking().AnyAsync(x => x.Id == item.Id));
        Assert.False(await db.ProjectEnquiries.AsNoTracking().AnyAsync(x => x.Id == oldEnquiry.Id));
        Assert.True(await db.ProjectEnquiries.AsNoTracking().AnyAsync(x => x.Id == accountHeldEnquiry.Id));
        foreach (var item in new[] { heldEnquiry, unknownEnquiry, activeEnquiry }) Assert.True(await db.ProjectEnquiries.AsNoTracking().AnyAsync(x => x.Id == item.Id));
        Assert.False(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Id == oldAudit.Id));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Id == accountHeldAudit.Id));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Id == heldAudit.Id)); Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Id == recentAudit.Id));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "retention.record_removed" && x.ResourceId == oldEnquiry.Id.ToString()));
    }
}
