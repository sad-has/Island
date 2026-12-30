using System.IO;
using Island.Modules.Clipboard.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Island.Modules.Clipboard.Services;

/// <summary>
/// Parameterized SQLite repository used strictly when the user enables clipboard persistence.
/// </summary>
public sealed class SqliteClipboardStorageService : IClipboardStorageService
{
    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly ILogger<SqliteClipboardStorageService> _logger;
    private readonly SemaphoreSlim _schemaLock = new(1, 1);
    private bool _schemaInitialized;

    public SqliteClipboardStorageService(ILogger<SqliteClipboardStorageService> logger, string? storageDirectory = null)
    {
        _logger = logger;
        var baseDir = storageDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ISLAND");
        _databasePath = Path.Combine(baseDir, "clipboard.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();
    }

    public async Task<IReadOnlyList<ClipboardEntry>> LoadAsync(int capacity, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_databasePath))
        {
            return [];
        }

        await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
        var entries = new List<ClipboardEntry>();

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, kind, text_content, preview_text, image_png, image_width, image_height, content_hash, captured_at_ticks, is_pinned
            FROM clipboard_entries
            ORDER BY is_pinned DESC, captured_at_ticks DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(capacity, 5, 200));

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            entries.Add(new ClipboardEntry
            {
                Id = reader.GetString(0),
                Kind = (ClipboardEntryKind)reader.GetInt32(1),
                TextContent = reader.IsDBNull(2) ? null : reader.GetString(2),
                PreviewText = reader.GetString(3),
                ImagePngBytes = reader.IsDBNull(4) ? null : (byte[])reader[4],
                ImageWidth = reader.GetInt32(5),
                ImageHeight = reader.GetInt32(6),
                ContentHash = reader.GetString(7),
                CapturedAt = new DateTimeOffset(reader.GetInt64(8), TimeSpan.Zero),
                IsPinned = reader.GetInt32(9) == 1
            });
        }

        return entries;
    }

    public async Task UpsertAsync(ClipboardEntry entry, CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO clipboard_entries (id, kind, text_content, preview_text, image_png, image_width, image_height, content_hash, captured_at_ticks, is_pinned)
            VALUES ($id, $kind, $text, $preview, $png, $width, $height, $hash, $ticks, $pinned)
            ON CONFLICT(id) DO UPDATE SET
                captured_at_ticks = excluded.captured_at_ticks,
                is_pinned = excluded.is_pinned;
            """;
        cmd.Parameters.AddWithValue("$id", entry.Id);
        cmd.Parameters.AddWithValue("$kind", (int)entry.Kind);
        cmd.Parameters.AddWithValue("$text", (object?)entry.TextContent ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$preview", entry.PreviewText);
        cmd.Parameters.AddWithValue("$png", (object?)entry.ImagePngBytes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$width", entry.ImageWidth);
        cmd.Parameters.AddWithValue("$height", entry.ImageHeight);
        cmd.Parameters.AddWithValue("$hash", entry.ContentHash);
        cmd.Parameters.AddWithValue("$ticks", entry.CapturedAt.UtcTicks);
        cmd.Parameters.AddWithValue("$pinned", entry.IsPinned ? 1 : 0);

        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_databasePath))
        {
            return;
        }

        await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM clipboard_entries WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearUnpinnedAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_databasePath))
        {
            return;
        }

        await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM clipboard_entries WHERE is_pinned = 0;";
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task WipeAllAsync(CancellationToken cancellationToken = default)
    {
        _schemaInitialized = false;
        if (File.Exists(_databasePath))
        {
            try
            {
                File.Delete(_databasePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not delete clipboard database file.");
            }
        }

        return Task.CompletedTask;
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_schemaInitialized)
        {
            return;
        }

        await _schemaLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_schemaInitialized)
            {
                return;
            }

            var dir = Path.GetDirectoryName(_databasePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS clipboard_entries (
                    id TEXT PRIMARY KEY,
                    kind INTEGER NOT NULL,
                    text_content TEXT NULL,
                    preview_text TEXT NOT NULL,
                    image_png BLOB NULL,
                    image_width INTEGER NOT NULL,
                    image_height INTEGER NOT NULL,
                    content_hash TEXT NOT NULL,
                    captured_at_ticks INTEGER NOT NULL,
                    is_pinned INTEGER NOT NULL DEFAULT 0
                );
                """;
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            _schemaInitialized = true;
        }
        finally
        {
            _schemaLock.Release();
        }
    }
}
