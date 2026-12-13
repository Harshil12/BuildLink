using BuildLink.Api.Data;
using BuildLink.Api.Administration;
using BuildLink.Api.Media;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Verification;

// Disabled unless an operator explicitly configures both the switch and a period.
public sealed class VerificationEvidenceRetentionService(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<VerificationEvidenceRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var settings = VerificationRetentionSettings.Read(configuration);
            if (!settings.Requested) continue;
            var days = settings.Days;
            if (!days.HasValue) { logger.LogWarning("Verification evidence retention requires an explicit period of 1 to 36500 days."); continue; }
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await ProcessBatchAsync(scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>(), days.Value, DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Verification evidence retention could not run; it will be retried."); }
        }
    }

    public static async Task<int> ProcessBatchAsync(BuildLinkDbContext db, int days, DateTime nowUtc, CancellationToken ct)
    {
        if (days is < 1 or > 36500 || nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentOutOfRangeException(nameof(days));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RetentionHoldLock.AcquireAsync(db, ct);
        var cutoff = nowUtc.AddDays(-days);
        var ids = await db.VerificationRequests.AsNoTracking()
            .Where(x => !x.RetentionHeld && !db.AccountRetentionHolds.Any(hold => hold.UserId == x.UserId) && (x.Status == "Rejected" || x.Status == "Revoked") && x.DecidedAtUtc != null && x.DecidedAtUtc <= cutoff &&
                db.VerificationDocuments.Any(document => document.VerificationRequestId == x.Id))
            .OrderBy(x => x.DecidedAtUtc).ThenBy(x => x.Id).Select(x => x.Id).Take(25).ToListAsync(ct);
        var completed = 0;
        foreach (var id in ids)
        {
            var request = await db.VerificationRequests.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (request is null || request.RetentionHeld || request.Status is not ("Rejected" or "Revoked") || request.DecidedAtUtc is null || request.DecidedAtUtc > cutoff) continue;
            var documents = await db.VerificationDocuments.Where(x => x.VerificationRequestId == id).ToListAsync(ct);
            if (documents.Count == 0) continue;
            foreach (var document in documents) { db.ScheduleStorageDeletion(document.StorageKey, verificationRequestId: request.Id); db.VerificationDocuments.Remove(document); }
            request.Version = Guid.NewGuid();
            db.AuditLogs.Add(new AuditLog { Id = Guid.NewGuid(), ActorUserId = "system:retention", Action = "verification.evidence_retention_queued",
                ResourceType = "VerificationRequest", ResourceId = id.ToString(), Detail = $"Evidence retention period: {days} days.", CreatedAtUtc = nowUtc });
            try { await db.SaveChangesAsync(ct); completed++; }
            catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
        }
        await transaction.CommitAsync(ct);
        return completed;
    }
}

public sealed record VerificationRetentionSettings(bool Requested, int? Days)
{
    public static VerificationRetentionSettings Read(IConfiguration configuration)
    {
        var requested = bool.TryParse(configuration["VerificationRetention:Enabled"], out var enabled) && enabled;
        var days = int.TryParse(configuration["VerificationRetention:Days"], out var value) && value is >= 1 and <= 36500 ? value : (int?)null;
        return new VerificationRetentionSettings(requested, days);
    }
}
