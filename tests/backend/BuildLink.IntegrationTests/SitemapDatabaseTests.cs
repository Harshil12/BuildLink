using System.Net.Http.Json;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class SitemapDatabaseTests
{
    private sealed record SitemapPage(string[] Items, int Page, int PageSize, int Total);

    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task SitemapExcludesDraftSuppressedAndExpiredContent()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE")
            ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:BuildLink", connection);
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
        await db.Database.MigrateAsync();
        var unique = Guid.NewGuid().ToString("N");
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var publicUser = new IdentityUser { UserName = unique + "-public@example.invalid", Email = unique + "-public@example.invalid" };
        var hiddenUser = new IdentityUser { UserName = unique + "-hidden@example.invalid", Email = unique + "-hidden@example.invalid" };
        Assert.True((await users.CreateAsync(publicUser)).Succeeded);
        Assert.True((await users.CreateAsync(hiddenUser)).Succeeded);
        var categoryId = Guid.Parse("e2989000-8e28-47b4-9000-000000000001");
        var publicProfile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = publicUser.Id, CategoryId = categoryId, Slug = unique + "-public", FullName = "Public", Headline = "Architect", City = "Mumbai", State = "", Country = "", Biography = "", IsPublished = true, Version = Guid.NewGuid() };
        var hiddenProfile = new ProfessionalProfile { Id = Guid.NewGuid(), UserId = hiddenUser.Id, CategoryId = categoryId, Slug = unique + "-hidden", FullName = "Hidden", Headline = "Architect", City = "Mumbai", State = "", Country = "", Biography = "", IsPublished = false, Version = Guid.NewGuid() };
        var company = new Company { Id = Guid.NewGuid(), Name = "Visible company", Slug = unique + "-company", City = "Mumbai", Description = "", IsPublished = true, Version = Guid.NewGuid() };
        var suppressed = new Company { Id = Guid.NewGuid(), Name = "Suppressed company", Slug = unique + "-suppressed", City = "Mumbai", Description = "", IsPublished = true, IsSuppressed = true, Version = Guid.NewGuid() };
        var openJob = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Open", Slug = unique + "-open", Description = "Role", City = "Mumbai", EmploymentType = "Full-time", WorkArrangement = "On-site", IsPublished = true, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var expiredJob = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Expired", Slug = unique + "-expired", Description = "Role", City = "Mumbai", EmploymentType = "Full-time", WorkArrangement = "On-site", IsPublished = true, ApplicationDeadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)), CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        db.ProfessionalProfiles.AddRange(publicProfile, hiddenProfile); db.Companies.AddRange(company, suppressed); db.JobListings.AddRange(openJob, expiredJob);
        await db.SaveChangesAsync();
        async Task<SitemapPage?> GetPage(string path)
        {
            using var response = await client.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {body}");
            return System.Text.Json.JsonSerializer.Deserialize<SitemapPage>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        }
        var profiles = await GetPage("/api/v1/discovery/sitemap/professionals");
        var companies = await GetPage("/api/v1/discovery/sitemap/companies");
        var jobs = await GetPage("/api/v1/discovery/sitemap/jobs");
        Assert.NotNull(profiles); Assert.Contains(publicProfile.Slug, profiles.Items); Assert.DoesNotContain(hiddenProfile.Slug, profiles.Items);
        Assert.NotNull(companies); Assert.Contains(company.Slug, companies.Items); Assert.DoesNotContain(suppressed.Slug, companies.Items);
        Assert.NotNull(jobs); Assert.Contains(openJob.Slug, jobs.Items); Assert.DoesNotContain(expiredJob.Slug, jobs.Items);
    }
}
