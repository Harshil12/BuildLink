using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace BuildLink.IntegrationTests;

public sealed class AuthenticationTests
{
    [Fact]
    public async Task TokenRequestsHaveAnIndependentBoundedRateLimit()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        for (var i = 0; i < 60; i++)
        {
            using var token = await client.GetAsync("/api/v1/auth/csrf");
            Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        }
        using var limitedToken = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedToken.StatusCode);
        for (var i = 0; i < 10; i++)
        {
            using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "example@example.invalid", password = "not-a-password" });
            Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        }
        using var limitedLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "example@example.invalid", password = "not-a-password" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedLogin.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:BuildLink", "Host=localhost;Database=unused;Username=unused;Password=unused");
        });

    [Fact]
    public async Task OpenApiDocumentIncludesVersionedEndpoints()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var document = await client.GetFromJsonAsync<JsonDocument>("/api/v1/openapi/v1.json");
        Assert.NotNull(document);
        Assert.True(document.RootElement.GetProperty("paths").TryGetProperty("/api/v1/skills/page", out _));
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/v1/professional-profile/me").GetProperty("get").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/api/v1/skills/page").GetProperty("get").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/v1/skills/page").GetProperty("get").GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _));
        var admin = paths.GetProperty("/api/v1/admin/categories").GetProperty("get");
        Assert.True(admin.TryGetProperty("security", out _));
        Assert.True(admin.GetProperty("responses").TryGetProperty("403", out _));
        foreach (var path in new[] { "/api/v1/jobs", "/api/v1/companies", "/api/v1/portfolio-projects/page", "/api/v1/enquiries/{box}/page" })
            Assert.True(paths.GetProperty(path).GetProperty("get").GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _), path);
        foreach (var path in new[] { "/api/v1/verification-requests", "/api/v1/admin/verification-requests/{id}/retention-hold", "/api/v1/admin/verification-requests/{id}/registration-redaction" })
        {
            var operation = paths.GetProperty(path).GetProperty("post");
            Assert.True(operation.GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _), path);
            Assert.True(operation.GetProperty("responses").TryGetProperty("409", out _), path);
        }
        var transfer = paths.GetProperty("/api/v1/companies/{companyId}/ownership-transfer").GetProperty("post");
        Assert.True(transfer.GetProperty("responses").GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _));
        Assert.True(transfer.GetProperty("responses").TryGetProperty("409", out _));
        foreach (var path in new[] { "/api/v1/account/resumes/{id}", "/api/v1/portfolio-media/{id}", "/api/v1/portfolio-projects/{id}" })
        {
            var responses = paths.GetProperty(path).GetProperty("delete").GetProperty("responses");
            Assert.True(responses.TryGetProperty("204", out _), path);
            Assert.True(responses.TryGetProperty("409", out _), path);
        }
    }

    [Fact]
    public async Task LoginWithoutAntiforgeryTokenIsRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "example@example.invalid", password = "not-a-password" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(400, problem.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task EmailVerificationWithoutAntiforgeryTokenIsRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { userId = "example", token = "example" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RegistrationWithoutAntiforgeryTokenIsRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.PostAsJsonAsync("/api/v1/auth/register", new { email = "example@example.invalid", password = "A-long-test-password-42!" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousLogoutIsRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousProfileAccessIsRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.GetAsync("/api/v1/professional-profile/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousAdministratorAccessIsRejected()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.GetAsync("/api/v1/admin/categories");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CsrfEndpointIssuesSecureCookieAndNonCacheableToken()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("token").GetString()));
    }

}
