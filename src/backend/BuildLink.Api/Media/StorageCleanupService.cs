using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using BuildLink.Api.Administration;

namespace BuildLink.Api.Media;

public sealed class StorageCleanupService(IServiceScopeFactory scopes, ILogger<StorageCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
                var storage = scope.ServiceProvider.GetRequiredService<IObjectStorage>();
                if (!storage.IsConfigured) continue;
                await ProcessBatchAsync(db, storage, logger, stoppingToken);
                await ProcessAbandonedUploadsAsync(db, storage, logger, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Object storage cleanup could not run."); }
        }
    }

    public static async Task ProcessAbandonedUploadsAsync(BuildLinkDbContext db, IObjectStorage storage, ILogger logger, CancellationToken ct)
    {
        if (!storage.IsConfigured) return;
        var candidates = await db.StorageUploadIntents.AsNoTracking()
            .Where(x => x.OwnerUserId == null || !db.AccountRetentionHolds.Any(hold => hold.UserId == x.OwnerUserId))
            .OrderBy(x => x.Attempts).ThenBy(x => x.CreatedAtUtc).Take(25).Select(x => new { x.Id, x.StorageKey }).ToListAsync(ct);
        foreach (var candidate in candidates)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = "SELECT pg_try_advisory_xact_lock(hashtextextended(@key, 0))";
            var parameter = command.CreateParameter(); parameter.ParameterName = "key"; parameter.Value = candidate.StorageKey; command.Parameters.Add(parameter);
            if (await command.ExecuteScalarAsync(ct) is not true) continue;
            var intent = await db.StorageUploadIntents.SingleOrDefaultAsync(x => x.Id == candidate.Id, ct);
            if (intent is null) continue;
            if (intent.OwnerUserId is not null && await db.AccountRetentionHolds.AnyAsync(x => x.UserId == intent.OwnerUserId, ct)) continue;
            try { await storage.DeleteAsync(intent.StorageKey, ct); db.StorageUploadIntents.Remove(intent); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                intent.Attempts++;
                logger.LogWarning("Abandoned upload cleanup failed; it will be retried.");
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
    }

    public static async Task ProcessBatchAsync(BuildLinkDbContext db, IObjectStorage storage, ILogger logger, CancellationToken ct)
    {
        if (!storage.IsConfigured) return;
        var pending = await db.StorageDeletions.AsNoTracking()
            .Where(x => x.OwnerUserId == null || !db.AccountRetentionHolds.Any(hold => hold.UserId == x.OwnerUserId))
            .Where(x => x.VerificationRequestId == null || !db.VerificationRequests.Any(request => request.Id == x.VerificationRequestId &&
                (request.RetentionHeld || db.AccountRetentionHolds.Any(hold => hold.UserId == request.UserId))))
            .OrderBy(x => x.Attempts).ThenBy(x => x.CreatedAtUtc).Select(x => x.Id).Take(25).ToListAsync(ct);
        foreach (var id in pending)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RetentionHoldLock.AcquireAsync(db, ct);
            var item = await db.StorageDeletions.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item is null) continue;
            if (item.OwnerUserId is not null && await db.AccountRetentionHolds.AnyAsync(hold => hold.UserId == item.OwnerUserId, ct)) continue;
            if (item.VerificationRequestId is not null && await db.VerificationRequests.AnyAsync(request => request.Id == item.VerificationRequestId &&
                (request.RetentionHeld || db.AccountRetentionHolds.Any(hold => hold.UserId == request.UserId)), ct)) continue;
            try { await storage.DeleteAsync(item.StorageKey, ct); db.StorageDeletions.Remove(item); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                item.Attempts++;
                logger.LogWarning("Object storage cleanup failed; it will be retried.");
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
    }
}

public static class StorageCleanup
{
    public static void ScheduleStorageDeletion(this BuildLinkDbContext db, string key, Guid? deletionRequestId = null, Guid? verificationRequestId = null, string? ownerUserId = null) =>
        db.StorageDeletions.Add(new StorageDeletion { Id = Guid.NewGuid(), StorageKey = key, CreatedAtUtc = DateTime.UtcNow, DeletionRequestId = deletionRequestId, VerificationRequestId = verificationRequestId, OwnerUserId = ownerUserId });
}
