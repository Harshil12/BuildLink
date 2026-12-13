using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildLink.Api.Data;
using BuildLink.Api.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class RegistrationDatabaseTests
{
    [Fact]
    [Trait("Requires", "PostgresAndMailpit")]
    public async Task RegistrationRequiresConfirmationBeforeLogin()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE")
            ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:BuildLink", connection);
            builder.UseSetting("DevelopmentMail:Host", "127.0.0.1");
            builder.UseSetting("DevelopmentMail:Port", Environment.GetEnvironmentVariable("BUILDLINK_TEST_SMTP_PORT") ?? "1025");
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
        await database.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = $"test-{Guid.NewGuid():N}@example.invalid";
        var uniqueName = $"Example Architect {Guid.NewGuid():N}";
        var uniqueCompany = $"Example Studio {Guid.NewGuid():N}";
        var searchName = Uri.EscapeDataString(uniqueName.ToLowerInvariant());
        var searchCompany = Uri.EscapeDataString(uniqueCompany.ToLowerInvariant());
        const string password = "Example-password-483!";
        Guid? companyId = null;

        try
        {
            using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
            csrfResponse.EnsureSuccessStatusCode();
            using var csrf = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf.RootElement.GetProperty("token").GetString());

            using var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password });
            Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
            var user = await users.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.False(user.EmailConfirmed);

            using var weakExisting = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "weak" });
            using var weakUnknown = await client.PostAsJsonAsync("/api/v1/auth/register", new { email = $"unknown-{Guid.NewGuid():N}@example.invalid", password = "weak" });
            Assert.Equal(weakUnknown.StatusCode, weakExisting.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, weakExisting.StatusCode);

            using var unconfirmedLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
            Assert.Equal(HttpStatusCode.Unauthorized, unconfirmedLogin.StatusCode);

            using var mailClient = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("BUILDLINK_TEST_MAILPIT_URL") ?? "http://127.0.0.1:8025") };
            using var messages = await mailClient.GetFromJsonAsync<JsonDocument>("/api/v1/messages");
            Assert.NotNull(messages);
            var messageId = messages.RootElement.GetProperty("messages").EnumerateArray()
                .First(message => message.GetProperty("To").EnumerateArray()
                    .Any(recipient => recipient.GetProperty("Address").GetString() == email))
                .GetProperty("ID").GetString();
            using var delivered = await mailClient.GetFromJsonAsync<JsonDocument>($"/api/v1/message/{messageId}");
            Assert.NotNull(delivered);
            var body = delivered.RootElement.GetProperty("Text").GetString();
            Assert.NotNull(body);
            Assert.Contains($"User ID: {user.Id}", body);
            var tokenLine = body.Split('\n').Single(line => line.StartsWith("Verification code: ", StringComparison.Ordinal));
            var token = tokenLine["Verification code: ".Length..].Trim();
            using var confirmation = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { userId = user.Id, token });
            Assert.Equal(HttpStatusCode.NoContent, confirmation.StatusCode);

            using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            using var forbiddenAdmin = await client.GetAsync("/api/v1/admin/categories");
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenAdmin.StatusCode);

            client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            using var signedInCsrfResponse = await client.GetAsync("/api/v1/auth/csrf");
            using var signedInCsrf = JsonDocument.Parse(await signedInCsrfResponse.Content.ReadAsStringAsync());
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", signedInCsrf.RootElement.GetProperty("token").GetString());
            using var companyCreated = await client.PostAsJsonAsync("/api/v1/companies", new { name = uniqueCompany, city = "Mumbai", description = "Example" });
            Assert.Equal(HttpStatusCode.Created, companyCreated.StatusCode);
            using var companyBody = JsonDocument.Parse(await companyCreated.Content.ReadAsStringAsync());
            companyId = companyBody.RootElement.GetProperty("id").GetGuid();
            var companyVersion = companyBody.RootElement.GetProperty("version").GetGuid();
            using var jobCreated = await client.PostAsJsonAsync($"/api/v1/companies/{companyId}/jobs",
                new { title = uniqueName, description = "Example role", city = "Mumbai", employmentType = "Full-time" });
            Assert.Equal(HttpStatusCode.Created, jobCreated.StatusCode);
            using var jobBody = JsonDocument.Parse(await jobCreated.Content.ReadAsStringAsync());
            var jobId = jobBody.RootElement.GetProperty("id").GetGuid();
            var jobVersion = jobBody.RootElement.GetProperty("version").GetGuid();
            using var hiddenJob = await client.GetAsync($"/api/v1/jobs/{jobId}");
            Assert.Equal(HttpStatusCode.NotFound, hiddenJob.StatusCode);
            using var hiddenJobs = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/jobs?q={searchName}");
            Assert.NotNull(hiddenJobs);
            Assert.DoesNotContain(hiddenJobs.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == jobId);
            using var hiddenCompany = await client.GetAsync($"/api/v1/companies/{companyId}");
            Assert.Equal(HttpStatusCode.NotFound, hiddenCompany.StatusCode);
            using var hiddenCompanySearch = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/companies?q={searchCompany}");
            Assert.NotNull(hiddenCompanySearch);
            Assert.DoesNotContain(hiddenCompanySearch.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == companyId);
            var categoryId = Guid.Parse("e2989000-8e28-47b4-9000-000000000001");
            var draft = new { categoryId, fullName = uniqueName, headline = "Architect", city = "Mumbai", biography = "Example", isPublished = false, version = (Guid?)null };
            using var saved = await client.PutAsJsonAsync("/api/v1/professional-profile/me", draft);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            using var profile = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
            Assert.Equal("Any", profile.RootElement.GetProperty("preferredEnquiryContact").GetString());
            var id = profile.RootElement.GetProperty("id").GetGuid();
            var version = profile.RootElement.GetProperty("version").GetGuid();
            using var invalidPreference = await client.PutAsJsonAsync("/api/v1/professional-profile/me",
                new { categoryId, fullName = uniqueName, headline = "Architect", city = "Mumbai", biography = "Example", isPublished = false, preferredEnquiryContact = "Invalid", version });
            Assert.Equal(HttpStatusCode.BadRequest, invalidPreference.StatusCode);
            using var hidden = await client.GetAsync($"/api/v1/professionals/{id}");
            Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
            using var hiddenSearch = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/professionals?q={searchName}");
            Assert.NotNull(hiddenSearch);
            Assert.DoesNotContain(hiddenSearch.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == id);
            var otherEmail = $"other-{Guid.NewGuid():N}@example.invalid";
            var other = new IdentityUser { UserName = otherEmail, Email = otherEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(other, password)).Succeeded);
            try
            {
                await using var otherFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.UseSetting("ConnectionStrings:BuildLink", connection);
                    builder.UseSetting("DevelopmentMail:Host", "127.0.0.1");
                });
                using var otherClient = otherFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
                using var otherCsrfResponse = await otherClient.GetAsync("/api/v1/auth/csrf");
                using var otherCsrf = JsonDocument.Parse(await otherCsrfResponse.Content.ReadAsStringAsync());
                otherClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", otherCsrf.RootElement.GetProperty("token").GetString());
                using var otherLogin = await otherClient.PostAsJsonAsync("/api/v1/auth/login", new { email = other.Email, password });
                Assert.Equal(HttpStatusCode.NoContent, otherLogin.StatusCode);
                using var otherProfile = await otherClient.GetAsync("/api/v1/professional-profile/me");
                Assert.Equal(HttpStatusCode.NotFound, otherProfile.StatusCode);
                otherClient.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
                using var authenticatedCsrfResponse = await otherClient.GetAsync("/api/v1/auth/csrf");
                using var authenticatedCsrf = JsonDocument.Parse(await authenticatedCsrfResponse.Content.ReadAsStringAsync());
                otherClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", authenticatedCsrf.RootElement.GetProperty("token").GetString());
                using var overwrite = await otherClient.PutAsJsonAsync("/api/v1/professional-profile/me",
                    new { categoryId, fullName = "Other", headline = "Architect", city = "Mumbai", biography = "", isPublished = false, version });
                Assert.Equal(HttpStatusCode.Conflict, overwrite.StatusCode);
                using var companyOverwrite = await otherClient.PutAsJsonAsync($"/api/v1/companies/{companyId}",
                    new { name = "Other", city = "Mumbai", description = "", isPublished = true, version = companyVersion });
                Assert.Equal(HttpStatusCode.NotFound, companyOverwrite.StatusCode);
                using var jobOverwrite = await otherClient.PutAsJsonAsync($"/api/v1/companies/{companyId}/jobs/{jobId}",
                    new { title = "Changed", description = "Changed", city = "Mumbai", employmentType = "Full-time", isPublished = true, version = jobVersion });
                Assert.Equal(HttpStatusCode.NotFound, jobOverwrite.StatusCode);
            }
            finally { await users.DeleteAsync(other); }
            using var publishCompany = await client.PutAsJsonAsync($"/api/v1/companies/{companyId}",
                new { name = uniqueCompany, city = "Mumbai", description = "Example", isPublished = true, version = companyVersion });
            Assert.Equal(HttpStatusCode.OK, publishCompany.StatusCode);
            using var publishJob = await client.PutAsJsonAsync($"/api/v1/companies/{companyId}/jobs/{jobId}",
                new { title = uniqueName, description = "Example role", city = "Mumbai", employmentType = "Full-time", isPublished = true, version = jobVersion });
            Assert.Equal(HttpStatusCode.OK, publishJob.StatusCode);
            using var publicJob = await client.GetAsync($"/api/v1/jobs/{jobId}");
            Assert.Equal(HttpStatusCode.OK, publicJob.StatusCode);
            using var application = await client.PostAsJsonAsync($"/api/v1/jobs/{jobId}/applications", new { coverLetter = "I am interested." });
            Assert.Equal(HttpStatusCode.OK, application.StatusCode);
            using var applicationBody = JsonDocument.Parse(await application.Content.ReadAsStringAsync());
            var applicationId = applicationBody.RootElement.GetProperty("id").GetGuid();
            var applicationVersion = applicationBody.RootElement.GetProperty("version").GetGuid();
            using var duplicate = await client.PostAsJsonAsync($"/api/v1/jobs/{jobId}/applications", new { coverLetter = "" });
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            using var invalidTransition = await client.PostAsJsonAsync($"/api/v1/companies/{companyId}/jobs/{jobId}/applications/{applicationId}/status",
                new { status = "Hired", version = applicationVersion });
            Assert.Equal(HttpStatusCode.Conflict, invalidTransition.StatusCode);
            using var review = await client.PostAsJsonAsync($"/api/v1/companies/{companyId}/jobs/{jobId}/applications/{applicationId}/status",
                new { status = "Under Review", version = applicationVersion });
            Assert.Equal(HttpStatusCode.OK, review.StatusCode);
            using var applicants = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/companies/{companyId}/jobs/{jobId}/applications");
            Assert.NotNull(applicants);
            Assert.Contains(applicants.RootElement.EnumerateArray(), item => item.GetProperty("id").GetGuid() == applicationId);
            using var reviewBody = JsonDocument.Parse(await review.Content.ReadAsStringAsync());
            var reviewVersion = reviewBody.RootElement.GetProperty("version").GetGuid();
            using var withdraw = await client.PostAsJsonAsync($"/api/v1/applications/{applicationId}/withdraw", new { version = reviewVersion });
            Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
            using var reapply = await client.PostAsJsonAsync($"/api/v1/jobs/{jobId}/applications", new { coverLetter = "" });
            Assert.Equal(HttpStatusCode.OK, reapply.StatusCode);
            var history = await database.ApplicationStatusHistory.AsNoTracking().Where(x => x.ApplicationId == applicationId).OrderBy(x => x.ChangedAtUtc).Select(x => x.Status).ToListAsync();
            Assert.Equal(new[] { "Submitted", "Under Review", "Withdrawn" }, history);
            using var jobSearch = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/jobs?q={searchName}&city=mumbai");
            Assert.NotNull(jobSearch);
            Assert.Contains(jobSearch.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == jobId);
            using var wildcardJobs = await client.GetFromJsonAsync<JsonDocument>("/api/v1/jobs?q=%25");
            Assert.NotNull(wildcardJobs);
            Assert.DoesNotContain(wildcardJobs.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == jobId);
            using var publicCompany = await client.GetAsync($"/api/v1/companies/{companyId}");
            Assert.Equal(HttpStatusCode.OK, publicCompany.StatusCode);
            using var enquiryResponse = await client.PostAsJsonAsync("/api/v1/enquiries",
                new { companyId, professionalProfileId = (Guid?)null, title = "Example project", description = "Example scope", location = "Mumbai", contactEmail = email, projectType = "Residential", budgetRange = "", timeline = "" });
            Assert.Equal(HttpStatusCode.OK, enquiryResponse.StatusCode);
            using var enquiryBody = JsonDocument.Parse(await enquiryResponse.Content.ReadAsStringAsync());
            var enquiryId = enquiryBody.RootElement.GetProperty("id").GetGuid();
            var enquiryVersion = enquiryBody.RootElement.GetProperty("version").GetGuid();
            var outsiderEmail = $"outsider-{Guid.NewGuid():N}@example.invalid";
            var outsider = new IdentityUser { UserName = outsiderEmail, Email = outsiderEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(outsider, password)).Succeeded);
            try
            {
                await using var outsiderFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.UseSetting("ConnectionStrings:BuildLink", connection);
                    builder.UseSetting("DevelopmentMail:Host", "127.0.0.1");
                });
                using var outsiderClient = outsiderFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
                using var beforeLogin = await outsiderClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
                Assert.NotNull(beforeLogin);
                outsiderClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", beforeLogin.RootElement.GetProperty("token").GetString());
                using var outsiderLogin = await outsiderClient.PostAsJsonAsync("/api/v1/auth/login", new { email = outsiderEmail, password });
                Assert.Equal(HttpStatusCode.NoContent, outsiderLogin.StatusCode);
                outsiderClient.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
                using var afterLogin = await outsiderClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
                Assert.NotNull(afterLogin);
                outsiderClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", afterLogin.RootElement.GetProperty("token").GetString());
                using var outsiderInbox = await outsiderClient.GetFromJsonAsync<JsonDocument>("/api/v1/enquiries/received");
                Assert.NotNull(outsiderInbox);
                Assert.DoesNotContain(outsiderInbox.RootElement.EnumerateArray(), item => item.GetProperty("id").GetGuid() == enquiryId);
                using var outsiderUpdate = await outsiderClient.PostAsJsonAsync($"/api/v1/enquiries/{enquiryId}/status", new { status = "Viewed", version = enquiryVersion });
                Assert.Equal(HttpStatusCode.NotFound, outsiderUpdate.StatusCode);
            }
            finally { await users.DeleteAsync(outsider); }
            using var invalidEnquiryStatus = await client.PostAsJsonAsync($"/api/v1/enquiries/{enquiryId}/status",
                new { status = "Accepted", version = enquiryVersion });
            Assert.Equal(HttpStatusCode.Conflict, invalidEnquiryStatus.StatusCode);
            using var viewed = await client.PostAsJsonAsync($"/api/v1/enquiries/{enquiryId}/status",
                new { status = "Viewed", version = enquiryVersion });
            Assert.Equal(HttpStatusCode.OK, viewed.StatusCode);
            var enquiryHistory = await database.EnquiryStatusHistory.AsNoTracking()
                .Where(x => x.EnquiryId == enquiryId).OrderBy(x => x.ChangedAtUtc).ToListAsync();
            Assert.Equal(new[] { "Submitted", "Viewed" }, enquiryHistory.Select(x => x.Status));
            using var companySearch = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/companies?q={searchCompany}&city=mumbai");
            Assert.NotNull(companySearch);
            Assert.Contains(companySearch.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == companyId);
            using var companyWildcard = await client.GetFromJsonAsync<JsonDocument>("/api/v1/companies?q=%25");
            Assert.NotNull(companyWildcard);
            Assert.DoesNotContain(companyWildcard.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == companyId);
            using var published = await client.PutAsJsonAsync("/api/v1/professional-profile/me",
                new { categoryId, fullName = uniqueName, headline = "Architect", city = "Mumbai", biography = "Example", isPublished = true, preferredEnquiryContact = "Phone", version });
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
            using var visible = await client.GetAsync($"/api/v1/professionals/{id}");
            Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
            using var visibleProfile = JsonDocument.Parse(await visible.Content.ReadAsStringAsync());
            Assert.Equal("Phone", visibleProfile.RootElement.GetProperty("preferredEnquiryContact").GetString());
            Assert.False(visibleProfile.RootElement.TryGetProperty("email", out _));
            Assert.False(visibleProfile.RootElement.TryGetProperty("phone", out _));
            using var search = await client.GetFromJsonAsync<JsonDocument>($"/api/v1/professionals?q={searchName}&city=mumbai&categoryId={categoryId}");
            Assert.NotNull(search);
            Assert.Contains(search.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == id);
            using var literalPercent = await client.GetFromJsonAsync<JsonDocument>("/api/v1/professionals?q=%25");
            Assert.NotNull(literalPercent);
            Assert.DoesNotContain(literalPercent.RootElement.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == id);
            using var stale = await client.PutAsJsonAsync("/api/v1/professional-profile/me",
                new { categoryId, fullName = uniqueName, headline = "Architect", city = "Mumbai", biography = "Example", isPublished = false, version });
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roles.RoleExistsAsync("Administrator"))
                Assert.True((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
            var adminEmail = $"admin-{Guid.NewGuid():N}@example.invalid";
            var admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(admin, password)).Succeeded);
            try
            {
                Assert.True((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
                await using var adminFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.UseSetting("ConnectionStrings:BuildLink", connection);
                });
                using var adminClient = adminFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
                using var adminCsrf = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
                Assert.NotNull(adminCsrf);
                adminClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", adminCsrf.RootElement.GetProperty("token").GetString());
                using var adminLogin = await adminClient.PostAsJsonAsync("/api/v1/auth/login", new { email = adminEmail, password });
                Assert.Equal(HttpStatusCode.NoContent, adminLogin.StatusCode);
                adminClient.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
                using var adminSignedCsrf = await adminClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
                Assert.NotNull(adminSignedCsrf);
                adminClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", adminSignedCsrf.RootElement.GetProperty("token").GetString());
                using var profileReview = await adminClient.GetFromJsonAsync<JsonDocument>($"/api/v1/admin/moderation/professionals/{id}");
                Assert.NotNull(profileReview);
                using var unpublish = await adminClient.PostAsJsonAsync($"/api/v1/admin/moderation/professionals/{id}/decision", new { action = "unpublish", reason = "Review", version = profileReview.RootElement.GetProperty("version").GetGuid() });
                Assert.Equal(HttpStatusCode.NoContent, unpublish.StatusCode);
                using var unpublished = await client.GetAsync($"/api/v1/professionals/{id}");
                Assert.Equal(HttpStatusCode.NotFound, unpublished.StatusCode);
                Assert.True(await database.AuditLogs.AsNoTracking().AnyAsync(x => x.ActorUserId == admin.Id && x.Action == "moderation.unpublish" && x.ResourceId == id.ToString()));
                using var moderatedProfile = await client.GetFromJsonAsync<JsonDocument>("/api/v1/professional-profile/me");
                Assert.NotNull(moderatedProfile);
                var moderatedVersion = moderatedProfile.RootElement.GetProperty("version").GetGuid();
                using var republish = await client.PutAsJsonAsync("/api/v1/professional-profile/me",
                    new { categoryId, fullName = uniqueName, headline = "Architect", city = "Mumbai", biography = "Example", isPublished = true, version = moderatedVersion });
                Assert.Equal(HttpStatusCode.Conflict, republish.StatusCode);
                using var restore = await adminClient.PostAsJsonAsync($"/api/v1/admin/moderation/professionals/{id}/decision", new { action = "restore", reason = "Review complete", version = moderatedVersion });
                Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
                using var stillDraft = await client.GetAsync($"/api/v1/professionals/{id}");
                Assert.Equal(HttpStatusCode.NotFound, stillDraft.StatusCode);
                using var companyReview = await adminClient.GetFromJsonAsync<JsonDocument>($"/api/v1/admin/moderation/companies/{companyId}");
                Assert.NotNull(companyReview);
                using var suppressCompany = await adminClient.PostAsJsonAsync($"/api/v1/admin/moderation/companies/{companyId}/decision", new { action = "unpublish", reason = "Review", version = companyReview.RootElement.GetProperty("version").GetGuid() });
                Assert.Equal(HttpStatusCode.NoContent, suppressCompany.StatusCode);
                using var suppressedCompany = await client.GetAsync($"/api/v1/companies/{companyId}");
                using var suppressedJob = await client.GetAsync($"/api/v1/jobs/{jobId}");
                Assert.Equal(HttpStatusCode.NotFound, suppressedCompany.StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, suppressedJob.StatusCode);
                using var myCompanies = await client.GetFromJsonAsync<JsonDocument>("/api/v1/companies/mine");
                Assert.NotNull(myCompanies);
                var currentCompanyVersion = myCompanies.RootElement.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == companyId).GetProperty("version").GetGuid();
                using var attemptRepublish = await client.PutAsJsonAsync($"/api/v1/companies/{companyId}",
                    new { name = uniqueCompany, city = "Mumbai", description = "Example", isPublished = true, version = currentCompanyVersion });
                Assert.Equal(HttpStatusCode.Conflict, attemptRepublish.StatusCode);
            }
            finally
            {
                var auditEntries = await database.AuditLogs.Where(x => x.ActorUserId == admin.Id).ToListAsync();
                database.AuditLogs.RemoveRange(auditEntries);
                await database.SaveChangesAsync();
                await users.DeleteAsync(admin);
            }
            await using var recoveryFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:BuildLink", connection);
                builder.UseSetting("DevelopmentMail:Host", "127.0.0.1");
                builder.UseSetting("DevelopmentMail:Port", Environment.GetEnvironmentVariable("BUILDLINK_TEST_SMTP_PORT") ?? "1025");
            });
            using var recoveryClient = recoveryFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var recoveryCsrf = await recoveryClient.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
            Assert.NotNull(recoveryCsrf);
            recoveryClient.DefaultRequestHeaders.Add("X-CSRF-TOKEN", recoveryCsrf.RootElement.GetProperty("token").GetString());
            using var forgot = await recoveryClient.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
            Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
            using var recoveryMessages = await mailClient.GetFromJsonAsync<JsonDocument>("/api/v1/messages");
            Assert.NotNull(recoveryMessages);
            var recoveryMessageId = recoveryMessages.RootElement.GetProperty("messages").EnumerateArray()
                .First(message => message.GetProperty("Subject").GetString() == "Reset your BuildLink password" &&
                    message.GetProperty("To").EnumerateArray().Any(recipient => recipient.GetProperty("Address").GetString() == email))
                .GetProperty("ID").GetString();
            using var recoveryMessage = await mailClient.GetFromJsonAsync<JsonDocument>($"/api/v1/message/{recoveryMessageId}");
            Assert.NotNull(recoveryMessage);
            var recoveryBody = recoveryMessage.RootElement.GetProperty("Text").GetString();
            Assert.NotNull(recoveryBody);
            var resetCode = recoveryBody.Split('\n').Single(line => line.StartsWith("Reset code: ", StringComparison.Ordinal))["Reset code: ".Length..].Trim();
            const string newPassword = "Changed-password-982!";
            using var reset = await recoveryClient.PostAsJsonAsync("/api/v1/auth/reset-password", new { userId = user.Id, token = resetCode, password = newPassword });
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
            using var newLogin = await recoveryClient.PostAsJsonAsync("/api/v1/auth/login", new { email, password = newPassword });
            Assert.Equal(HttpStatusCode.NoContent, newLogin.StatusCode);
        }
        finally
        {
            if (companyId.HasValue)
            {
                var enquiries = await database.ProjectEnquiries.Where(x => x.CompanyId == companyId.Value).ToListAsync();
                database.ProjectEnquiries.RemoveRange(enquiries);
                await database.SaveChangesAsync();
                var company = await database.Companies.FindAsync(companyId.Value);
                if (company is not null) { database.Companies.Remove(company); await database.SaveChangesAsync(); }
            }
            var user = await users.FindByEmailAsync(email);
            if (user is not null)
            {
                await database.Entry(user).ReloadAsync();
                Assert.True((await users.DeleteAsync(user)).Succeeded);
            }
        }
    }
}
