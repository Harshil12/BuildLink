using BuildLink.Api.Data;

namespace BuildLink.Api.Verification;

public static class VerificationAccess
{
    public static IQueryable<VerificationRequest> ForUser(BuildLinkDbContext db, string? userId) =>
        db.VerificationRequests.Where(x => userId != null && (x.UserId == userId ||
            (x.UserId == null && x.CompanyId != null && db.CompanyMembers.Any(m => m.CompanyId == x.CompanyId && m.UserId == userId && m.Role == "Owner"))));
}
