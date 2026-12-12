using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class RealUploadDatabaseTests
{
    [Fact]
    [Trait("Requires", "OptionalRealUploadServices")]
    public async Task ResumeUploadScanEncryptDownloadAndCleanupWhenConfigured()
    {
        var endpoint = Environment.GetEnvironmentVariable("BUILDLINK_TEST_S3_ENDPOINT");
        var scannerPort = Environment.GetEnvironmentVariable("BUILDLINK_TEST_CLAMAV_PORT");
        if (endpoint is null || scannerPort is null) return;
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated database.");
        const string access = "buildlinktest"; const string secret = "local-test-only-secret"; const string password = "Example-password-483!";
        var bucket = "buildlink-test-" + Guid.NewGuid().ToString("N");
        using var s3 = new AmazonS3Client(new BasicAWSCredentials(access, secret), new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        await s3.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        await s3.PutBucketVersioningAsync(new PutBucketVersioningRequest { BucketName = bucket, VersioningConfig = new S3BucketVersioningConfig { Status = VersionStatus.Enabled } });
        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
                builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection);
                builder.UseSetting("MalwareScanner:Host", "127.0.0.1"); builder.UseSetting("MalwareScanner:Port", scannerPort);
                builder.UseSetting("ObjectStorage:Endpoint", endpoint); builder.UseSetting("ObjectStorage:Bucket", bucket);
                builder.UseSetting("ObjectStorage:AccessKey", access); builder.UseSetting("ObjectStorage:SecretKey", secret);
                builder.UseSetting("ObjectStorage:Encryption", "AES256"); builder.UseSetting("ObjectStorage:DeletionMode", "AllVersions");
            });
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
            Assert.Empty(await db.StorageDeletions.AsNoTracking().ToListAsync());
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var email = $"real-upload-{Guid.NewGuid():N}@example.invalid";
            var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
            using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password }); Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); using var signed = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signed!.RootElement.GetProperty("token").GetString());
            var pdf = "%PDF-1.4\n%%EOF"u8.ToArray();
            var signature = "X5O!P%@AP[4\\PZX54(P^)7CC)7}$" + "EICAR-STANDARD-ANTIVIRUS-TEST-FILE!" + "$H+H*";
            var infectedPdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n" + signature + "\n%%EOF");
            using var rejectedForm = new MultipartFormDataContent(); rejectedForm.Add(new StringContent("Test"), "name"); rejectedForm.Add(new ByteArrayContent(infectedPdf), "file", "test.pdf");
            using var rejected = await client.PostAsync("/api/v1/account/resumes", rejectedForm); Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.False(await db.ResumeDocuments.AsNoTracking().AnyAsync(x => x.UserId == user.Id));
            Assert.False(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.OwnerUserId == user.Id));
            using var form = new MultipartFormDataContent(); form.Add(new StringContent("Resume"), "name"); form.Add(new ByteArrayContent(pdf), "file", "resume.pdf");
            using var upload = await client.PostAsync("/api/v1/account/resumes", form); Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
            using var uploaded = JsonDocument.Parse(await upload.Content.ReadAsStringAsync()); var id = uploaded.RootElement.GetProperty("id").GetGuid();
            var stored = await db.ResumeDocuments.AsNoTracking().SingleAsync(x => x.Id == id);
            var metadata = await s3.GetObjectMetadataAsync(bucket, stored.StorageKey); Assert.Equal(ServerSideEncryptionMethod.AES256, metadata.ServerSideEncryptionMethod);
            using var download = await client.GetAsync($"/api/v1/account/resumes/{id}"); Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync());
            using var removal = await client.DeleteAsync($"/api/v1/account/resumes/{id}"); Assert.Equal(HttpStatusCode.NoContent, removal.StatusCode);
            var storage = scope.ServiceProvider.GetRequiredService<IObjectStorage>();
            var unavailableConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["ObjectStorage:Endpoint"] = "http://127.0.0.1:1", ["ObjectStorage:Bucket"] = bucket, ["ObjectStorage:AccessKey"] = access,
                ["ObjectStorage:SecretKey"] = secret, ["ObjectStorage:Encryption"] = "AES256", ["ObjectStorage:DeletionMode"] = "AllVersions"
            }).Build();
            var unavailable = new S3ObjectStorage(unavailableConfig, scope.ServiceProvider.GetRequiredService<IHostEnvironment>());
            await StorageCleanupService.ProcessBatchAsync(db, unavailable, NullLogger.Instance, CancellationToken.None);
            Assert.True(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == stored.StorageKey && x.Attempts > 0));
            await StorageCleanupService.ProcessBatchAsync(db, storage, NullLogger.Instance, CancellationToken.None);
            Assert.False(await db.StorageDeletions.AsNoTracking().AnyAsync(x => x.StorageKey == stored.StorageKey));
            var versions = await s3.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket, Prefix = stored.StorageKey });
            Assert.DoesNotContain(versions.Versions ?? [], x => x.Key == stored.StorageKey);
            Assert.True((await users.DeleteAsync(user)).Succeeded);
        }
        finally
        {
            var versions = await s3.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket });
            foreach (var version in versions.Versions ?? []) await s3.DeleteObjectAsync(new DeleteObjectRequest { BucketName = bucket, Key = version.Key, VersionId = version.VersionId });
            await s3.DeleteBucketAsync(bucket);
        }
    }
}
