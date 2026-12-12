using System.Security.Claims;
using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Identity;

public static class AccountSummaryEndpoints
{
    public static void MapAccountSummaryEndpoints(this WebApplication app)
    {
        app.MapGet("/api/v1/account/summary", async (ClaimsPrincipal principal, BuildLinkDbContext db, CancellationToken ct) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var applications = await db.JobApplications.CountAsync(x => x.UserId == userId && x.Status != "Withdrawn", ct);
            var sentEnquiries = await db.ProjectEnquiries.CountAsync(x => x.SenderUserId == userId && x.Status != "Closed", ct);
            var receivedEnquiries = await db.ProjectEnquiries.CountAsync(x => x.Status != "Closed" &&
                (db.ProfessionalProfiles.Any(p => p.Id == x.ProfessionalProfileId && p.UserId == userId) ||
                 db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator"))), ct);
            var unreadNotifications = await db.Notifications.CountAsync(x => x.UserId == userId && !x.IsRead, ct);
            var savedJobs = await db.SavedJobs.CountAsync(x => x.UserId == userId, ct);
            var savedProfessionals = await db.SavedProfessionals.CountAsync(x => x.UserId == userId, ct);
            var savedCompanies = await db.SavedCompanies.CountAsync(x => x.UserId == userId, ct);
            var companyJobs = await db.JobListings.CountAsync(x => x.IsPublished && !x.IsSuppressed && db.Companies.Any(c => c.Id == x.CompanyId && c.IsPublished && !c.IsSuppressed) &&
                db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator" || m.Role == "Recruiter")), ct);
            var companyApplications = await (from application in db.JobApplications join job in db.JobListings on application.JobId equals job.Id
                where application.Status != "Withdrawn" && db.CompanyMembers.Any(m => m.CompanyId == job.CompanyId && m.UserId == userId && (m.Role == "Owner" || m.Role == "Administrator" || m.Role == "Recruiter"))
                select application.Id).CountAsync(ct);
            return Results.Ok(new AccountSummary(applications, sentEnquiries, receivedEnquiries, unreadNotifications, savedJobs, savedProfessionals, savedCompanies, companyJobs, companyApplications));
        }).RequireAuthorization();
    }
}
public sealed record AccountSummary(int Applications, int OpenSentEnquiries, int OpenReceivedEnquiries, int UnreadNotifications, int SavedJobs, int SavedProfessionals, int SavedCompanies, int CompanyJobs, int CompanyApplications);
