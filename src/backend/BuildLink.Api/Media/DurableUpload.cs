using BuildLink.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildLink.Api.Media;

// The session lock spans the durable intent, object write and database commit.
// A worker takes the same advisory lock before removing abandoned objects.
public sealed class DurableUpload : IAsyncDisposable
{
    private readonly BuildLinkDbContext db;
    private readonly StorageUploadIntent intent;
    private DurableUpload(BuildLinkDbContext db, StorageUploadIntent intent) { this.db = db; this.intent = intent; }

    public static async Task<DurableUpload> BeginAsync(BuildLinkDbContext db, string key, string ownerUserId, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        var locked = false; var ownerLocked = false;
        var ownerKey = "account-upload:" + ownerUserId;
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock_shared(hashtextextended({ownerKey}, 0))", ct);
            ownerLocked = true;
            if (!await db.Users.AsNoTracking().AnyAsync(x => x.Id == ownerUserId, ct)) throw new UnauthorizedAccessException("Account is unavailable.");
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_lock(hashtextextended({key}, 0))", ct);
            locked = true;
            var intent = new StorageUploadIntent { Id = Guid.NewGuid(), StorageKey = key, OwnerUserId = ownerUserId, CreatedAtUtc = DateTime.UtcNow };
            db.StorageUploadIntents.Add(intent);
            await db.SaveChangesAsync(ct);
            return new DurableUpload(db, intent);
        }
        catch
        {
            try { if (locked) await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock(hashtextextended({key}, 0))", CancellationToken.None); }
            finally
            {
                try { if (ownerLocked) await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock_shared(hashtextextended({ownerKey}, 0))", CancellationToken.None); }
                finally { await db.Database.CloseConnectionAsync(); }
            }
            throw;
        }
    }

    // Call before saving the new file record, so both changes commit atomically.
    public void Complete() => db.StorageUploadIntents.Remove(intent);

    public async ValueTask DisposeAsync()
    {
        try { await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock(hashtextextended({intent.StorageKey}, 0))", CancellationToken.None); }
        finally
        {
            try { var ownerKey = "account-upload:" + intent.OwnerUserId; await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_unlock_shared(hashtextextended({ownerKey}, 0))", CancellationToken.None); }
            finally { await db.Database.CloseConnectionAsync(); }
        }
    }
}
