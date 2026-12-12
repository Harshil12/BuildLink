using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Identity;

public sealed class DeletionJournalReconciliationService(IServiceScopeFactory scopes, IDeletionJournal journal, ILogger<DeletionJournalReconciliationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!journal.IsConfigured) continue;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<BuildLinkDbContext>();
                await ReconcileOnceAsync(db, journal, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception) { logger.LogWarning("Deletion journal reconciliation failed; it will retry."); }
        }
    }

    public static async Task<int> ReconcileOnceAsync(BuildLinkDbContext db, IDeletionJournal journal, CancellationToken ct)
    {
        var prepared = await journal.PreparedAsync(ct);
        var committed = await db.DeletionCleanupReceipts.AsNoTracking().Where(x => prepared.Contains(x.RequestId)).Select(x => x.RequestId).ToListAsync(ct);
        foreach (var id in committed) await journal.MarkCommittedAsync(id, ct);
        return committed.Count;
    }
}
