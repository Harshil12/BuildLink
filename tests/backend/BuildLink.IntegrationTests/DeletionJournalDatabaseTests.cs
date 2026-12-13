using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildLink.Api.Data;
using BuildLink.Api.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class DeletionJournalDatabaseTests
{
    [Fact]
    [Trait("Requires", "OptionalIndependentJournal")]
    public async Task CommittedDeletionCanBePreparedAndReplayedOnAnIsolatedRestore()
    {
        var journalConnection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_JOURNAL_DATABASE");
        if (journalConnection is null) return;
        var primary = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated application database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", primary);
            builder.UseSetting("AccountDeletion:EnableLimitedDeletion", "true"); builder.UseSetting("DeletionJournal:Required", "true");
            builder.UseSetting("DeletionJournal:ConnectionString", journalConnection); builder.UseSetting("DeletionJournal:EnableReplay", "true");
            builder.UseSetting("DeletionJournal:SigningKey", Convert.ToBase64String(Enumerable.Repeat((byte)42, 32).ToArray()));
            builder.ConfigureTestServices(services => { services.RemoveAll<IDataProtectionProvider>(); services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()); });
        });
        await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var journal = scope.ServiceProvider.GetRequiredService<IDeletionJournal>(); Assert.True(journal.IsConfigured);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(); var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync("Administrator")) Assert.True((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
        const string password = "Example-password-483!"; var suffix = Guid.NewGuid().ToString("N");
        var admin = new IdentityUser { UserName = suffix + "-admin@example.invalid", Email = suffix + "-admin@example.invalid", EmailConfirmed = true };
        var subject = new IdentityUser { UserName = suffix + "-subject@example.invalid", Email = suffix + "-subject@example.invalid", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(admin, password)).Succeeded); Assert.True((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
        Assert.True((await users.CreateAsync(subject, password)).Succeeded); var userId = subject.Id;
        var uncommittedId = Guid.NewGuid();
        await journal.PrepareAsync(uncommittedId, userId, new[] { "resumes/" + Guid.NewGuid().ToString("N") }, CancellationToken.None);
        await DeletionJournalReconciliationService.ReconcileOnceAsync(db, journal, CancellationToken.None);
        Assert.Null(await journal.FindCommittedAsync(uncommittedId, CancellationToken.None));
        var request = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = userId, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var originalKey = "resumes/" + Guid.NewGuid().ToString("N");
        db.AccountDeletionRequests.Add(request); db.ResumeDocuments.Add(new ResumeDocument { Id = Guid.NewGuid(), UserId = userId, StorageKey = originalKey, DisplayName = "resume.pdf", CreatedAtUtc = DateTime.UtcNow }); await db.SaveChangesAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = admin.Email, password }); Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); using var signedCsrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf!.RootElement.GetProperty("token").GetString());
        using var pendingReplay = await client.PostAsJsonAsync($"/api/v1/admin/deletion-journal/{uncommittedId}/prepare-replay", new { confirmation = "RESTORE", reason = "Restore test" }); Assert.Equal(HttpStatusCode.NotFound, pendingReplay.StatusCode);
        using var preparedPage = await client.GetFromJsonAsync<JsonDocument>("/api/v1/admin/deletion-journal/prepared/page"); Assert.NotNull(preparedPage);
        var pendingEntry = Assert.Single(preparedPage.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == uncommittedId);
        Assert.False(pendingEntry.TryGetProperty("userId", out _)); Assert.False(pendingEntry.TryGetProperty("storageKeys", out _));
        using var invalidPage = await client.GetAsync("/api/v1/admin/deletion-journal/prepared/page?page=0"); Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
        using var completed = await client.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{request.Id}/complete", new { version = request.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        var committed = await journal.FindCommittedAsync(request.Id, CancellationToken.None); Assert.NotNull(committed); Assert.Equal(userId, committed.UserId); Assert.Contains(originalKey, committed.StorageKeys);
        using var page = await client.GetFromJsonAsync<JsonDocument>("/api/v1/admin/deletion-journal/committed/page"); Assert.NotNull(page);
        var listed = Assert.Single(page.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == request.Id);
        Assert.False(listed.TryGetProperty("userId", out _)); Assert.False(listed.TryGetProperty("storageKeys", out _));

        // Simulate a restored pre-deletion snapshot in this dedicated test database only.
        await db.StorageDeletions.Where(x => x.DeletionRequestId == request.Id).ExecuteDeleteAsync();
        await db.DeletionCleanupReceipts.Where(x => x.RequestId == request.Id).ExecuteDeleteAsync(); db.ChangeTracker.Clear();
        var restored = new IdentityUser { Id = userId, UserName = subject.UserName, Email = subject.Email, EmailConfirmed = true };
        db.Users.Add(restored); var restoredKey = "resumes/" + Guid.NewGuid().ToString("N");
        db.ResumeDocuments.Add(new ResumeDocument { Id = Guid.NewGuid(), UserId = userId, StorageKey = restoredKey, DisplayName = "old.pdf", CreatedAtUtc = DateTime.UtcNow });
        var held = new VerificationRequest { Id = Guid.NewGuid(), UserId = userId, Type = "Identity", Status = "Pending", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, RetentionHeld = true, Version = Guid.NewGuid() };
        db.VerificationRequests.Add(held); await db.SaveChangesAsync();
        using var prepared = await client.PostAsJsonAsync($"/api/v1/admin/deletion-journal/{request.Id}/prepare-replay", new { confirmation = "RESTORE", reason = "Restore test" }); Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
        using var preparedBody = JsonDocument.Parse(await prepared.Content.ReadAsStringAsync()); var version = preparedBody.RootElement.GetProperty("version").GetGuid();
        Assert.True(await db.Users.AsNoTracking().AnyAsync(x => x.Id == userId));
        using var blocked = await client.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{request.Id}/complete", new { version, confirmation = "DELETE", reason = "Restore test" }); Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        using var release = await client.PostAsJsonAsync($"/api/v1/admin/verification-requests/{held.Id}/retention-hold", new { version = held.Version, held = false, reason = "Hold reviewed" }); Assert.Equal(HttpStatusCode.OK, release.StatusCode);
        using var replayed = await client.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{request.Id}/complete", new { version, confirmation = "DELETE", reason = "Restore test" }); Assert.Equal(HttpStatusCode.NoContent, replayed.StatusCode);
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.Id == userId));
        Assert.Equal(2, await db.StorageDeletions.AsNoTracking().CountAsync(x => x.DeletionRequestId == request.Id && (x.StorageKey == originalKey || x.StorageKey == restoredKey)));
        await using var connection = new NpgsqlConnection(journalConnection); await connection.OpenAsync();
        await using var tamper = new NpgsqlCommand("UPDATE buildlink_deletion_journal_v2 SET storage_keys=ARRAY['tampered'] WHERE request_id=@id", connection);
        tamper.Parameters.AddWithValue("id", request.Id); await tamper.ExecuteNonQueryAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => journal.FindCommittedAsync(request.Id, CancellationToken.None));
        await using var tamperPrepared = new NpgsqlCommand("UPDATE buildlink_deletion_journal_v2 SET storage_keys=ARRAY['tampered'] WHERE request_id=@id", connection);
        tamperPrepared.Parameters.AddWithValue("id", uncommittedId); await tamperPrepared.ExecuteNonQueryAsync();
        using var unavailablePage = await client.GetAsync("/api/v1/admin/deletion-journal/prepared/page"); Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailablePage.StatusCode);
        await using var removePrepared = new NpgsqlCommand("DELETE FROM buildlink_deletion_journal_v2 WHERE request_id=@id", connection);
        removePrepared.Parameters.AddWithValue("id", uncommittedId); await removePrepared.ExecuteNonQueryAsync();
        await using var removeTampered = new NpgsqlCommand("DELETE FROM buildlink_deletion_journal_v2 WHERE request_id=@id", connection);
        removeTampered.Parameters.AddWithValue("id", request.Id); await removeTampered.ExecuteNonQueryAsync();
    }
}
