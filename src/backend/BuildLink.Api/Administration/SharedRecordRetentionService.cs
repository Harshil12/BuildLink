using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Administration;

public sealed class SharedRecordRetentionService(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<SharedRecordRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var kind in new[] { "applications", "enquiries", "audit" })
            {
                var settings = SharedRetentionSettings.Read(configuration, kind);
                if (!settings.Requested) continue;
                if (!settings.Days.HasValue) { logger.LogWarning("Retention for {Kind} requires an explicit period of 1 to 36500 days.", kind); continue; }
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await ProcessBatchAsync(scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(), kind, settings.Days.Value, DateTime.UtcNow, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception) { logger.LogWarning("Retention for {Kind} could not run and will be retried.", kind); }
            }
        }
    }

    public static async Task<int> ProcessBatchAsync(BuildLinkDbContext db, string kind, int days, DateTime nowUtc, CancellationToken ct)
    {
        if (days is < 1 or > 36500 || nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentOutOfRangeException(nameof(days));
        if (kind is not ("applications" or "enquiries" or "audit")) throw new ArgumentException("Unknown retention category.", nameof(kind));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RetentionHoldLock.AcquireAsync(db, ct);
        var cutoff = nowUtc.AddDays(-days);
        List<Guid> ids;
        if (kind == "applications")
            ids = await db.JobApplications.AsNoTracking().Where(x => !x.RetentionHeld && !db.AccountRetentionHolds.Any(hold => hold.UserId == x.UserId || db.ApplicationStatusHistory.Any(h => h.ApplicationId == x.Id && h.ActorUserId == hold.UserId)) && (x.Status == "Rejected" || x.Status == "Withdrawn" || x.Status == "Hired") &&
                db.ApplicationStatusHistory.Where(h => h.ApplicationId == x.Id && h.Status == x.Status).Select(h => (DateTime?)h.ChangedAtUtc).Max() <= cutoff)
                .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => x.Id).Take(25).ToListAsync(ct);
        else if (kind == "enquiries")
            ids = await db.ProjectEnquiries.AsNoTracking().Where(x => !x.RetentionHeld && !db.AccountRetentionHolds.Any(hold => hold.UserId == x.SenderUserId || db.ProfessionalProfiles.IgnoreQueryFilters().Any(p => p.Id == x.ProfessionalProfileId && p.UserId == hold.UserId) || db.EnquiryStatusHistory.Any(h => h.EnquiryId == x.Id && h.ActorUserId == hold.UserId)) && x.Status == "Closed" &&
                db.EnquiryStatusHistory.Where(h => h.EnquiryId == x.Id && h.Status == "Closed").Select(h => (DateTime?)h.ChangedAtUtc).Max() <= cutoff)
                .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => x.Id).Take(25).ToListAsync(ct);
        else
            ids = await db.AuditLogs.AsNoTracking().Where(x => !x.RetentionHeld && !db.AccountRetentionHolds.Any(hold => hold.UserId == x.ActorUserId) && x.CreatedAtUtc <= cutoff)
                .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Select(x => x.Id).Take(25).ToListAsync(ct);
        var completed = 0;
        foreach (var id in ids)
        {
            if (kind == "applications")
            {
                var item = await db.JobApplications.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null || item.RetentionHeld || item.Status is not ("Rejected" or "Withdrawn" or "Hired")) continue;
                var lastTerminal = await db.ApplicationStatusHistory.Where(x => x.ApplicationId == id && x.Status == item.Status).MaxAsync(x => (DateTime?)x.ChangedAtUtc, ct);
                if (lastTerminal is null || lastTerminal > cutoff) continue;
                db.JobApplications.Remove(item);
            }
            else if (kind == "enquiries")
            {
                var item = await db.ProjectEnquiries.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null || item.RetentionHeld || item.Status != "Closed") continue;
                var lastClosed = await db.EnquiryStatusHistory.Where(x => x.EnquiryId == id && x.Status == "Closed").MaxAsync(x => (DateTime?)x.ChangedAtUtc, ct);
                if (lastClosed is null || lastClosed > cutoff) continue;
                db.ProjectEnquiries.Remove(item);
            }
            else
            {
                var item = await db.AuditLogs.SingleOrDefaultAsync(x => x.Id == id, ct);
                if (item is null || item.RetentionHeld || item.CreatedAtUtc > cutoff) continue;
                db.AuditLogs.Remove(item);
            }
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = "system:retention", Action = "retention.record_removed", ResourceType = kind,
                ResourceId = id.ToString(), Detail = $"Configured retention period: {days} days.", CreatedAtUtc = nowUtc });
            try { await db.SaveChangesAsync(ct); completed++; }
            catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
        }
        await transaction.CommitAsync(ct);
        return completed;
    }
}

public sealed record SharedRetentionSettings(bool Requested, int? Days)
{
    public static SharedRetentionSettings Read(IConfiguration configuration, string kind)
    {
        var section = "SharedRetention:" + kind + ":";
        var requested = bool.TryParse(configuration[section + "Enabled"], out var enabled) && enabled;
        var days = int.TryParse(configuration[section + "Days"], out var value) && value is >= 1 and <= 36500 ? value : (int?)null;
        return new SharedRetentionSettings(requested, days);
    }
}
