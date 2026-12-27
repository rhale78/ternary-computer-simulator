using Microsoft.Data.Sqlite;

namespace TernarySim.Storage.Tests;

public sealed class AppDatabaseTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _path;
    private readonly AppDatabase _database;

    public AppDatabaseTests()
    {
        _path = _temp.File("sub/app.db");
        _database = new AppDatabase(_path);
    }

    public void Dispose()
    {
        _database.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public void Settings_are_replaced_listed_and_survive_reopening()
    {
        Assert.Null(_database.GetSetting("theme"));
        _database.SetSetting("theme", "\"dark\"");
        _database.SetSetting("theme", "\"light\"");
        _database.SetSetting("it's; DROP TABLE settings", "1");
        _database.Dispose();
        using AppDatabase again = new(_path);
        Assert.Equal("\"light\"", again.GetSetting("theme"));
        Assert.Equal(2, again.ListSettings().Count);
        Assert.True(again.DeleteSetting("theme"));
        Assert.False(again.DeleteSetting("theme"));
        Assert.Null(again.GetSetting("theme"));
    }

    [Fact]
    public void Snapshots_keep_bytes_note_and_preview()
    {
        byte[] data = Enumerable.Range(0, 100_000).Select(i => (byte)(i * 7)).ToArray();
        DateTimeOffset time = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
        long first = _database.AddSnapshot("boot", "", data, null, "C:\\>", time);
        long second = _database.AddSnapshot("game", "level 2", [1, 2], [9, 9], null, time.AddMinutes(1));
        IReadOnlyList<SnapshotInfo> list = _database.ListSnapshots();
        Assert.Equal(new[] { second, first }, list.Select(s => s.Id));
        Assert.Equal(new SnapshotInfo(first, "boot", "", time, 100_000, false, "C:\\>"), list[1]);
        Assert.Equal(data, _database.GetSnapshotData(first));
        Assert.Equal(new byte[] { 9, 9 }, _database.GetSnapshotPreview(second));
        Assert.Null(_database.GetSnapshotPreview(first));
        Assert.True(_database.UpdateSnapshot(first, "start", "clean"));
        Assert.Equal("start", _database.GetSnapshot(first)!.Name);
        Assert.True(_database.DeleteSnapshot(first));
        Assert.False(_database.DeleteSnapshot(first));
        Assert.Null(_database.GetSnapshot(first));
        Assert.Null(_database.GetSnapshotData(first));
    }

    [Fact]
    public void Progress_is_replaced_and_cleared()
    {
        _database.SetProgress("trits", "{\"step\":2}");
        _database.SetProgress("trits", "{\"step\":3}");
        _database.SetProgress("gates", "{}");
        Assert.Equal("{\"step\":3}", _database.ListProgress()["trits"]);
        _database.ClearProgress();
        Assert.Empty(_database.ListProgress());
    }

    [Fact]
    public void Only_the_tables_that_are_used_exist()
    {
        Assert.Equal(["diagnostics", "progress", "settings", "snapshots"], Tables());
    }

    /// <summary>The first version made four more tables, which nothing has ever used.</summary>
    [Fact]
    public void Unused_tables_of_an_old_database_go_when_they_are_empty()
    {
        _database.SetSetting("theme", "1");
        BackToVersion1();
        using AppDatabase again = new(_path);
        Assert.Equal(["diagnostics", "progress", "settings", "snapshots"], Tables());
        Assert.Equal("1", again.GetSetting("theme"));
    }

    [Fact]
    public void Unused_tables_of_an_old_database_stay_when_something_is_in_them()
    {
        BackToVersion1();
        Run("INSERT INTO circuits VALUES ('adder', '{}'); INSERT INTO bench (created, program, configuration, json) VALUES (1, 'a', 'b', '{}')");
        for (int i = 0; i < 2; i++)
        {
            using AppDatabase again = new(_path);
            Assert.Equal(["bench", "circuits", "diagnostics", "progress", "settings", "snapshots"], Tables());
            Assert.Equal("adder", Run("SELECT name FROM circuits"));
            Assert.Equal("a", Run("SELECT program FROM bench"));
        }
    }

    private void BackToVersion1()
    {
        _database.Dispose();
        Run("""
            CREATE TABLE IF NOT EXISTS layouts (hash TEXT PRIMARY KEY, json TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS circuits (name TEXT PRIMARY KEY, json TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS debug_state (
                program TEXT PRIMARY KEY COLLATE NOCASE, watches TEXT NOT NULL, breakpoints TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS bench (
                id INTEGER PRIMARY KEY AUTOINCREMENT, created INTEGER NOT NULL, program TEXT NOT NULL,
                configuration TEXT NOT NULL, json TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS bench_program ON bench (program, id);
            PRAGMA user_version = 1;
            """);
    }

    private string[] Tables()
    {
        return ((string)Run("SELECT group_concat(name) FROM (SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name)")!).Split(',');
    }

    private object? Run(string sql)
    {
        using SqliteConnection connection = new($"Data Source={_path};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    [Fact]
    public void Only_the_newest_5000_diagnostics_stay()
    {
        DateTimeOffset time = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _database.AddDiagnostics(Enumerable.Range(0, 5010)
            .Select(i => new DiagnosticEntry(time.AddSeconds(i), i % 2 == 0 ? "fps" : "error", $"{{\"n\":{i}}}")));
        IReadOnlyList<DiagnosticEntry> all = _database.ListDiagnostics(null, 10_000);
        Assert.Equal(5000, all.Count);
        Assert.Equal("{\"n\":5009}", all[0].Json);
        Assert.Equal("{\"n\":10}", all[^1].Json);
        Assert.Equal(new[] { "{\"n\":5009}", "{\"n\":5007}" }, _database.ListDiagnostics("error", 2).Select(d => d.Json));
        _database.ClearDiagnostics();
        Assert.Empty(_database.ListDiagnostics(null, 1));
    }

    [Fact]
    public void Several_threads_can_write_at_once()
    {
        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            _database.SetSetting("k" + i, i.ToString());
            _database.AddDiagnostics([new DiagnosticEntry(DateTimeOffset.UtcNow, "t", "{}")]);
            Assert.Equal(i.ToString(), _database.GetSetting("k" + i));
        });
        Assert.Equal(200, _database.ListSettings().Count);
        Assert.Equal(200, _database.ListDiagnostics(null, 1000).Count);
    }

    [Fact]
    public void A_database_from_a_newer_version_is_refused()
    {
        _database.Dispose();
        using (SqliteConnection connection = new($"Data Source={_path};Pooling=False"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode; PRAGMA user_version = 999;";
            command.ExecuteNonQuery();
        }
        Assert.Throws<InvalidDataException>(() => new AppDatabase(_path));
    }

    [Fact]
    public void Disposing_releases_the_file()
    {
        _database.SetSetting("a", "1");
        _database.Dispose();
        File.Delete(_path);
        Assert.False(File.Exists(_path));
    }
}
