using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class ApplicationPrivacyDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task SharedUnpublishedProfileIsRestrictedAndRevocationTakesEffect()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection);
        });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var unique = Guid.NewGuid().ToString("N"); const string password = "Example-password-483!";
        async Task<IdentityUser> CreateUser(string suffix)
        {
            var email = unique + suffix + "@example.invalid";
            var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, password)).Succeeded); return user;
        }
        var candidate = await CreateUser("-candidate"); var recruiter = await CreateUser("-recruiter"); var stranger = await CreateUser("-stranger");
        var profile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = candidate.Id, CategoryId = Guid.Parse("e2989000-8e28-47b4-9000-000000000001"),
            Slug = unique + "-profile", FullName = "Candidate", Headline = "Architect", City = "Mumbai", State = "", Country = "", Biography = "Private biography", IsPublished = false, Version = Guid.NewGuid() };
        var company = new Company { Id = Guid.NewGuid(), Name = "Studio", Slug = unique + "-company", City = "Mumbai", Description = "", IsPublished = true, Version = Guid.NewGuid() };
        var job = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Architect", Slug = unique + "-job", City = "Mumbai", Description = "Role", EmploymentType = "Full-time", WorkArrangement = "On-site", IsPublished = true, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var application = new JobApplication { Id = Guid.NewGuid(), JobId = job.Id, UserId = candidate.Id, Status = "Submitted", CoverLetter = "", ShareProfileWithEmployer = true, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.ProfessionalProfiles.Add(profile); db.Companies.Add(company); db.CompanyMembers.Add(new CompanyMember { CompanyId = company.Id, UserId = recruiter.Id, Role = "Recruiter" });
        db.JobListings.Add(job); db.JobApplications.Add(application); await db.SaveChangesAsync();
        async Task<HttpClient> Login(IdentityUser user)
        {
            var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
            using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password }); Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            using var signedCsrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf!.RootElement.GetProperty("token").GetString());
            return client;
        }
        using var recruiterClient = await Login(recruiter); using var strangerClient = await Login(stranger); using var candidateClient = await Login(candidate);
        var path = $"/api/v1/companies/{company.Id}/jobs/{job.Id}/applications/{application.Id}/profile";
        using var shared = await recruiterClient.GetAsync(path); Assert.Equal(HttpStatusCode.OK, shared.StatusCode);
        using var notShared = await strangerClient.GetAsync(path); Assert.Equal(HttpStatusCode.NotFound, notShared.StatusCode);
        using var revoke = await candidateClient.PostAsJsonAsync($"/api/v1/applications/{application.Id}/revoke-profile-sharing", new { version = application.Version });
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        using var afterRevoke = await recruiterClient.GetAsync(path); Assert.Equal(HttpStatusCode.NotFound, afterRevoke.StatusCode);
        for (var i = 0; i < 26; i++)
            db.ProfileEntries.Add(new ProfileEntry { Id = Guid.NewGuid(), ProfileId = profile.Id, Kind = i == 25 ? "Experience" : "Qualification", Title = $"Detail {i:D2}", Organisation = "", Description = "", Version = Guid.NewGuid() });
        await db.SaveChangesAsync();
        var sharedEntriesPath = path + "/entries/page";
        using var revokedEntries = await recruiterClient.GetAsync(sharedEntriesPath);
        Assert.Equal(HttpStatusCode.NotFound, revokedEntries.StatusCode);
        await db.JobApplications.Where(x => x.Id == application.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.ShareProfileWithEmployer, true));
        using var sharedPage = await recruiterClient.GetFromJsonAsync<JsonDocument>(sharedEntriesPath + "?page=2");
        Assert.NotNull(sharedPage); Assert.Equal(26, sharedPage.RootElement.GetProperty("total").GetInt32());
        Assert.Single(sharedPage.RootElement.GetProperty("items").EnumerateArray());
        using var unauthorizedShared = await strangerClient.GetAsync(sharedEntriesPath);
        Assert.Equal(HttpStatusCode.NotFound, unauthorizedShared.StatusCode);
        await db.JobApplications.Where(x => x.Id == application.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.ShareProfileWithEmployer, false));
        using var revokedAgain = await recruiterClient.GetAsync(sharedEntriesPath);
        Assert.Equal(HttpStatusCode.NotFound, revokedAgain.StatusCode);
        using var ownFirst = await candidateClient.GetFromJsonAsync<JsonDocument>("/api/v1/profile-entries/mine/page?page=1");
        using var ownSecond = await candidateClient.GetFromJsonAsync<JsonDocument>("/api/v1/profile-entries/mine/page?page=2");
        using var strangerEntries = await strangerClient.GetFromJsonAsync<JsonDocument>("/api/v1/profile-entries/mine/page");
        using var qualification = await candidateClient.GetFromJsonAsync<JsonDocument>("/api/v1/profile-entries/mine/page?kind=Qualification");
        Assert.NotNull(ownFirst); Assert.NotNull(ownSecond); Assert.NotNull(strangerEntries); Assert.NotNull(qualification);
        Assert.Equal(26, ownFirst.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(25, ownFirst.RootElement.GetProperty("items").GetArrayLength());
        Assert.Single(ownSecond.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(0, strangerEntries.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(25, qualification.RootElement.GetProperty("total").GetInt32());
        using var invalidKind = await candidateClient.GetAsync("/api/v1/profile-entries/mine/page?kind=Invalid");
        Assert.Equal(HttpStatusCode.BadRequest, invalidKind.StatusCode);
        using var hidden = await strangerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/professionals/{profile.Id}/entries/page");
        Assert.NotNull(hidden); Assert.Equal(0, hidden.RootElement.GetProperty("total").GetInt32());
        await db.ProfessionalProfiles.Where(x => x.Id == profile.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsPublished, true));
        using var visible = await strangerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/professionals/{profile.Id}/entries/page?page=2");
        Assert.NotNull(visible); Assert.Equal(26, visible.RootElement.GetProperty("total").GetInt32());
        Assert.Single(visible.RootElement.GetProperty("items").EnumerateArray());
        await db.ProfessionalProfiles.Where(x => x.Id == profile.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsSuppressed, true));
        using var suppressed = await strangerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/professionals/{profile.Id}/entries/page");
        Assert.NotNull(suppressed); Assert.Equal(0, suppressed.RootElement.GetProperty("total").GetInt32());

        var historyPath = $"/api/v1/applications/{application.Id}/history";
        using var candidateHistory = await candidateClient.GetAsync(historyPath); Assert.Equal(HttpStatusCode.OK, candidateHistory.StatusCode);
        using var recruiterHistory = await recruiterClient.GetAsync(historyPath); Assert.Equal(HttpStatusCode.OK, recruiterHistory.StatusCode);
        using var strangerHistory = await strangerClient.GetAsync(historyPath); Assert.Equal(HttpStatusCode.NotFound, strangerHistory.StatusCode);
        var currentVersion = await db.JobApplications.AsNoTracking().Where(x => x.Id == application.Id).Select(x => x.Version).SingleAsync();
        var statusPath = $"/api/v1/companies/{company.Id}/jobs/{job.Id}/applications/{application.Id}/status";
        using var strangerUpdate = await strangerClient.PostAsJsonAsync(statusPath, new { status = "Under Review", version = currentVersion }); Assert.Equal(HttpStatusCode.NotFound, strangerUpdate.StatusCode);
        using var candidateUpdate = await candidateClient.PostAsJsonAsync(statusPath, new { status = "Under Review", version = currentVersion }); Assert.Equal(HttpStatusCode.NotFound, candidateUpdate.StatusCode);
        using var recruiterUpdate = await recruiterClient.PostAsJsonAsync(statusPath, new { status = "Under Review", version = currentVersion }); Assert.Equal(HttpStatusCode.OK, recruiterUpdate.StatusCode);
        using var history = await candidateClient.GetFromJsonAsync<JsonDocument>(historyPath);
        Assert.NotNull(history); Assert.Contains(history.RootElement.EnumerateArray(), item => item.GetProperty("status").GetString() == "Under Review");
    }
}
