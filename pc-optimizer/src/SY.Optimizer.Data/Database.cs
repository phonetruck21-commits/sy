using Microsoft.Data.Sqlite;

namespace SY.Optimizer.Data;

/// <summary>Local SQLite database with schema versioning. Each call opens a short-lived connection (safe across threads).</summary>
public sealed class Database
{
    public const int SchemaVersion = 1;
    readonly string _connectionString;

    public Database(string path)
    {
        Path = path;
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Cache = SqliteCacheMode.Shared, Pooling = true }.ToString();
        Migrate();
    }

    public string Path { get; }

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        cmd.ExecuteNonQuery();
        return c;
    }

    void Migrate()
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, tx, "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)");
        var version = 0;
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT value FROM meta WHERE key='schema'";
            if (cmd.ExecuteScalar() is string v) int.TryParse(v, out version);
        }
        if (version < 1)
        {
            Exec(c, tx, """
                CREATE TABLE IF NOT EXISTS scans (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ts TEXT NOT NULL,
                    mode TEXT NOT NULL,
                    computer TEXT NOT NULL,
                    customer TEXT,
                    score INTEGER NOT NULL,
                    scheduled INTEGER NOT NULL DEFAULT 0,
                    metrics TEXT NOT NULL,
                    findings TEXT NOT NULL,
                    gaps TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS ix_scans_ts ON scans(ts);
                CREATE TABLE IF NOT EXISTS journal (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    batch TEXT NOT NULL,
                    ts TEXT NOT NULL,
                    action TEXT NOT NULL,
                    title TEXT NOT NULL,
                    command TEXT NOT NULL,
                    params TEXT NOT NULL,
                    status TEXT NOT NULL,
                    output TEXT NOT NULL,
                    error TEXT,
                    reversibility TEXT NOT NULL,
                    undo_state TEXT,
                    undone INTEGER NOT NULL DEFAULT 0,
                    undone_at TEXT,
                    bytes_freed INTEGER NOT NULL DEFAULT 0,
                    finding TEXT);
                CREATE INDEX IF NOT EXISTS ix_journal_ts ON journal(ts);
                CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS notifications (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ts TEXT NOT NULL,
                    severity TEXT NOT NULL,
                    he TEXT NOT NULL,
                    en TEXT NOT NULL,
                    read INTEGER NOT NULL DEFAULT 0);
                """);
        }
        Exec(c, tx, $"INSERT INTO meta(key,value) VALUES('schema','{SchemaVersion}') ON CONFLICT(key) DO UPDATE SET value=excluded.value");
        tx.Commit();
    }

    static void Exec(SqliteConnection c, SqliteTransaction tx, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
