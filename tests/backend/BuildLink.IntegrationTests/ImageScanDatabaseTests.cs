using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildLink.Api.Data;
using BuildLink.Api.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class ImageScanDatabaseTests
{
    private sealed class Scanner : IFileScanner
    {
        public bool IsConfigured => true;
        public ScanResult Result { get; set; } = ScanResult.Infected;
        public Task<ScanResult> ScanAsync(ReadOnlyMemory<byte> bytes, CancellationToken ct) => Task.FromResult(Result);
    }
    private sealed class Storage : IObjectStorage
    {
        public bool IsConfigured => true;
        public int Writes { get; private set; }
        public Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) { Writes++; return Task.CompletedTask; }
        public Task<Stream> GetAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task InfectedOrUnavailableScannerPreventsEveryImageUploadBeforeStorage()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set an isolated database.");
        var scanner = new Scanner(); var storage = new Storage();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection);
            builder.ConfigureServices(services => { services.RemoveAll<IFileScanner>(); services.AddSingleton<IFileScanner>(scanner); services.RemoveAll<IObjectStorage>(); services.AddSingleton<IObjectStorage>(storage); });
        });
        await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(); var email = $"image-scan-{Guid.NewGuid():N}@example.invalid";
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(user, "Example-password-483!")).Succeeded);
        var category = await db.ProfessionalCategories.Select(x => x.Id).FirstAsync();
        var profile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = user.Id, CategoryId = category, FullName = "Example", Slug = Guid.NewGuid().ToString("N"), Headline = "Architect", City = "Mumbai", State = "Maharashtra", Country = "India", Biography = "", Version = Guid.NewGuid() };
        var project = new PortfolioProject { Id = Guid.NewGuid(), ProfessionalProfileId = profile.Id, Title = "Example", Description = "Example", Location = "Mumbai", Category = "Architecture", Version = Guid.NewGuid() };
        var request = new VerificationRequest { Id = Guid.NewGuid(), UserId = user.Id, Type = "Professional", Status = "Pending", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.ProfessionalProfiles.Add(profile); db.PortfolioProjects.Add(project); db.VerificationRequests.Add(request); await db.SaveChangesAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Example-password-483!" }); Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); using var signed = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signed!.RootElement.GetProperty("token").GetString());
        var paths = new[] { $"/api/v1/brand-images/professionals/{profile.Id}/photo", $"/api/v1/portfolio-projects/{project.Id}/media", $"/api/v1/verification-requests/{request.Id}/documents" };
        foreach (var result in new[] { ScanResult.Infected, ScanResult.Unavailable })
        {
            scanner.Result = result;
            foreach (var path in paths)
            {
                using var form = new MultipartFormDataContent(); form.Add(new ByteArrayContent(new byte[] { 1, 2, 3, 4 }), "file", "image.png");
                using var response = await client.PostAsync(path, form);
                Assert.Equal(result == ScanResult.Infected ? HttpStatusCode.BadRequest : HttpStatusCode.ServiceUnavailable, response.StatusCode);
            }
        }
        Assert.Equal(0, storage.Writes);
        Assert.False(await db.StorageUploadIntents.AsNoTracking().AnyAsync(x => x.OwnerUserId == user.Id));

        scanner.Result = ScanResult.Clean;
        using var bitmap = new SKBitmap(2, 2);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        foreach (var path in paths)
        {
            using var form = new MultipartFormDataContent(); form.Add(new ByteArrayContent(encoded.ToArray()), "file", "image.png");
            using var response = await client.PostAsync(path, form);
            Assert.Equal(path.Contains("/brand-images/", StringComparison.Ordinal) ? HttpStatusCode.NoContent : HttpStatusCode.OK, response.StatusCode);
        }
        Assert.Equal(3, storage.Writes);
    }
}
