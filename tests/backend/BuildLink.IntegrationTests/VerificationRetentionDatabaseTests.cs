using BuildLink.Api.Data;
using BuildLink.Api.Verification;
using BuildLink.Api.Administration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class VerificationRetentionDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task HoldPlacementSerializesWithEvidenceRetention()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => { builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); });
        await using var firstScope = factory.Services.CreateAsyncScope(); await using var secondScope = factory.Services.CreateAsyncScope();
        var db = firstScope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); var workerDb = secondScope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
        await db.Database.MigrateAsync(); var now = DateTime.UtcNow;
        var user = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = "race-" + Guid.NewGuid().ToString("N") };
        var request = new VerificationRequest { Id = Guid.NewGuid(), UserId = user.Id, Type = "Professional", Status = "Rejected", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = now.AddDays(-200), DecidedAtUtc = now.AddDays(-100), Version = Guid.NewGuid() };
        var document = new VerificationDocument { Id = Guid.NewGuid(), VerificationRequestId = request.Id, StorageKey = "race/" + Guid.NewGuid().ToString("N"), ContentType = "image/jpeg", CreatedAtUtc = now.AddDays(-200) };
        db.Users.Add(user); db.VerificationRequests.Add(request); db.VerificationDocuments.Add(document); await db.SaveChangesAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(); await RetentionHoldLock.AcquireAsync(db, CancellationToken.None);
        db.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = user.Id, Version = Guid.NewGuid(), CreatedAtUtc = now }); await db.SaveChangesAsync();
        var retention = VerificationEvidenceRetentionService.ProcessBatchAsync(workerDb, 90, now, CancellationToken.None);
        Assert.NotSame(retention, await Task.WhenAny(retention, Task.Delay(250)));
        await transaction.CommitAsync(); await retention;
        Assert.True(await workerDb.VerificationDocuments.AsNoTracking().AnyAsync(x => x.Id == document.Id));
        Assert.False(await workerDb.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == document.StorageKey));
    }

    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task OnlyExpiredUnheldRejectedOrRevokedEvidenceIsQueued()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => { builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var owner = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = "retention-" + Guid.NewGuid().ToString("N") };
        db.Users.Add(owner);
        var now = DateTime.UtcNow;
        var heldOwner = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = "held-" + Guid.NewGuid().ToString("N") };
        db.Users.Add(heldOwner); db.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = heldOwner.Id, Version = Guid.NewGuid(), CreatedAtUtc = now });
        VerificationRequest NewRequest(string status, int ageDays, bool held = false) => new() { Id = Guid.NewGuid(), UserId = owner.Id,
            Type = "Professional", Status = status, RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = now.AddDays(-200),
            DecidedAtUtc = now.AddDays(-ageDays), RetentionHeld = held, Version = Guid.NewGuid() };
        var expired = NewRequest("Rejected", 100); var held = NewRequest("Revoked", 120, true); var recent = NewRequest("Rejected", 5); var approved = NewRequest("Approved", 120);
        var accountHeld = NewRequest("Rejected", 120); accountHeld.UserId = heldOwner.Id;
        db.VerificationRequests.AddRange(expired, held, recent, approved, accountHeld);
        var keys = new Dictionary<Guid, string>();
        foreach (var item in new[] { expired, held, recent, approved, accountHeld })
        {
            var key = "retention-test/" + item.Id.ToString("N"); keys[item.Id] = key;
            db.VerificationDocuments.Add(new VerificationDocument { Id = Guid.NewGuid(), VerificationRequestId = item.Id, StorageKey = key, ContentType = "image/jpeg", CreatedAtUtc = now.AddDays(-200) });
        }
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await VerificationEvidenceRetentionService.ProcessBatchAsync(db, 90, now, CancellationToken.None);
        Assert.False(await db.VerificationDocuments.AsNoTracking().AnyAsync(x => x.VerificationRequestId == expired.Id));
        Assert.True(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == keys[expired.Id] && x.VerificationRequestId == expired.Id));
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.Action == "verification.evidence_retention_queued" && x.ResourceId == expired.Id.ToString()));
        foreach (var retained in new[] { held, recent, approved, accountHeld }) Assert.True(await db.VerificationDocuments.AsNoTracking().AnyAsync(x => x.VerificationRequestId == retained.Id));
        Assert.NotEqual(expired.Version, (await db.VerificationRequests.AsNoTracking().SingleAsync(x => x.Id == expired.Id)).Version);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => VerificationEvidenceRetentionService.ProcessBatchAsync(db, 0, now, CancellationToken.None));
    }
}
