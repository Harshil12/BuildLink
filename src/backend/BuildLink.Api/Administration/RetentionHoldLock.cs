using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Administration;

// Held until the current PostgreSQL transaction ends. Hold placement and retention
// removal use the same lock so a newly committed hold cannot race a removal.
public static class RetentionHoldLock
{
    public static Task AcquireAsync(BuildLinkDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7394101267081108)", ct);
}
