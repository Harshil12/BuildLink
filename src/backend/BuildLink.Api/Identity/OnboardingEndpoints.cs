using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
namespace BuildLink.Api.Identity;
public static class OnboardingEndpoints
{
    public static void MapOnboardingEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/account/onboarding", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var item = await db.AccountOnboarding.AsNoTracking().Where(x => x.UserId == userId)
                .Select(x => new OnboardingResponse(x.IntendedUse, x.City, x.IsComplete, x.Version)).SingleOrDefaultAsync(ct);
            return item is null ? Results.NotFound() : Results.Ok(item);
        }).RequireAuthorization();
        app.MapPut("/api/v1/account/onboarding", async (OnboardingInput input, ClaimsPrincipal principal, HttpContext context,
            IAntiforgery antiforgery, BuildLinkDbContext db, CancellationToken ct) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            if (input.IntendedUse is not ("Professional" or "Company" or "Client") ||
                string.IsNullOrWhiteSpace(input.City) || input.City.Length > 100) return Results.BadRequest();
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var item = await db.AccountOnboarding.SingleOrDefaultAsync(x => x.UserId == userId, ct);
            if (item is null)
            {
                if (input.Version.HasValue) return Results.Conflict();
                item = new AccountOnboarding { UserId = userId, IntendedUse = input.IntendedUse, City = input.City.Trim(), Version = Guid.NewGuid() };
                db.AccountOnboarding.Add(item);
            }
            else if (item.Version != input.Version) return Results.Conflict();
            item.IntendedUse = input.IntendedUse; item.City = input.City.Trim(); item.IsComplete = input.IsComplete; item.Version = Guid.NewGuid();
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Results.Conflict(); }
            return Results.Ok(new OnboardingResponse(item.IntendedUse, item.City, item.IsComplete, item.Version));
        }).RequireAuthorization();
    }
}
public sealed record OnboardingInput(string IntendedUse, string City, bool IsComplete, Guid? Version);
public sealed record OnboardingResponse(string IntendedUse, string City, bool IsComplete, Guid Version);
