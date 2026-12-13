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
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildLink.IntegrationTests;

[Collection("Postgres")]
public sealed class EmailFailureDatabaseTests
{
    [Fact]
    [Trait("Requires", "Postgres")]
    public async Task RecoveryDoesNotRevealAccountExistenceWhenDeliveryFails()
    {
        var connection = Environment.GetEnvironmentVariable("BUILDLINK_TEST_DATABASE") ?? throw new InvalidOperationException("Set BUILDLINK_TEST_DATABASE to an isolated test database.");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development"); builder.UseSetting("ConnectionStrings:BuildLink", connection);
            builder.ConfigureServices(services => { services.RemoveAll<IAccountEmailSender>(); services.AddScoped<IAccountEmailSender, FailingSender>(); });
        });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(); await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = $"recovery-{Guid.NewGuid():N}@example.invalid";
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(user, "Example-password-483!")).Succeeded);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var csrf = await client.GetFromJsonAsync<JsonDocument>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!.RootElement.GetProperty("token").GetString());
        using var known = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email });
        using var unknown = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = $"unknown-{Guid.NewGuid():N}@example.invalid" });
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
    }

    private sealed class FailingSender : IAccountEmailSender
    {
        public bool IsConfigured => true;
        public Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken) => Task.FromException(new TimeoutException());
    }
}
