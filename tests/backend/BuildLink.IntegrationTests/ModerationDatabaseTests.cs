using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildLink.Api.Data;
using BuildLink.Api.Administration;
using BuildLink.Api.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class ModerationDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task AdministratorCanSearchContentWhileAnonymousUsersCannot()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection);
            builder.ConfigureServices(services => { services.RemoveAll<IObjectStorage>(); services.AddScoped<IObjectStorage, ModerationStorage>(); });
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var denied = await client.GetAsync("/api/v1/admin/moderation?kind=companies");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var deniedReports = await client.GetAsync("/api/v1/admin/reports/page");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedReports.StatusCode);
        using var deniedVerification = await client.GetAsync("/api/v1/admin/verification-requests/queue/page?status=Pending");
        using var deniedDeletion = await client.GetAsync("/api/v1/admin/deletion-requests/page");
        using var deniedMine = await client.GetAsync("/api/v1/verification-requests/mine/page");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedVerification.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deniedDeletion.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deniedMine.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
        await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync("Administrator")) Assert.True((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
        var unique = Guid.NewGuid().ToString("N");
        var user = new IdentityUser { UserName = unique + "@example.invalid", Email = unique + "@example.invalid", EmailConfirmed = true };
        const string password = "Example-password-483!";
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, "Administrator")).Succeeded);
        var company = new Company { Id = Guid.NewGuid(), Name = "Moderation " + unique, Slug = unique + "-company", City = "Mumbai", Description = "Example moderation content", IsPublished = true, Version = Guid.NewGuid() };
        var imageId = Guid.NewGuid();
        db.Companies.Add(company);
        db.BrandImages.Add(new BrandImage { Id = imageId, CompanyId = company.Id, Kind = "logo", StorageKey = "test/" + unique, ContentType = "image/png", Version = Guid.NewGuid() });
        await db.SaveChangesAsync();
        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password });
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var signedCsrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf!.RootElement.GetProperty("token").GetString());
        using var response = await client.GetAsync("/api/v1/admin/moderation?kind=companies&q=" + unique);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {body}");
        using var result = JsonDocument.Parse(body);
        Assert.Contains(result.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == company.Id);
        var detailPath = $"/api/v1/admin/moderation/companies/{company.Id}";
        foreach (var legacy in new[] { $"/api/v1/admin/professionals/{company.Id}/unpublish", $"/api/v1/admin/professionals/{company.Id}/restore", $"/api/v1/admin/companies/{company.Id}/unpublish", $"/api/v1/admin/companies/{company.Id}/restore", $"/api/v1/admin/content/jobs/{company.Id}/unpublish", $"/api/v1/admin/content/portfolio/{company.Id}/restore" })
        {
            using var retired = await client.PostAsync(legacy, null); Assert.Equal(HttpStatusCode.Gone, retired.StatusCode);
        }
        using var detail = await client.GetFromJsonAsync<JsonDocument>(detailPath);
        Assert.NotNull(detail); Assert.Equal("Example moderation content", detail.RootElement.GetProperty("description").GetString());
        var decision = new { action = "unpublish", reason = "Inappropriate content", version = company.Version };
        using var ordinary = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var ordinaryUser = new IdentityUser { UserName = unique + "-ordinary@example.invalid", Email = unique + "-ordinary@example.invalid", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(ordinaryUser, password)).Succeeded);
        using var ordinaryCsrf = await ordinary.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        ordinary.DefaultRequestHeaders.Add("X-CSRF-TOKEN", ordinaryCsrf!.RootElement.GetProperty("token").GetString());
        using var ordinaryLogin = await ordinary.PostAsJsonAsync("/api/v1/auth/login", new { email = ordinaryUser.Email, password });
        Assert.Equal(HttpStatusCode.NoContent, ordinaryLogin.StatusCode);
        using var ordinaryDetail = await ordinary.GetAsync(detailPath); Assert.Equal(HttpStatusCode.Forbidden, ordinaryDetail.StatusCode);
        using var ordinaryMedia = await ordinary.GetAsync(detailPath + "/media/" + imageId); Assert.Equal(HttpStatusCode.Forbidden, ordinaryMedia.StatusCode);
        using var ordinaryDecision = await ordinary.PostAsJsonAsync(detailPath + "/decision", decision); Assert.Equal(HttpStatusCode.Forbidden, ordinaryDecision.StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var missingCsrf = await client.PostAsJsonAsync(detailPath + "/decision", decision); Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf.RootElement.GetProperty("token").GetString());
        using var missingReason = await client.PostAsJsonAsync(detailPath + "/decision", new { action = "unpublish", reason = " ", version = company.Version });
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
        using var decisionResponse = await client.PostAsJsonAsync(detailPath + "/decision", decision); Assert.Equal(HttpStatusCode.NoContent, decisionResponse.StatusCode);
        using var mediaList = await client.GetFromJsonAsync<JsonDocument>(detailPath + "/media");
        Assert.NotNull(mediaList); Assert.Contains(mediaList.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == imageId && !x.TryGetProperty("storageKey", out _));
        using var media = await client.GetAsync(detailPath + "/media/" + imageId);
        Assert.Equal(HttpStatusCode.OK, media.StatusCode); Assert.Equal("image/png", media.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", media.Headers.CacheControl?.ToString());
        using var wrongParent = await client.GetAsync($"/api/v1/admin/moderation/companies/{Guid.NewGuid()}/media/{imageId}");
        Assert.Equal(HttpStatusCode.NotFound, wrongParent.StatusCode);
        using var suppressedPublicCompany = await ordinary.GetAsync($"/api/v1/companies/{company.Id}"); Assert.Equal(HttpStatusCode.NotFound, suppressedPublicCompany.StatusCode);
        using var staleDecision = await client.PostAsJsonAsync(detailPath + "/decision", decision); Assert.Equal(HttpStatusCode.Conflict, staleDecision.StatusCode);
        var suppressedCompany = await db.Companies.AsNoTracking().SingleAsync(x => x.Id == company.Id);
        Assert.True(suppressedCompany.IsSuppressed); Assert.False(suppressedCompany.IsPublished);
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(x => x.ResourceId == company.Id.ToString() && x.Action == "moderation.unpublish" && x.Detail == "Inappropriate content"));
        using var restore = await client.PostAsJsonAsync(detailPath + "/decision", new { action = "restore", reason = "Reviewed", version = suppressedCompany.Version });
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        var restoredCompany = await db.Companies.AsNoTracking().SingleAsync(x => x.Id == company.Id);
        Assert.False(restoredCompany.IsSuppressed); Assert.False(restoredCompany.IsPublished);
        using var restoredPublicCompany = await ordinary.GetAsync($"/api/v1/companies/{company.Id}"); Assert.Equal(HttpStatusCode.NotFound, restoredPublicCompany.StatusCode);
        var profile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = ordinaryUser.Id, CategoryId = await db.ProfessionalCategories.Select(x => x.Id).FirstAsync(), FullName = "Profile " + unique, Slug = unique + "-profile", Headline = "Architect", City = "Mumbai", State = "", Country = "", Biography = "Profile details", IsPublished = true, Version = Guid.NewGuid() };
        var job = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Job " + unique, Slug = unique + "-job", Description = "Job details", City = "Mumbai", EmploymentType = "Full-time", WorkArrangement = "On-site", IsPublished = true, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var project = new PortfolioProject { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Project " + unique, Description = "Project details", Location = "Mumbai", Category = "Architecture", IsPublished = true, Version = Guid.NewGuid() };
        var profileImageId = Guid.NewGuid(); var projectImageId = Guid.NewGuid();
        db.ProfessionalProfiles.Add(profile); db.JobListings.Add(job); db.PortfolioProjects.Add(project);
        db.BrandImages.Add(new BrandImage { Id = profileImageId, ProfessionalProfileId = profile.Id, Kind = "photo", StorageKey = "test/profile/" + unique, ContentType = "image/jpeg", Version = Guid.NewGuid() });
        db.PortfolioMedia.Add(new PortfolioMedia { Id = projectImageId, ProjectId = project.Id, StorageKey = "test/project/" + unique, ContentType = "image/png", Caption = "Example", CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        foreach (var item in new[] { (Kind: "professionals", profile.Id, profile.Version), (Kind: "jobs", job.Id, job.Version), (Kind: "portfolio", project.Id, project.Version) })
        {
            using var itemSearch = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/admin/moderation?kind={item.Kind}&q={unique}");
            Assert.NotNull(itemSearch); Assert.Contains(itemSearch.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == item.Id);
            using var itemDetail = await client.GetAsync($"/api/v1/admin/moderation/{item.Kind}/{item.Id}"); Assert.Equal(HttpStatusCode.OK, itemDetail.StatusCode);
            using var itemDecision = await client.PostAsJsonAsync($"/api/v1/admin/moderation/{item.Kind}/{item.Id}/decision", new { action = "unpublish", reason = "Reviewed", version = item.Version });
            Assert.Equal(HttpStatusCode.NoContent, itemDecision.StatusCode);
        }
        Assert.True(await db.ProfessionalProfiles.IgnoreQueryFilters().AsNoTracking().AnyAsync(x => x.Id == profile.Id && x.IsSuppressed && !x.IsPublished));
        Assert.True(await db.JobListings.AsNoTracking().AnyAsync(x => x.Id == job.Id && x.IsSuppressed && !x.IsPublished));
        Assert.True(await db.PortfolioProjects.AsNoTracking().AnyAsync(x => x.Id == project.Id && x.IsSuppressed && !x.IsPublished));
        using var hiddenProfessional = await ordinary.GetAsync($"/api/v1/professionals/{profile.Id}"); Assert.Equal(HttpStatusCode.NotFound, hiddenProfessional.StatusCode);
        foreach (var item in new[] { (Kind: "professionals", Parent: profile.Id, Media: profileImageId), (Kind: "portfolio", Parent: project.Id, Media: projectImageId) })
        {
            var mediaPath = $"/api/v1/admin/moderation/{item.Kind}/{item.Parent}/media";
            using var listing = await client.GetFromJsonAsync<JsonDocument>(mediaPath);
            Assert.NotNull(listing); Assert.Contains(listing.RootElement.EnumerateArray(), x => x.GetProperty("id").GetGuid() == item.Media);
            using var preview = await client.GetAsync(mediaPath + "/" + item.Media); Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            using var deniedPreview = await ordinary.GetAsync(mediaPath + "/" + item.Media); Assert.Equal(HttpStatusCode.Forbidden, deniedPreview.StatusCode);
        }
        for (var i = 0; i < 26; i++)
            db.ContentReports.Add(new ContentReport { Id = Guid.NewGuid(), ReporterUserId = user.Id, ResourceType = "Company", ResourceId = company.Id,
                Reason = "Report " + i, Status = "Open", ResolutionNote = "", CreatedAtUtc = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i), Version = Guid.NewGuid() });
        await db.SaveChangesAsync();
        using var first = await client.GetAsync("/api/v1/admin/reports/page?page=1");
        using var second = await client.GetAsync("/api/v1/admin/reports/page?page=2");
        first.EnsureSuccessStatusCode(); second.EnsureSuccessStatusCode();
        using var firstPage = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        using var secondPage = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
        Assert.Equal(25, firstPage.RootElement.GetProperty("items").GetArrayLength());
        Assert.True(secondPage.RootElement.GetProperty("items").GetArrayLength() > 0);
        Assert.True(firstPage.RootElement.GetProperty("total").GetInt32() >= 26);
        using var invalidPage = await client.GetAsync("/api/v1/admin/reports/page?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
        for (var i = 0; i < 26; i++)
        {
            var fixtureUser = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = Guid.NewGuid().ToString("N") };
            db.Users.Add(fixtureUser);
            var created = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i);
            db.AccountDeletionRequests.Add(new AccountDeletionRequest { Id = Guid.NewGuid(), UserId = fixtureUser.Id, Status = "Pending", Note = "", CreatedAtUtc = created, Version = Guid.NewGuid() });
            db.VerificationRequests.Add(new VerificationRequest { Id = Guid.NewGuid(), UserId = fixtureUser.Id, Type = "Identity", Status = "Pending", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = created, Version = Guid.NewGuid() });
            db.VerificationRequests.Add(new VerificationRequest { Id = Guid.NewGuid(), UserId = fixtureUser.Id, Type = "Professional", Status = "Approved", RegistrationNumber = "", DecisionNote = "", CreatedAtUtc = created, DecidedAtUtc = created, Version = Guid.NewGuid() });
            db.VerificationRequests.Add(new VerificationRequest { Id = Guid.NewGuid(), UserId = user.Id, Type = "Identity", Status = "Rejected", RegistrationNumber = "", DecisionNote = "Reviewed", CreatedAtUtc = created, DecidedAtUtc = created, Version = Guid.NewGuid() });
        }
        await db.SaveChangesAsync();
        foreach (var path in new[] { "/api/v1/admin/deletion-requests/page?", "/api/v1/admin/verification-requests/queue/page?status=Pending&", "/api/v1/admin/verification-requests/queue/page?status=Approved&" })
        {
            using var pageOneResponse = await client.GetAsync(path + "page=1");
            using var pageTwoResponse = await client.GetAsync(path + "page=2");
            pageOneResponse.EnsureSuccessStatusCode(); pageTwoResponse.EnsureSuccessStatusCode();
            using var pageOne = JsonDocument.Parse(await pageOneResponse.Content.ReadAsStringAsync());
            using var pageTwo = JsonDocument.Parse(await pageTwoResponse.Content.ReadAsStringAsync());
            Assert.Equal(25, pageOne.RootElement.GetProperty("items").GetArrayLength());
            Assert.True(pageTwo.RootElement.GetProperty("items").GetArrayLength() > 0);
            var firstIds = pageOne.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToHashSet();
            Assert.DoesNotContain(pageTwo.RootElement.GetProperty("items").EnumerateArray(), x => firstIds.Contains(x.GetProperty("id").GetGuid()));
            using var badPage = await client.GetAsync(path + "page=0");
            Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);
        }
        using var badStatus = await client.GetAsync("/api/v1/admin/verification-requests/queue/page?status=Rejected");
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        using var mineOneResponse = await client.GetAsync("/api/v1/verification-requests/mine/page?page=1");
        using var mineTwoResponse = await client.GetAsync("/api/v1/verification-requests/mine/page?page=2");
        mineOneResponse.EnsureSuccessStatusCode(); mineTwoResponse.EnsureSuccessStatusCode();
        using var mineOne = JsonDocument.Parse(await mineOneResponse.Content.ReadAsStringAsync());
        using var mineTwo = JsonDocument.Parse(await mineTwoResponse.Content.ReadAsStringAsync());
        Assert.Equal(26, mineOne.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(25, mineOne.RootElement.GetProperty("items").GetArrayLength());
        Assert.Single(mineTwo.RootElement.GetProperty("items").EnumerateArray());
        Assert.All(mineOne.RootElement.GetProperty("items").EnumerateArray(), item => Assert.Equal("Rejected", item.GetProperty("status").GetString()));
        using var invalidMine = await client.GetAsync("/api/v1/verification-requests/mine/page?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalidMine.StatusCode);
    }

    private sealed class ModerationStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) => throw new NotSupportedException();
        public Task<Stream> GetAsync(string key, CancellationToken ct) => Task.FromResult<Stream>(new MemoryStream([137, 80, 78, 71]));
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }
}
