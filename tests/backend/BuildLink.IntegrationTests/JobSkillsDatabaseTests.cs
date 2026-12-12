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
public sealed class JobSkillsDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task CompanyMemberCanSetSkillsAndOtherUserCannot()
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
        var owner = new IdentityUser { UserName = unique + "-owner@example.invalid", Email = unique + "-owner@example.invalid", EmailConfirmed = true };
        var stranger = new IdentityUser { UserName = unique + "-stranger@example.invalid", Email = unique + "-stranger@example.invalid", EmailConfirmed = true };
        Assert.True((await users.CreateAsync(owner, password)).Succeeded); Assert.True((await users.CreateAsync(stranger, password)).Succeeded);
        var company = new Company { Id = Guid.NewGuid(), Name = "Studio", Slug = unique + "-company", City = "Mumbai", Description = "", IsPublished = true, Version = Guid.NewGuid() };
        var job = new JobListing { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Designer", Slug = unique + "-job", City = "Mumbai", Description = "Role", EmploymentType = "Full-time", WorkArrangement = "On-site", IsPublished = true, CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() };
        var skill = new Skill { Id = Guid.NewGuid(), Name = "Skill " + unique };
        db.Companies.Add(company); db.CompanyMembers.Add(new CompanyMember { CompanyId = company.Id, UserId = owner.Id, Role = "Owner" });
        db.JobListings.Add(job); db.Skills.Add(skill); await db.SaveChangesAsync();
        async Task<HttpClient> Login(IdentityUser user)
        {
            var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
            using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = user.Email, password });
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            using var signedCsrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedCsrf!.RootElement.GetProperty("token").GetString());
            return client;
        }
        using var ownerClient = await Login(owner); using var strangerClient = await Login(stranger);
        for (var i = 0; i < 26; i++) db.CompanyLocations.Add(new CompanyLocation { Id = Guid.NewGuid(), CompanyId = company.Id, City = $"City {i:D2}", State = "Maharashtra", Country = "India" });
        await db.SaveChangesAsync();
        foreach (var path in new[] { $"/api/v1/companies/{company.Id}/locations/page", $"/api/v1/companies/{company.Id}/locations/mine/page" })
        {
            using var firstLocations = await ownerClient.GetFromJsonAsync<JsonDocument>(path + "?page=1");
            using var secondLocations = await ownerClient.GetFromJsonAsync<JsonDocument>(path + "?page=2");
            Assert.NotNull(firstLocations); Assert.NotNull(secondLocations);
            Assert.Equal(26, firstLocations.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(25, firstLocations.RootElement.GetProperty("items").GetArrayLength());
            Assert.Single(secondLocations.RootElement.GetProperty("items").EnumerateArray());
        }
        using var deniedLocations = await strangerClient.GetAsync($"/api/v1/companies/{company.Id}/locations/mine/page");
        Assert.Equal(HttpStatusCode.NotFound, deniedLocations.StatusCode);
        for (var i = 0; i < 51; i++) db.Skills.Add(new Skill { Id = Guid.NewGuid(), Name = $"{unique}-paged-{i:D2}" });
        db.Skills.Add(new Skill { Id = Guid.NewGuid(), Name = $"{unique}-paged-inactive", IsActive = false });
        await db.SaveChangesAsync();
        using var taxonomyFirst = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/skills/page?search={unique}-paged&page=1");
        using var taxonomySecond = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/skills/page?search={unique}-paged&page=2");
        Assert.NotNull(taxonomyFirst); Assert.NotNull(taxonomySecond);
        Assert.Equal(51, taxonomyFirst.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(50, taxonomyFirst.RootElement.GetProperty("items").GetArrayLength());
        Assert.Single(taxonomySecond.RootElement.GetProperty("items").EnumerateArray());
        var secondSkill = taxonomySecond.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
        using var lookup = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/taxonomy/skills/lookup?ids={secondSkill}");
        Assert.NotNull(lookup); Assert.Equal(secondSkill, lookup.RootElement[0].GetProperty("id").GetGuid());
        using var invalidLookup = await ownerClient.GetAsync("/api/v1/taxonomy/skills/lookup?ids=not-a-guid"); Assert.Equal(HttpStatusCode.BadRequest, invalidLookup.StatusCode);
        using var invalidTaxonomyPage = await ownerClient.GetAsync("/api/v1/skills/page?page=0"); Assert.Equal(HttpStatusCode.BadRequest, invalidTaxonomyPage.StatusCode);
        for (var i = 0; i < 26; i++)
        {
            var member = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = $"{unique}-member-{i}", Email = $"{unique}-member-{i}@example.invalid" };
            var invited = new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = $"{unique}-invited-{i}", Email = $"{unique}-invited-{i}@example.invalid" };
            db.Users.AddRange(member, invited);
            db.CompanyMembers.Add(new CompanyMember { CompanyId = company.Id, UserId = member.Id, Role = "Recruiter" });
            db.CompanyInvitations.Add(new CompanyInvitation { Id = Guid.NewGuid(), CompanyId = company.Id, UserId = invited.Id, Role = "Recruiter", Status = "Pending", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() });
        }
        await db.SaveChangesAsync();
        foreach (var list in new[] { "members", "invitations" })
        {
            var path = $"/api/v1/companies/{company.Id}/{list}/page";
            using var first = await ownerClient.GetFromJsonAsync<JsonDocument>(path + "?page=1");
            using var second = await ownerClient.GetFromJsonAsync<JsonDocument>(path + "?page=2");
            Assert.NotNull(first); Assert.NotNull(second);
            Assert.Equal(list == "members" ? 27 : 26, first.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(25, first.RootElement.GetProperty("items").GetArrayLength());
            Assert.NotEmpty(second.RootElement.GetProperty("items").EnumerateArray());
            using var deniedList = await strangerClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, deniedList.StatusCode);
            using var invalidListPage = await ownerClient.GetAsync(path + "?page=0");
            Assert.Equal(HttpStatusCode.BadRequest, invalidListPage.StatusCode);
        }
        for (var i = 0; i < 26; i++)
        {
            var savedCompany = new Company { Id = Guid.NewGuid(), Name = $"Saved {i:D2}", Slug = $"{unique}-saved-{i}", City = "Mumbai", Description = "", IsPublished = true, Version = Guid.NewGuid() };
            db.Companies.Add(savedCompany);
            db.SavedCompanies.Add(new SavedCompany { UserId = owner.Id, CompanyId = savedCompany.Id, CreatedAtUtc = DateTime.UtcNow });
            db.CompanyInvitations.Add(new CompanyInvitation { Id = Guid.NewGuid(), CompanyId = savedCompany.Id, UserId = owner.Id, Role = "Recruiter", Status = "Pending", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() });
            db.CompanyOwnershipTransfers.Add(new CompanyOwnershipTransfer { Id = Guid.NewGuid(), CompanyId = savedCompany.Id, FromUserId = stranger.Id, ToUserId = owner.Id, Status = "Pending", CreatedAtUtc = DateTime.UtcNow, Version = Guid.NewGuid() });
        }
        await db.SaveChangesAsync();
        using var savedOne = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/saved/companies/page?page=1");
        using var savedTwo = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/saved/companies/page?page=2");
        using var strangerSaved = await strangerClient.GetFromJsonAsync<JsonDocument>("/api/v1/saved/companies/page?page=1");
        Assert.NotNull(savedOne); Assert.NotNull(savedTwo); Assert.NotNull(strangerSaved);
        Assert.Equal(26, savedOne.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(25, savedOne.RootElement.GetProperty("items").GetArrayLength());
        Assert.Single(savedTwo.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(0, strangerSaved.RootElement.GetProperty("total").GetInt32());
        foreach (var kind in new[] { "jobs", "professionals" })
        {
            using var emptySaved = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/saved/{kind}/page");
            Assert.NotNull(emptySaved); Assert.Equal(0, emptySaved.RootElement.GetProperty("total").GetInt32());
        }
        using var badSavedPage = await ownerClient.GetAsync("/api/v1/saved/companies/page?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, badSavedPage.StatusCode);
        using var anonymousSavedClient = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var anonymousSaved = await anonymousSavedClient.GetAsync("/api/v1/saved/companies/page");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousSaved.StatusCode);
        foreach (var path in new[] { "/api/v1/account/invitations/page", "/api/v1/account/ownership-transfers/page" })
        {
            using var anonymousDenied = await anonymousSavedClient.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousDenied.StatusCode);
            using var first = await ownerClient.GetFromJsonAsync<JsonDocument>(path + "?page=1");
            using var second = await ownerClient.GetFromJsonAsync<JsonDocument>(path + "?page=2");
            using var other = await strangerClient.GetFromJsonAsync<JsonDocument>(path + "?page=1");
            Assert.NotNull(first); Assert.NotNull(second); Assert.NotNull(other);
            Assert.Equal(26, first.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(25, first.RootElement.GetProperty("items").GetArrayLength());
            Assert.Single(second.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(0, other.RootElement.GetProperty("total").GetInt32());
            using var invalidInvitationPage = await ownerClient.GetAsync(path + "?page=0");
            Assert.Equal(HttpStatusCode.BadRequest, invalidInvitationPage.StatusCode);
        }
        db.SavedJobs.Add(new SavedJob { UserId = owner.Id, JobId = job.Id, CreatedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        using var savedJobs = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/saved/jobs/page");
        Assert.NotNull(savedJobs); Assert.Equal(1, savedJobs.RootElement.GetProperty("total").GetInt32());
        var endpoint = $"/api/v1/companies/{company.Id}/jobs/{job.Id}/skills";
        using var denied = await strangerClient.PutAsJsonAsync(endpoint, new { version = job.Version, skills = new[] { skill.Id } });
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var saved = await ownerClient.PutAsJsonAsync(endpoint, new { version = job.Version, skills = new[] { skill.Id } });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var stale = await ownerClient.PutAsJsonAsync(endpoint, new { version = job.Version, skills = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var search = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/jobs?skillId={skill.Id}");
        Assert.NotNull(search); Assert.Contains(search.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == job.Id);

        var categoryId = await db.ProfessionalCategories.Select(x => x.Id).FirstAsync();
        var specialisation = new Specialisation { Id = Guid.NewGuid(), CategoryId = categoryId, Name = "Specialisation " + unique };
        var inactive = new Specialisation { Id = Guid.NewGuid(), CategoryId = categoryId, Name = "Inactive " + unique, IsActive = false };
        db.Specialisations.AddRange(specialisation, inactive); await db.SaveChangesAsync();
        var companyEndpoint = $"/api/v1/companies/{company.Id}/specialisations";
        using var companyDenied = await strangerClient.PutAsJsonAsync(companyEndpoint, new { version = company.Version, specialisations = new[] { specialisation.Id } });
        Assert.Equal(HttpStatusCode.NotFound, companyDenied.StatusCode);
        using var invalid = await ownerClient.PutAsJsonAsync(companyEndpoint, new { version = company.Version, specialisations = new[] { inactive.Id } });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var companySaved = await ownerClient.PutAsJsonAsync(companyEndpoint, new { version = company.Version, specialisations = new[] { specialisation.Id } });
        Assert.Equal(HttpStatusCode.OK, companySaved.StatusCode);
        using var companyStale = await ownerClient.PutAsJsonAsync(companyEndpoint, new { version = company.Version, specialisations = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.Conflict, companyStale.StatusCode);
        using var publicSpecialisations = await ownerClient.GetFromJsonAsync<JsonDocument>(companyEndpoint);
        Assert.NotNull(publicSpecialisations); Assert.Contains(publicSpecialisations.RootElement.EnumerateArray(), item => item.GetProperty("id").GetGuid() == specialisation.Id);
        using var companySearch = await ownerClient.GetFromJsonAsync<JsonDocument>($"/api/v1/companies?specialisationId={specialisation.Id}");
        Assert.NotNull(companySearch); Assert.Contains(companySearch.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == company.Id);

        var projects = Enumerable.Range(0, 26).Select(i => new PortfolioProject { Id = Guid.NewGuid(), CompanyId = company.Id, Title = $"Project {i:D2}", Description = "Work", Location = "Mumbai", Category = "Architecture", IsPublished = true, Version = Guid.NewGuid() }).ToArray();
        db.PortfolioProjects.AddRange(projects); await db.SaveChangesAsync();
        using var ownPageOne = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/portfolio-projects/mine/page?page=1");
        using var ownPageTwo = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/v1/portfolio-projects/mine/page?page=2");
        using var otherProjects = await strangerClient.GetFromJsonAsync<JsonDocument>("/api/v1/portfolio-projects/mine/page?page=1");
        Assert.NotNull(ownPageOne); Assert.NotNull(ownPageTwo); Assert.NotNull(otherProjects);
        Assert.Equal(26, ownPageOne.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(25, ownPageOne.RootElement.GetProperty("items").GetArrayLength());
        Assert.Single(ownPageTwo.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(0, otherProjects.RootElement.GetProperty("total").GetInt32());
        using var invalidPortfolioPage = await ownerClient.GetAsync("/api/v1/portfolio-projects/mine/page?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPortfolioPage.StatusCode);

        var collaboratorEndpoint = $"/api/v1/portfolio-projects/{projects[0].Id}/collaborators";
        using var deniedCollaborator = await strangerClient.PostAsJsonAsync(collaboratorEndpoint, new { name = "Contributor", role = "Designer" });
        Assert.Equal(HttpStatusCode.NotFound, deniedCollaborator.StatusCode);
        using var addedCollaborator = await ownerClient.PostAsJsonAsync(collaboratorEndpoint, new { name = "Contributor", role = "Designer" });
        Assert.Equal(HttpStatusCode.OK, addedCollaborator.StatusCode);
        using var added = JsonDocument.Parse(await addedCollaborator.Content.ReadAsStringAsync());
        var collaboratorId = added.RootElement.GetProperty("id").GetGuid();
        var collaboratorVersion = added.RootElement.GetProperty("version").GetGuid();
        using var publicCollaborators = await strangerClient.GetFromJsonAsync<JsonDocument>(collaboratorEndpoint);
        Assert.NotNull(publicCollaborators); Assert.Contains(publicCollaborators.RootElement.EnumerateArray(), item => item.GetProperty("name").GetString() == "Contributor");
        using var updatedCollaborator = await ownerClient.PutAsJsonAsync($"/api/v1/portfolio-collaborators/{collaboratorId}", new { name = "Contributor", role = "Architect", version = collaboratorVersion });
        Assert.Equal(HttpStatusCode.OK, updatedCollaborator.StatusCode);
        using var staleCollaborator = await ownerClient.PutAsJsonAsync($"/api/v1/portfolio-collaborators/{collaboratorId}", new { name = "Contributor", role = "Designer", version = collaboratorVersion });
        Assert.Equal(HttpStatusCode.Conflict, staleCollaborator.StatusCode);
        db.PortfolioProjects.Add(new PortfolioProject { Id = Guid.NewGuid(), CompanyId = company.Id, Title = "Private project", Description = "Work", Location = "Mumbai", Category = "Architecture", Version = Guid.NewGuid() });
        await db.SaveChangesAsync();
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var publicOne = await anonymous.GetFromJsonAsync<JsonDocument>($"/api/v1/portfolio-projects/page?companyId={company.Id}&page=1");
        using var publicTwo = await anonymous.GetFromJsonAsync<JsonDocument>($"/api/v1/portfolio-projects/page?companyId={company.Id}&page=2");
        Assert.NotNull(publicOne); Assert.NotNull(publicTwo);
        Assert.Equal(26, publicOne.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(25, publicOne.RootElement.GetProperty("items").GetArrayLength());
        Assert.Single(publicTwo.RootElement.GetProperty("items").EnumerateArray());
        using var badPublic = await anonymous.GetAsync("/api/v1/portfolio-projects/page?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, badPublic.StatusCode);
        using var invitationSent = await ownerClient.PostAsJsonAsync($"/api/v1/companies/{company.Id}/invitations", new { email = stranger.Email, role = "Recruiter" });
        Assert.Equal(HttpStatusCode.Accepted, invitationSent.StatusCode);
        using var strangerInvitations = await strangerClient.GetFromJsonAsync<JsonDocument>("/api/v1/account/invitations/page");
        Assert.NotNull(strangerInvitations);
        var invitation = Assert.Single(strangerInvitations.RootElement.GetProperty("items").EnumerateArray());
        var invitationId = invitation.GetProperty("id").GetGuid();
        var invitationVersion = invitation.GetProperty("version").GetGuid();
        using var wrongInviteActor = await ownerClient.PostAsJsonAsync($"/api/v1/account/invitations/{invitationId}/respond", new { decision = "Accept", version = invitationVersion });
        Assert.Equal(HttpStatusCode.NotFound, wrongInviteActor.StatusCode);
        using var inviteAccepted = await strangerClient.PostAsJsonAsync($"/api/v1/account/invitations/{invitationId}/respond", new { decision = "Accept", version = invitationVersion });
        Assert.Equal(HttpStatusCode.NoContent, inviteAccepted.StatusCode);
        using var offerResponse = await ownerClient.PostAsJsonAsync($"/api/v1/companies/{company.Id}/ownership-transfer", new { userId = stranger.Id });
        Assert.Equal(HttpStatusCode.OK, offerResponse.StatusCode);
        using var offer = JsonDocument.Parse(await offerResponse.Content.ReadAsStringAsync());
        var transferId = offer.RootElement.GetProperty("id").GetGuid();
        var transferVersion = offer.RootElement.GetProperty("version").GetGuid();
        using var wrongTransferActor = await ownerClient.PostAsJsonAsync($"/api/v1/ownership-transfers/{transferId}/respond", new { decision = "Accept", version = transferVersion });
        Assert.Equal(HttpStatusCode.NotFound, wrongTransferActor.StatusCode);
        using var transferAccepted = await strangerClient.PostAsJsonAsync($"/api/v1/ownership-transfers/{transferId}/respond", new { decision = "Accept", version = transferVersion });
        Assert.Equal(HttpStatusCode.NoContent, transferAccepted.StatusCode);
        Assert.Equal("Administrator", await db.CompanyMembers.AsNoTracking().Where(x => x.CompanyId == company.Id && x.UserId == owner.Id).Select(x => x.Role).SingleAsync());
        Assert.Equal("Owner", await db.CompanyMembers.AsNoTracking().Where(x => x.CompanyId == company.Id && x.UserId == stranger.Id).Select(x => x.Role).SingleAsync());
        await db.Companies.Where(x => x.Id == company.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.IsSuppressed, true));
        using var suppressed = await anonymous.GetFromJsonAsync<JsonDocument>($"/api/v1/portfolio-projects/page?companyId={company.Id}");
        Assert.NotNull(suppressed); Assert.Equal(0, suppressed.RootElement.GetProperty("total").GetInt32());
    }
}
