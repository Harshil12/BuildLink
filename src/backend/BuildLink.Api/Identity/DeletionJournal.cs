using Npgsql;
using System.Security.Cryptography;
using System.Text.Json;

namespace BuildLink.Api.Identity;

public interface IDeletionJournal
{
    bool IsConfigured { get; }
    Task PrepareAsync(Guid requestId, string userId, IReadOnlyCollection<string> keys, CancellationToken ct);
    Task MarkCommittedAsync(Guid requestId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> PreparedAsync(CancellationToken ct);
    Task<CommittedDeletion?> FindCommittedAsync(Guid requestId, CancellationToken ct);
    Task<DeletionJournalPage> ListCommittedAsync(DateTimeOffset? after, int page, CancellationToken ct);
    Task<PreparedDeletionJournalPage> ListPreparedAsync(int page, CancellationToken ct);
    Task<int> CountPreparedAsync(CancellationToken ct);
}

public sealed record CommittedDeletion(Guid RequestId, string UserId, string[] StorageKeys, DateTime CommittedAtUtc);
public sealed record DeletionJournalEntry(Guid RequestId, DateTime CommittedAtUtc, int FileCount);
public sealed record DeletionJournalPage(IReadOnlyList<DeletionJournalEntry> Items, int Page, int PageSize, long Total);
public sealed record PreparedDeletionJournalEntry(Guid RequestId, DateTime PreparedAtUtc, int FileCount);
public sealed record PreparedDeletionJournalPage(IReadOnlyList<PreparedDeletionJournalEntry> Items, int Page, int PageSize, long Total);

// The journal database must be backed up and protected independently of the application database.
// A prepared record is deliberately not evidence that account deletion committed.
public sealed class PostgresDeletionJournal(IConfiguration configuration, IHostEnvironment environment) : IDeletionJournal
{
    private string? Connection => configuration["DeletionJournal:ConnectionString"];
    public bool IsConfigured
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Connection) || SigningKey() is null) return false;
            try
            {
                var journal = new NpgsqlConnectionStringBuilder(Connection);
                var primary = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("BuildLink") ?? "");
                if (string.IsNullOrWhiteSpace(journal.Host) || string.IsNullOrWhiteSpace(journal.Database) || string.IsNullOrWhiteSpace(journal.Username)) return false;
                if (string.Equals(journal.Host, primary.Host, StringComparison.OrdinalIgnoreCase) && journal.Port == primary.Port &&
                    string.Equals(journal.Database, primary.Database, StringComparison.OrdinalIgnoreCase)) return false;
                return environment.IsDevelopment() || journal.SslMode == SslMode.VerifyFull;
            }
            catch (ArgumentException) { return false; }
        }
    }

    private byte[]? SigningKey()
    {
        try { var key = Convert.FromBase64String(configuration["DeletionJournal:SigningKey"] ?? ""); return key.Length == 32 ? key : null; }
        catch (FormatException) { return null; }
    }

    private sealed record JournalRow(Guid Id, string UserId, string[] Keys, string State, DateTime PreparedAt, DateTime? CommittedAt, byte[] Signature);
    private byte[] Sign(JournalRow row)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { row.Id, row.UserId, Keys = row.Keys.Order(StringComparer.Ordinal).ToArray(), row.State, row.PreparedAt, row.CommittedAt });
        return HMACSHA256.HashData(SigningKey() ?? throw new InvalidOperationException("Journal signing key unavailable."), payload);
    }
    private JournalRow Validate(JournalRow row)
    {
        if (!CryptographicOperations.FixedTimeEquals(Sign(row), row.Signature)) throw new InvalidOperationException("Deletion journal integrity validation failed.");
        return row;
    }
    private static DateTime Timestamp() { var now = DateTime.UtcNow; return new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc); }
    private static JournalRow ReadRow(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1), reader.GetFieldValue<string[]>(2), reader.GetString(3), reader.GetDateTime(4), reader.IsDBNull(5) ? null : reader.GetDateTime(5), reader.GetFieldValue<byte[]>(6));

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("An independent deletion journal is not configured.");
        var connection = new NpgsqlConnection(Connection);
        try
        {
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("""
                CREATE TABLE IF NOT EXISTS buildlink_deletion_journal_v2 (
                  request_id uuid PRIMARY KEY, user_id text NOT NULL, storage_keys text[] NOT NULL,
                  state text NOT NULL CHECK (state IN ('prepared','committed')),
                  prepared_at timestamptz NOT NULL, committed_at timestamptz NULL, checked_at timestamptz NULL, signature bytea NOT NULL)
                """, connection);
            await command.ExecuteNonQueryAsync(ct);
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    public async Task PrepareAsync(Guid requestId, string userId, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        JournalRow? existing = null;
        await using (var read = new NpgsqlCommand("SELECT request_id,user_id,storage_keys,state,prepared_at,committed_at,signature FROM buildlink_deletion_journal_v2 WHERE request_id=@id FOR UPDATE", connection, transaction))
        {
            read.Parameters.AddWithValue("id", requestId); await using var reader = await read.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct)) existing = Validate(ReadRow(reader));
        }
        if (existing is not null && (existing.State != "prepared" || existing.UserId != userId)) throw new InvalidOperationException("Deletion journal record conflicts with an existing record.");
        var allKeys = (existing?.Keys ?? []).Concat(keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var row = new JournalRow(requestId, userId, allKeys, "prepared", Timestamp(), null, []);
        var sql = existing is null ? """
            INSERT INTO buildlink_deletion_journal_v2 (request_id,user_id,storage_keys,state,prepared_at,signature)
            VALUES (@id,@user,@keys,'prepared',@time,@signature)
            ON CONFLICT (request_id) DO NOTHING
            RETURNING request_id
            """ : """
            UPDATE buildlink_deletion_journal_v2 SET storage_keys=@keys, prepared_at=@time, signature=@signature
            WHERE request_id=@id AND user_id=@user AND state='prepared' RETURNING request_id
            """;
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("id", row.Id); command.Parameters.AddWithValue("user", row.UserId); command.Parameters.AddWithValue("keys", row.Keys);
        command.Parameters.AddWithValue("time", row.PreparedAt); command.Parameters.AddWithValue("signature", Sign(row));
        if (await command.ExecuteScalarAsync(ct) is null) throw new InvalidOperationException("Deletion journal record conflicts with an existing record.");
        await transaction.CommitAsync(ct);
    }

    public async Task MarkCommittedAsync(Guid requestId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        JournalRow row;
        await using (var read = new NpgsqlCommand("SELECT request_id,user_id,storage_keys,state,prepared_at,committed_at,signature FROM buildlink_deletion_journal_v2 WHERE request_id=@id FOR UPDATE", connection, transaction))
        {
            read.Parameters.AddWithValue("id", requestId); await using var reader = await read.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new InvalidOperationException("Deletion journal record is missing.");
            row = Validate(ReadRow(reader));
        }
        if (row.State == "committed") { await transaction.CommitAsync(ct); return; }
        row = row with { State = "committed", CommittedAt = Timestamp() };
        await using var command = new NpgsqlCommand("UPDATE buildlink_deletion_journal_v2 SET state='committed', committed_at=@time, signature=@signature WHERE request_id=@id", connection, transaction);
        command.Parameters.AddWithValue("id", requestId); command.Parameters.AddWithValue("time", row.CommittedAt!.Value); command.Parameters.AddWithValue("signature", Sign(row));
        await command.ExecuteNonQueryAsync(ct); await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> PreparedAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            UPDATE buildlink_deletion_journal_v2 SET checked_at=now()
            WHERE request_id IN (SELECT request_id FROM buildlink_deletion_journal_v2 WHERE state='prepared'
              ORDER BY checked_at NULLS FIRST, prepared_at LIMIT 100 FOR UPDATE SKIP LOCKED)
            RETURNING request_id
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(ct); var ids = new List<Guid>();
        while (await reader.ReadAsync(ct)) ids.Add(reader.GetGuid(0));
        return ids;
    }

    public async Task<CommittedDeletion?> FindCommittedAsync(Guid requestId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT request_id,user_id,storage_keys,state,prepared_at,committed_at,signature FROM buildlink_deletion_journal_v2 WHERE request_id=@id AND state='committed' AND committed_at IS NOT NULL", connection);
        command.Parameters.AddWithValue("id", requestId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var row = Validate(ReadRow(reader));
        return new CommittedDeletion(row.Id, row.UserId, row.Keys, row.CommittedAt!.Value);
    }

    public async Task<int> CountPreparedAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT count(*)::int FROM buildlink_deletion_journal_v2 WHERE state='prepared'", connection);
        return (int)(await command.ExecuteScalarAsync(ct) ?? 0);
    }

    public async Task<PreparedDeletionJournalPage> ListPreparedAsync(int page, CancellationToken ct)
    {
        if (page is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(page));
        const int pageSize = 25;
        await using var connection = await OpenAsync(ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM buildlink_deletion_journal_v2 WHERE state='prepared'", connection);
        var total = (long)(await count.ExecuteScalarAsync(ct) ?? 0L);
        await using var command = new NpgsqlCommand("SELECT request_id,user_id,storage_keys,state,prepared_at,committed_at,signature FROM buildlink_deletion_journal_v2 WHERE state='prepared' ORDER BY prepared_at,request_id OFFSET @offset LIMIT @limit", connection);
        command.Parameters.AddWithValue("offset", (page - 1) * pageSize); command.Parameters.AddWithValue("limit", pageSize);
        await using var reader = await command.ExecuteReaderAsync(ct); var items = new List<PreparedDeletionJournalEntry>();
        while (await reader.ReadAsync(ct)) { var row = Validate(ReadRow(reader)); items.Add(new PreparedDeletionJournalEntry(row.Id, row.PreparedAt, row.Keys.Length)); }
        return new PreparedDeletionJournalPage(items, page, pageSize, total);
    }

    public async Task<DeletionJournalPage> ListCommittedAsync(DateTimeOffset? after, int page, CancellationToken ct)
    {
        if (page is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(page));
        const int pageSize = 25;
        await using var connection = await OpenAsync(ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM buildlink_deletion_journal_v2 WHERE state='committed' AND committed_at > @after", connection);
        count.Parameters.AddWithValue("after", (after ?? DateTimeOffset.UnixEpoch).UtcDateTime);
        var total = (long)(await count.ExecuteScalarAsync(ct) ?? 0L);
        await using var command = new NpgsqlCommand("SELECT request_id,user_id,storage_keys,state,prepared_at,committed_at,signature FROM buildlink_deletion_journal_v2 WHERE state='committed' AND committed_at > @after ORDER BY committed_at,request_id OFFSET @offset LIMIT @limit", connection);
        command.Parameters.AddWithValue("after", (after ?? DateTimeOffset.UnixEpoch).UtcDateTime);
        command.Parameters.AddWithValue("offset", (page - 1) * pageSize); command.Parameters.AddWithValue("limit", pageSize);
        await using var reader = await command.ExecuteReaderAsync(ct); var items = new List<DeletionJournalEntry>();
        while (await reader.ReadAsync(ct)) { var row = Validate(ReadRow(reader)); items.Add(new DeletionJournalEntry(row.Id, row.CommittedAt!.Value, row.Keys.Length)); }
        return new DeletionJournalPage(items, page, pageSize, total);
    }
}
