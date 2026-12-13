using BuildLink.Api.Data;
using BuildLink.Api.Media;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class DurableUploadDatabaseTests
{
    [Fact]
    public async Task PersonalPortfolioDeletionRespectsAccountHoldAndLinksQueuedFiles()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => { builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = $"portfolio-hold-{Guid.NewGuid():N}@example.invalid";
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(user, "Example-password-483!")).Succeeded);
        var category = await db.ProfessionalCategories.Select(x => x.Id).FirstAsync();
        var profile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = user.Id, CategoryId = category, FullName = "Example", Slug = Guid.NewGuid().ToString("N"), Headline = "Architect", City = "Mumbai", State = "", Country = "", Biography = "", Version = Guid.NewGuid() };
        var project = new PortfolioProject { Id = Guid.NewGuid(), ProfessionalProfileId = profile.Id, Title = "Example", Description = "Example", Location = "Mumbai", Category = "Architecture", Version = Guid.NewGuid() };
        var media = new PortfolioMedia { Id = Guid.NewGuid(), ProjectId = project.Id, StorageKey = "test/portfolio/" + Guid.NewGuid().ToString("N"), ContentType = "image/png", Caption = "", CreatedAtUtc = DateTime.UtcNow };
        db.ProfessionalProfiles.Add(profile); db.PortfolioProjects.Add(project); db.PortfolioMedia.Add(media);
        db.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = user.Id, Version = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow }); await db.SaveChangesAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Example-password-483!" }); Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); using var signed = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signed!.RootElement.GetProperty("token").GetString());
        using var heldMedia = await client.DeleteAsync($"/api/v1/portfolio-media/{media.Id}"); Assert.Equal(HttpStatusCode.Conflict, heldMedia.StatusCode);
        using var heldProject = await client.DeleteAsync($"/api/v1/portfolio-projects/{project.Id}"); Assert.Equal(HttpStatusCode.Conflict, heldProject.StatusCode);
        db.AccountRetentionHolds.Remove(await db.AccountRetentionHolds.SingleAsync(x => x.UserId == user.Id)); await db.SaveChangesAsync();
        using var removed = await client.DeleteAsync($"/api/v1/portfolio-projects/{project.Id}"); Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.True(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == media.StorageKey && x.OwnerUserId == user.Id));
    }

    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task ResumeUploadCommitsIntentAndCleansUpFailedObjectWrite()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        var storage = new FakeStorage();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); builder.UseSetting("AccountDeletion:EnableLimitedDeletion", "true");
            builder.ConfigureServices(services => { services.RemoveAll<IObjectStorage>(); services.AddSingleton<IObjectStorage>(storage); });
        });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = $"upload-{Guid.NewGuid():N}@example.invalid";
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        const string password = "Example-password-483!";
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var signedCsrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf!.RootElement.GetProperty("token").GetString());
        static MultipartFormDataContent Form()
        {
            var content = new MultipartFormDataContent(); content.Add(new StringContent("Resume"), "name");
            content.Add(new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray()), "file", "resume.pdf"); return content;
        }
        using var goodForm = Form(); using var good = await client.PostAsync("/api/v1/account/resumes", goodForm);
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        using var resumeBody = JsonDocument.Parse(await good.Content.ReadAsStringAsync());
        var resumeId = resumeBody.RootElement.GetProperty("id").GetGuid();
        var successfulKey = Assert.Single(storage.Written);
        Assert.True(await db.ResumeDocuments.AsNoTracking().AnyAsync(x => x.UserId == user.Id && x.StorageKey == successfulKey));
        Assert.False(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == successfulKey));
        db.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = user.Id, Version = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        using var heldRemoval = await client.DeleteAsync($"/api/v1/account/resumes/{resumeId}");
        Assert.Equal(HttpStatusCode.Conflict, heldRemoval.StatusCode);
        Assert.True(await db.ResumeDocuments.AsNoTracking().AnyAsync(x => x.Id == resumeId));
        db.AccountRetentionHolds.Remove(await db.AccountRetentionHolds.SingleAsync(x => x.UserId == user.Id));
        await db.SaveChangesAsync();
        storage.FailPut = true;
        using var badForm = Form(); using var bad = await client.PostAsync("/api/v1/account/resumes", badForm);
        Assert.Equal(HttpStatusCode.InternalServerError, bad.StatusCode);
        var failedKey = storage.Written.Last();
        Assert.True(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == failedKey));
        storage.FailingKey = failedKey;
        await StorageCleanupService.ProcessAbandonedUploadsAsync(db, storage, NullLogger.Instance, CancellationToken.None);
        Assert.Contains(failedKey, storage.Deleted);
        Assert.True(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == failedKey));
        Assert.DoesNotContain(successfulKey, storage.Deleted);

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync("Administrator")) Assert.True((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
        var adminEmail = $"admin-{Guid.NewGuid():N}@example.invalid";
        var admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(admin, password)).Succeeded); Assert.True((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
        var deletion = new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = user.Id, Status = "In Review", Note = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.AccountDeletionRequests.Add(deletion); await db.SaveChangesAsync();
        using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var adminCsrf = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        adminClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", adminCsrf!.RootElement.GetProperty("token").GetString());
        using var adminLogin = await adminClient.PostAsJsonAsync("/api/v1/auth/login", new { email = adminEmail, password }); Assert.Equal(HttpStatusCode.NoContent, adminLogin.StatusCode);
        adminClient.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); using var adminSignedCsrf = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        adminClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", adminSignedCsrf!.RootElement.GetProperty("token").GetString());
        storage.FailPut = false; storage.Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); storage.Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var concurrentForm = Form();
        var uploadTask = client.PostAsync("/api/v1/account/resumes", concurrentForm);
        await storage.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var concurrentKey = storage.Written.Last();
        await StorageCleanupService.ProcessAbandonedUploadsAsync(db, storage, NullLogger.Instance, CancellationToken.None);
        Assert.DoesNotContain(concurrentKey, storage.Deleted);
        using var removed = await adminClient.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{deletion.Id}/complete", new { version = deletion.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.Conflict, removed.StatusCode);
        storage.Release.SetResult();
        using var uploadAfterRemoval = await uploadTask;
        Assert.Equal(HttpStatusCode.OK, uploadAfterRemoval.StatusCode);
        using var retryRemoval = await adminClient.PostAsJsonAsync($"/api/v1/admin/deletion-requests/{deletion.Id}/complete", new { version = deletion.Version, confirmation = "DELETE", reason = "Test" });
        Assert.Equal(HttpStatusCode.NoContent, retryRemoval.StatusCode);
        var linkedIntent = await db.StorageUploadIntents.AsNoTracking().SingleAsync(x => x.StorageKey == failedKey);
        Assert.Equal(deletion.Id, linkedIntent.DeletionRequestId); Assert.Null(linkedIntent.OwnerUserId);
        var receipt = await db.DeletionCleanupReceipts.AsNoTracking().SingleAsync(x => x.RequestId == deletion.Id);
        Assert.Equal(1, receipt.UploadsAssociated); Assert.Equal(2, receipt.FilesScheduled);
        Assert.True(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == concurrentKey && x.DeletionRequestId == deletion.Id));
        using (var receipts = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/admin/deletion-cleanup/page"))
        {
            Assert.NotNull(receipts);
            var item = Assert.Single(receipts.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == deletion.Id);
            Assert.Equal(1, item.GetProperty("uploadsAssociated").GetInt32()); Assert.Equal(1, item.GetProperty("uploadsPending").GetInt32());
        }
        var lateKey = "test/late/" + Guid.NewGuid().ToString("N");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => DurableUpload.BeginAsync(db, lateKey, user.Id, CancellationToken.None));
        Assert.False(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == lateKey));
        storage.FailingKey = null;
        await StorageCleanupService.ProcessAbandonedUploadsAsync(db, storage, NullLogger.Instance, CancellationToken.None);
        Assert.False(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == failedKey));
        using (var receipts = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/admin/deletion-cleanup/page"))
        {
            Assert.NotNull(receipts);
            var item = Assert.Single(receipts.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("requestId").GetGuid() == deletion.Id);
            Assert.Equal(0, item.GetProperty("uploadsPending").GetInt32());
        }
    }

    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task ActiveWritesAreProtectedAndAbandonedWritesAreRetried()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        { builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection); });
        await using var uploadScope = factory.Services.CreateAsyncScope();
        await using var workerScope = factory.Services.CreateAsyncScope();
        var uploadDb = uploadScope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
        var workerDb = workerScope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
        await uploadDb.Database.MigrateAsync();
        var storage = new FakeStorage();
        var ownerId = Guid.NewGuid().ToString();
        uploadDb.Users.Add(new IdentityUser { Id = ownerId, UserName = "upload-owner-" + ownerId });
        await uploadDb.SaveChangesAsync();
        var activeKey = "test/active/" + Guid.NewGuid().ToString("N");
        await using (var upload = await DurableUpload.BeginAsync(uploadDb, activeKey, ownerId, CancellationToken.None))
        {
            await StorageCleanupService.ProcessAbandonedUploadsAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
            Assert.DoesNotContain(activeKey, storage.Deleted);
            Assert.True(await workerDb.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == activeKey));
            upload.Complete(); await uploadDb.SaveChangesAsync();
        }
        await StorageCleanupService.ProcessAbandonedUploadsAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.DoesNotContain(activeKey, storage.Deleted);
        Assert.False(await workerDb.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == activeKey));

        var abandonedKey = "test/abandoned/" + Guid.NewGuid().ToString("N");
        await using (await DurableUpload.BeginAsync(uploadDb, abandonedKey, ownerId, CancellationToken.None)) { }
        uploadDb.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = ownerId, Version = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow });
        await uploadDb.SaveChangesAsync();
        await StorageCleanupService.ProcessAbandonedUploadsAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.DoesNotContain(abandonedKey, storage.Deleted);
        Assert.True(await workerDb.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == abandonedKey));
        uploadDb.AccountRetentionHolds.Remove(await uploadDb.AccountRetentionHolds.SingleAsync(x => x.UserId == ownerId));
        await uploadDb.SaveChangesAsync();
        storage.FailingKey = abandonedKey;
        await StorageCleanupService.ProcessAbandonedUploadsAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.Equal(1, await workerDb.StorageUploadIntents.AsNoTracking().Where(x => x.StorageKey == abandonedKey).Select(x => x.Attempts).SingleAsync());
        storage.FailingKey = null;
        await StorageCleanupService.ProcessAbandonedUploadsAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.False(await workerDb.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.StorageKey == abandonedKey));
        Assert.Equal(2, storage.Deleted.Count(x => x == abandonedKey));

        var verificationId = Guid.NewGuid();
        var evidenceKey = "test/held-evidence/" + Guid.NewGuid().ToString("N");
        var personalKey = "test/held-personal/" + Guid.NewGuid().ToString("N");
        var unrelatedKey = "test/unrelated/" + Guid.NewGuid().ToString("N");
        uploadDb.VerificationRequests.Add(new VerificationRequest { Id = verificationId, UserId = ownerId, Type = "Professional", Status = "Rejected", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid(), RetentionHeld = true });
        uploadDb.StorageDeletions.AddRange(
            new StorageDeletion { Id = Guid.NewGuid(), StorageKey = evidenceKey, VerificationRequestId = verificationId, CreatedAtUtc = DateTime.UnixEpoch },
            new StorageDeletion { Id = Guid.NewGuid(), StorageKey = unrelatedKey, CreatedAtUtc = DateTime.UnixEpoch });
        await uploadDb.SaveChangesAsync();
        await StorageCleanupService.ProcessBatchAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.DoesNotContain(evidenceKey, storage.Deleted);
        Assert.Contains(unrelatedKey, storage.Deleted);
        await uploadDb.VerificationRequests.Where(x => x.Id == verificationId).ExecuteUpdateAsync(set => set.SetProperty(x => x.RetentionHeld, false));
        uploadDb.AccountRetentionHolds.Add(new AccountRetentionHold { UserId = ownerId, Version = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow });
        uploadDb.StorageDeletions.Add(new StorageDeletion { Id = Guid.NewGuid(), StorageKey = personalKey, OwnerUserId = ownerId, CreatedAtUtc = DateTime.UnixEpoch });
        await uploadDb.SaveChangesAsync();
        await StorageCleanupService.ProcessBatchAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.DoesNotContain(evidenceKey, storage.Deleted);
        Assert.DoesNotContain(personalKey, storage.Deleted);
        uploadDb.AccountRetentionHolds.Remove(await uploadDb.AccountRetentionHolds.SingleAsync(x => x.UserId == ownerId));
        await uploadDb.SaveChangesAsync();
        await StorageCleanupService.ProcessBatchAsync(workerDb, storage, NullLogger.Instance, CancellationToken.None);
        Assert.Contains(evidenceKey, storage.Deleted);
        Assert.Contains(personalKey, storage.Deleted);
        Assert.False(await workerDb.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == evidenceKey));
    }

    private sealed class FakeStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public string? FailingKey { get; set; }
        public bool FailPut { get; set; }
        public List<string> Written { get; } = [];
        public TaskCompletionSource? Started { get; set; }
        public TaskCompletionSource? Release { get; set; }
        public List<string> Deleted { get; } = [];
        public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
        {
            Written.Add(key);
            if (FailPut) throw new IOException("Simulated write failure after accepting data");
            if (Started is not null && Release is not null) { Started.TrySetResult(); await Release.Task.WaitAsync(ct); }
        }
        public Task<Stream> GetAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(string key, CancellationToken ct)
        {
            Deleted.Add(key);
            return key == FailingKey ? Task.FromException(new IOException("Simulated failure")) : Task.CompletedTask;
        }
    }
}
