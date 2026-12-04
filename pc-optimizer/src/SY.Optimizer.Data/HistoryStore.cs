using System.Globalization;
using Microsoft.Data.Sqlite;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.History;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Data;

public sealed class HistoryStore : IJournal
{
    readonly Database _db;
    public HistoryStore(Database db) => _db = db;

    static string Ts(DateTimeOffset t) => t.ToString("O", CultureInfo.InvariantCulture);
    static DateTimeOffset ParseTs(string s) => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    // ---------------- Scans ----------------
    public long SaveScan(ScanRecord r)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO scans(ts,mode,computer,customer,score,scheduled,metrics,findings,gaps) VALUES($ts,$mode,$pc,$cust,$score,$sch,$m,$f,$g); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$ts", Ts(r.Timestamp));
        cmd.Parameters.AddWithValue("$mode", r.Mode.ToString());
        cmd.Parameters.AddWithValue("$pc", r.ComputerLabel);
        cmd.Parameters.AddWithValue("$cust", (object?)r.CustomerName ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$score", r.Metrics.Score);
        cmd.Parameters.AddWithValue("$sch", r.Scheduled ? 1 : 0);
        cmd.Parameters.AddWithValue("$m", Json.Serialize(r.Metrics));
        cmd.Parameters.AddWithValue("$f", Json.Serialize(r.Findings));
        cmd.Parameters.AddWithValue("$g", Json.Serialize(r.Gaps));
        r.Id = (long)cmd.ExecuteScalar()!;
        return r.Id;
    }

    public IReadOnlyList<ScanRecord> ListScans(string? computer = null, int limit = 200)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,ts,mode,computer,customer,score,scheduled,metrics,findings,gaps FROM scans " + (computer is null ? "" : "WHERE computer=$pc ") + "ORDER BY id DESC LIMIT $lim";
        if (computer is not null) cmd.Parameters.AddWithValue("$pc", computer);
        cmd.Parameters.AddWithValue("$lim", limit);
        using var rd = cmd.ExecuteReader();
        var list = new List<ScanRecord>();
        while (rd.Read()) list.Add(ReadScan(rd));
        return list;
    }

    public ScanRecord? GetScan(long id)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,ts,mode,computer,customer,score,scheduled,metrics,findings,gaps FROM scans WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        using var rd = cmd.ExecuteReader();
        return rd.Read() ? ReadScan(rd) : null;
    }

    public ScanRecord? LatestScan(string computer, long? beforeId = null)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,ts,mode,computer,customer,score,scheduled,metrics,findings,gaps FROM scans WHERE computer=$pc " + (beforeId is null ? "" : "AND id<$b ") + "ORDER BY id DESC LIMIT 1";
        cmd.Parameters.AddWithValue("$pc", computer);
        if (beforeId is not null) cmd.Parameters.AddWithValue("$b", beforeId.Value);
        using var rd = cmd.ExecuteReader();
        return rd.Read() ? ReadScan(rd) : null;
    }

    static ScanRecord ReadScan(SqliteDataReader rd) => new()
    {
        Id = rd.GetInt64(0),
        Timestamp = ParseTs(rd.GetString(1)),
        Mode = Enum.Parse<ScanMode>(rd.GetString(2)),
        ComputerLabel = rd.GetString(3),
        CustomerName = rd.IsDBNull(4) ? null : rd.GetString(4),
        Scheduled = rd.GetInt32(6) == 1,
        Metrics = Json.Deserialize<ScanMetrics>(rd.GetString(7)) ?? new(),
        Findings = Json.Deserialize<List<Finding>>(rd.GetString(8)) ?? new(),
        Gaps = Json.Deserialize<List<DataGap>>(rd.GetString(9)) ?? new(),
    };

    // ---------------- Journal ----------------
    public Task<long> AddAsync(JournalEntry e)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT INTO journal(batch,ts,action,title,command,params,status,output,error,reversibility,undo_state,undone,bytes_freed,finding)
            VALUES($b,$ts,$a,$t,$c,$p,$s,$o,$e,$r,$u,0,$bf,$f); SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$b", e.BatchId);
        cmd.Parameters.AddWithValue("$ts", Ts(e.Timestamp));
        cmd.Parameters.AddWithValue("$a", e.ActionId);
        cmd.Parameters.AddWithValue("$t", e.Title);
        cmd.Parameters.AddWithValue("$c", e.Command);
        cmd.Parameters.AddWithValue("$p", e.ParametersJson);
        cmd.Parameters.AddWithValue("$s", e.Status.ToString());
        cmd.Parameters.AddWithValue("$o", e.Output);
        cmd.Parameters.AddWithValue("$e", (object?)e.Error ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$r", e.Reversibility.ToString());
        cmd.Parameters.AddWithValue("$u", (object?)e.UndoState ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$bf", (long)e.BytesFreed);
        cmd.Parameters.AddWithValue("$f", (object?)e.FindingId ?? DBNull.Value);
        e.Id = (long)cmd.ExecuteScalar()!;
        return Task.FromResult(e.Id);
    }

    public Task MarkUndoneAsync(long id, DateTimeOffset when)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE journal SET undone=1, undone_at=$t WHERE id=$id";
        cmd.Parameters.AddWithValue("$t", Ts(when));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<JournalEntry>> ListAsync(int limit = 500)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,batch,ts,action,title,command,params,status,output,error,reversibility,undo_state,undone,undone_at,bytes_freed,finding FROM journal ORDER BY id DESC LIMIT $l";
        cmd.Parameters.AddWithValue("$l", limit);
        using var rd = cmd.ExecuteReader();
        var list = new List<JournalEntry>();
        while (rd.Read())
            list.Add(new JournalEntry
            {
                Id = rd.GetInt64(0), BatchId = rd.GetString(1), Timestamp = ParseTs(rd.GetString(2)), ActionId = rd.GetString(3), Title = rd.GetString(4),
                Command = rd.GetString(5), ParametersJson = rd.GetString(6), Status = Enum.Parse<ActionStatus>(rd.GetString(7)), Output = rd.GetString(8),
                Error = rd.IsDBNull(9) ? null : rd.GetString(9), Reversibility = Enum.Parse<Reversibility>(rd.GetString(10)), UndoState = rd.IsDBNull(11) ? null : rd.GetString(11),
                Undone = rd.GetInt32(12) == 1, UndoneAt = rd.IsDBNull(13) ? null : ParseTs(rd.GetString(13)), BytesFreed = (ulong)rd.GetInt64(14), FindingId = rd.IsDBNull(15) ? null : rd.GetString(15),
            });
        return Task.FromResult<IReadOnlyList<JournalEntry>>(list);
    }

    // ---------------- Notifications ----------------
    public void AddNotification(Severity severity, Bi message, DateTimeOffset? when = null)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO notifications(ts,severity,he,en) VALUES($t,$s,$he,$en)";
        cmd.Parameters.AddWithValue("$t", Ts(when ?? DateTimeOffset.Now));
        cmd.Parameters.AddWithValue("$s", severity.ToString());
        cmd.Parameters.AddWithValue("$he", message.He);
        cmd.Parameters.AddWithValue("$en", message.En);
        cmd.ExecuteNonQuery();
    }

    public sealed record Notification(long Id, DateTimeOffset Time, Severity Severity, Bi Message, bool Read);

    public IReadOnlyList<Notification> ListNotifications(int limit = 200)
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,ts,severity,he,en,read FROM notifications ORDER BY id DESC LIMIT $l";
        cmd.Parameters.AddWithValue("$l", limit);
        using var rd = cmd.ExecuteReader();
        var list = new List<Notification>();
        while (rd.Read()) list.Add(new(rd.GetInt64(0), ParseTs(rd.GetString(1)), Enum.Parse<Severity>(rd.GetString(2)), new(rd.GetString(3), rd.GetString(4)), rd.GetInt32(5) == 1));
        return list;
    }

    public void MarkAllNotificationsRead()
    {
        using var c = _db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE notifications SET read=1";
        cmd.ExecuteNonQuery();
    }
}
