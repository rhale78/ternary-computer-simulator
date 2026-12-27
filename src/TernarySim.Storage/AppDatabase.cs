using Microsoft.Data.Sqlite;

namespace TernarySim.Storage;

public sealed record SnapshotInfo(long Id, string Name, string Note, DateTimeOffset Created, long Size, bool HasImage, string? PreviewText);

public sealed record DiagnosticEntry(DateTimeOffset Time, string Kind, string Json);

/// <summary>
/// Everything the application remembers besides the disk image. Each call uses a pooled connection of its own,
/// so any thread may call; SQLite's write-ahead log lets readers go on while one of them writes.
/// </summary>
public sealed class AppDatabase : IDisposable
{
    public const int MaxDiagnostics = 5000;

    /// <summary>Entry n takes the schema from version n to n + 1. Never edit a released one; add another.</summary>
    private static readonly Action<SqliteCommand>[] Migrations =
    [
        command => Run(command, """
        CREATE TABLE settings (key TEXT PRIMARY KEY, json TEXT NOT NULL) WITHOUT ROWID;
        CREATE TABLE layouts (hash TEXT PRIMARY KEY, json TEXT NOT NULL);
        CREATE TABLE progress (lesson TEXT PRIMARY KEY, json TEXT NOT NULL) WITHOUT ROWID;
        CREATE TABLE circuits (name TEXT PRIMARY KEY, json TEXT NOT NULL);
        CREATE TABLE debug_state (
            program TEXT PRIMARY KEY COLLATE NOCASE,
            watches TEXT NOT NULL,
            breakpoints TEXT NOT NULL);
        CREATE TABLE snapshots (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            name TEXT NOT NULL,
            note TEXT NOT NULL,
            created INTEGER NOT NULL,
            preview_text TEXT,
            preview_png BLOB,
            size INTEGER NOT NULL,
            data BLOB NOT NULL);
        CREATE TABLE bench (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            created INTEGER NOT NULL,
            program TEXT NOT NULL,
            configuration TEXT NOT NULL,
            json TEXT NOT NULL);
        CREATE INDEX bench_program ON bench (program, id);
        CREATE TABLE diagnostics (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            time INTEGER NOT NULL,
            kind TEXT NOT NULL,
            json TEXT NOT NULL);
        CREATE INDEX diagnostics_kind ON diagnostics (kind, id);
        """),
        DropUnusedTables,
    ];

    private readonly string _connectionString;

    public AppDatabase(string path)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();
        try
        {
            Migrate(full);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string? GetSetting(string key)
    {
        return Text("SELECT json FROM settings WHERE key = $key", ("$key", key));
    }

    public void SetSetting(string key, string json)
    {
        Execute("INSERT INTO settings (key, json) VALUES ($key, $json) ON CONFLICT (key) DO UPDATE SET json = excluded.json",
            ("$key", key), ("$json", json));
    }

    public bool DeleteSetting(string key)
    {
        return Execute("DELETE FROM settings WHERE key = $key", ("$key", key)) > 0;
    }

    public IReadOnlyDictionary<string, string> ListSettings()
    {
        return Pairs("SELECT key, json FROM settings ORDER BY key");
    }

    public long AddSnapshot(string name, string note, byte[] data, byte[]? previewPng = null, string? previewText = null, DateTimeOffset? created = null)
    {
        return (long)Scalar(
            """
            INSERT INTO snapshots (name, note, created, preview_text, preview_png, size, data)
            VALUES ($name, $note, $created, $text, $png, $size, $data) RETURNING id
            """,
            ("$name", name), ("$note", note), ("$created", (created ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds()),
            ("$text", previewText), ("$png", previewPng), ("$size", data.LongLength), ("$data", data))!;
    }

    /// <summary>Newest first, without the machine data.</summary>
    public IReadOnlyList<SnapshotInfo> ListSnapshots()
    {
        return Query("SELECT id, name, note, created, size, preview_png IS NOT NULL, preview_text FROM snapshots ORDER BY id DESC", ReadSnapshot);
    }

    public SnapshotInfo? GetSnapshot(long id)
    {
        return Query("SELECT id, name, note, created, size, preview_png IS NOT NULL, preview_text FROM snapshots WHERE id = $id",
            ReadSnapshot, ("$id", id)).FirstOrDefault();
    }

    public byte[]? GetSnapshotData(long id)
    {
        return Scalar("SELECT data FROM snapshots WHERE id = $id", ("$id", id)) as byte[];
    }

    public byte[]? GetSnapshotPreview(long id)
    {
        return Scalar("SELECT preview_png FROM snapshots WHERE id = $id", ("$id", id)) as byte[];
    }

    public bool UpdateSnapshot(long id, string name, string note)
    {
        return Execute("UPDATE snapshots SET name = $name, note = $note WHERE id = $id", ("$id", id), ("$name", name), ("$note", note)) > 0;
    }

    public bool DeleteSnapshot(long id)
    {
        return Execute("DELETE FROM snapshots WHERE id = $id", ("$id", id)) > 0;
    }

    /// <summary>Deletes all snapshots with this note except the newest ones.</summary>
    public int KeepNewestSnapshots(string note, int count)
    {
        return Execute(
            "DELETE FROM snapshots WHERE note = $note AND id NOT IN (SELECT id FROM snapshots WHERE note = $note ORDER BY id DESC LIMIT $count)",
            ("$note", note), ("$count", count));
    }

    /// <summary>Lesson id to progress JSON.</summary>
    public IReadOnlyDictionary<string, string> ListProgress()
    {
        return Pairs("SELECT lesson, json FROM progress ORDER BY lesson");
    }

    public void SetProgress(string lesson, string json)
    {
        Execute("INSERT INTO progress (lesson, json) VALUES ($lesson, $json) ON CONFLICT (lesson) DO UPDATE SET json = excluded.json",
            ("$lesson", lesson), ("$json", json));
    }

    public void ClearProgress()
    {
        Execute("DELETE FROM progress");
    }

    /// <summary>Adds entries and drops all but the newest <see cref="MaxDiagnostics"/>. Call it only with the user's consent.</summary>
    public void AddDiagnostics(IEnumerable<DiagnosticEntry> entries)
    {
        using SqliteConnection connection = Open();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using (SqliteCommand insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO diagnostics (time, kind, json) VALUES ($time, $kind, $json)";
            SqliteParameter time = insert.Parameters.Add("$time", SqliteType.Integer);
            SqliteParameter kind = insert.Parameters.Add("$kind", SqliteType.Text);
            SqliteParameter json = insert.Parameters.Add("$json", SqliteType.Text);
            foreach (DiagnosticEntry entry in entries)
            {
                time.Value = entry.Time.ToUnixTimeMilliseconds();
                kind.Value = entry.Kind;
                json.Value = entry.Json;
                insert.ExecuteNonQuery();
            }
        }
        using (SqliteCommand prune = connection.CreateCommand())
        {
            prune.Transaction = transaction;
            prune.CommandText = "DELETE FROM diagnostics WHERE id <= (SELECT id FROM diagnostics ORDER BY id DESC LIMIT 1 OFFSET $keep)";
            prune.Parameters.AddWithValue("$keep", MaxDiagnostics);
            prune.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>Newest first; a null kind means all.</summary>
    public IReadOnlyList<DiagnosticEntry> ListDiagnostics(string? kind, int limit)
    {
        return Query(
            "SELECT time, kind, json FROM diagnostics WHERE $kind IS NULL OR kind = $kind ORDER BY id DESC LIMIT $limit",
            reader => new DiagnosticEntry(Time(reader, 0), reader.GetString(1), reader.GetString(2)),
            ("$kind", kind), ("$limit", limit));
    }

    public void ClearDiagnostics()
    {
        Execute("DELETE FROM diagnostics");
    }

    /// <summary>Closes the pooled connections, which releases the file.</summary>
    public void Dispose()
    {
        using SqliteConnection connection = new(_connectionString);
        SqliteConnection.ClearPool(connection);
    }

    private static SnapshotInfo ReadSnapshot(SqliteDataReader reader)
    {
        return new SnapshotInfo(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), Time(reader, 3),
            reader.GetInt64(4), reader.GetBoolean(5), reader.IsDBNull(6) ? null : reader.GetString(6));
    }

    private static DateTimeOffset Time(SqliteDataReader reader, int column)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(column));
    }

    private void Migrate(string path)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL";
        command.ExecuteNonQuery();

        // The transaction takes the write lock at once, so two processes starting together cannot both migrate.
        using SqliteTransaction transaction = connection.BeginTransaction();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version";
        long version = (long)command.ExecuteScalar()!;
        if (version > Migrations.Length)
        {
            throw new InvalidDataException($"{path} was written by a newer version of TernarySim (schema {version}).");
        }
        for (long next = version; next < Migrations.Length; next++)
        {
            Migrations[next](command);
        }
        command.CommandText = $"PRAGMA user_version = {Migrations.Length}";
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void Run(SqliteCommand command, string sql)
    {
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>The first version made four tables that nothing has ever used. One with something in it stays.</summary>
    private static void DropUnusedTables(SqliteCommand command)
    {
        foreach (string table in new[] { "layouts", "circuits", "debug_state", "bench" })
        {
            command.CommandText = $"SELECT EXISTS (SELECT 1 FROM {table})";
            if ((long)command.ExecuteScalar()! == 0)
            {
                Run(command, $"DROP TABLE {table}");
            }
        }
    }

    private SqliteConnection Open()
    {
        SqliteConnection connection = new(_connectionString);
        connection.Open();
        return connection;
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, (string Name, object? Value)[] parameters)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object? value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        return command;
    }

    private int Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = Command(connection, sql, parameters);
        return command.ExecuteNonQuery();
    }

    private object? Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = Command(connection, sql, parameters);
        return command.ExecuteScalar();
    }

    private string? Text(string sql, params (string Name, object? Value)[] parameters)
    {
        return Scalar(sql, parameters) as string;
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] parameters)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = Command(connection, sql, parameters);
        using SqliteDataReader reader = command.ExecuteReader();
        List<T> rows = [];
        while (reader.Read())
        {
            rows.Add(read(reader));
        }
        return rows;
    }

    private Dictionary<string, string> Pairs(string sql)
    {
        return Query(sql, reader => KeyValuePair.Create(reader.GetString(0), reader.GetString(1))).ToDictionary();
    }
}
