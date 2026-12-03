using System.Data;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Execution;
using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.App.Infrastructure;

public sealed record KeyValue(string Key, string Value);

public sealed class DetailSection
{
    public required string Title { get; init; }
    public required DataTable Table { get; init; }
    public string? Note { get; init; }
    public string? ActionLabel { get; init; }
    /// <summary>Builds plan items from the selected rows (validated again before running).</summary>
    public Func<IReadOnlyList<DataRow>, List<PlanItem>>? BuildPlan { get; init; }
}

public sealed class ModuleDetails
{
    public List<KeyValue> Info { get; } = new();
    public List<DetailSection> Sections { get; } = new();
}

/// <summary>Turns the collected snapshot into readable tables per module. Missing values are shown as "not available", never guessed.</summary>
public static class SnapshotPresenter
{
    static string T(string he, string en) => Loc.I.Lang == Lang.He ? he : en;
    static string NA => Loc.T("common.na");
    static string V(object? v) => v switch { null => NA, bool b => Loc.T(b ? "common.yes" : "common.no"), DateTime d => d.ToString("g"), DateTimeOffset d => d.LocalDateTime.ToString("g"), _ => v.ToString() ?? NA };
    static string Sig(SignatureState s) => s switch { SignatureState.Signed => T("חתום", "Signed"), SignatureState.Unsigned => T("לא חתום", "Unsigned"), SignatureState.Invalid => T("חתימה לא תקינה", "Invalid"), SignatureState.NotChecked => T("לא נבדק", "Not checked"), _ => NA };

    static DataTable Table(params string[] cols)
    {
        // Visible columns get neutral names (c0, c1…) with the localized header as Caption: header text may contain
        // characters that WPF binding paths cannot handle. Hidden helper columns start with "_".
        var t = new DataTable();
        for (int i = 0; i < cols.Length; i++)
            t.Columns.Add(new DataColumn(cols[i].StartsWith('_') ? cols[i] : $"c{i}") { Caption = cols[i] });
        return t;
    }

    static FixProposal P(string id, params (string, string)[] p) => FixProposal.Of(id, p);
    static List<PlanItem> Plans(IEnumerable<FixProposal?> fixes) => fixes.Where(f => f is not null).Select(f => new PlanItem(ActionRequest.From(f!))).ToList();

    public static ModuleDetails For(ModuleKind module, SystemSnapshot s)
    {
        var d = new ModuleDetails();
        switch (module)
        {
            case ModuleKind.System: SystemInfo(d, s); break;
            case ModuleKind.Performance: Performance(d, s); break;
            case ModuleKind.Startup: Startup(d, s); break;
            case ModuleKind.Storage: Storage(d, s); break;
            case ModuleKind.Software: Software(d, s); break;
            case ModuleKind.Security: Security(d, s); break;
            case ModuleKind.Backup: Backup(d, s); break;
            case ModuleKind.Hardware: Hardware(d, s); break;
            case ModuleKind.Network: Network(d, s); break;
            case ModuleKind.Repair: Events(d, s); break;
        }
        return d;
    }

    static void SystemInfo(ModuleDetails d, SystemSnapshot s)
    {
        var m = s.Machine;
        d.Info.Add(new(T("יצרן ודגם", "Make & model"), $"{m.Manufacturer} {m.Model}".Trim() is { Length: > 0 } mm ? mm : NA));
        d.Info.Add(new(T("מערכת הפעלה", "Operating system"), $"{m.OsCaption} {m.OsDisplayVersion} (build {m.OsBuild})"));
        d.Info.Add(new(T("ארכיטקטורה", "Architecture"), V(m.Architecture)));
        d.Info.Add(new(T("שפת ממשק", "UI language"), V(m.UiLanguage)));
        d.Info.Add(new(T("תאריך התקנה", "Install date"), V(m.InstallDate)));
        d.Info.Add(new(T("זמן פעולה", "Uptime"), m.Uptime is { } u ? Fmt.Duration(u) : NA));
        d.Info.Add(new(T("סוג מארז", "Chassis"), V(m.ChassisType)));
        d.Info.Add(new(T("ממתין לאתחול", "Pending restart"), m.PendingReboot is true ? string.Join(", ", m.PendingRebootReasons) : V(m.PendingReboot)));
        d.Info.Add(new(T("הרשאות מנהל בסריקה", "Admin rights during scan"), V(s.IsElevated)));
        d.Info.Add(new(T("משך הסריקה", "Scan duration"), Fmt.Duration(s.Duration)));
    }

    static void Performance(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Performance is not { } p) return;
        d.Info.Add(new(T("מעבד – ממוצע / שיא", "CPU – average / peak"), $"{p.CpuAverage:0.#}% / {p.CpuPeak:0.#}% ({p.SampleSeconds}s)"));
        d.Info.Add(new(T("זיכרון בשימוש", "Memory in use"), $"{p.MemoryUsedPercent:0.#}% · {Fmt.Bytes(p.TotalMemoryBytes - p.AvailableMemoryBytes)} / {Fmt.Bytes(p.TotalMemoryBytes)}"));
        d.Info.Add(new(T("זיכרון מחויב (Commit)", "Committed memory"), p.CommittedBytes is { } c && p.CommitLimitBytes is { } l ? $"{Fmt.Bytes(c)} / {Fmt.Bytes(l)}" : NA));
        d.Info.Add(new(T("מעבד גרפי (3D)", "GPU (3D)"), p.GpuPercent is { } g ? $"{g:0.#}%" : NA));
        d.Info.Add(new(T("תהליכים", "Processes"), p.ProcessCount.ToString()));
        var disks = Table(T("כונן", "Disk"), T("זמן פעיל", "Active time"), T("זמן תגובה ממוצע", "Avg response"), T("תור", "Queue"));
        foreach (var x in p.Disks) disks.Rows.Add(x.Name, $"{x.ActiveTimePercent:0.#}%", $"{x.AvgResponseMs:0.#} ms", $"{x.QueueLength:0.##}");
        if (disks.Rows.Count > 0) d.Sections.Add(new DetailSection { Title = T("השהיית דיסקים", "Disk latency"), Table = disks });
        var t = Table(T("תהליך", "Process"), "CPU", T("זיכרון פרטי", "Private memory"), T("גידול בזיכרון", "Memory growth"), T("חתימה", "Signature"), T("מה זה?", "What is it?"), T("נתיב", "Path"));
        foreach (var x in p.TopProcesses.OrderByDescending(x => x.CpuPercent))
            t.Rows.Add(x.Name, $"{x.CpuPercent:0.#}%", Fmt.Bytes(x.PrivateBytes), x.PrivateBytesGrowth > 0 ? "+" + Fmt.Bytes((ulong)x.PrivateBytesGrowth) : "–", Sig(x.Signature),
                Loc.T(ProcessKnowledge.Explain(x.Name, x.Company, x.Description)), x.Path ?? NA);
        d.Sections.Add(new DetailSection { Title = T("תהליכים בולטים", "Notable processes"), Table = t, Note = T("שימוש גבוה לבדו אינו הוכחה לתקלה.", "High usage alone is not proof of a fault.") });
    }

    static void Startup(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Boot?.Records.FirstOrDefault() is { } b) d.Info.Add(new(T("זמן אתחול אחרון", "Last boot time"), $"{b.BootDuration.TotalSeconds:0.#}s ({s.Boot.Source})"));
        else d.Info.Add(new(T("זמן אתחול אחרון", "Last boot time"), NA));
        if (s.StartupItems is not { } items) return;
        var t = Table("_source", "_name", "_location", T("שם", "Name"), T("סיווג", "Category"), T("פעיל", "Enabled"), T("מקור", "Source"), T("מפרסם", "Publisher"), T("חתימה", "Signature"), T("סיבה", "Reason"), T("פקודה", "Command"));
        foreach (var i in items.Where(i => i.Source != StartupSource.Service).OrderBy(i => i.Category))
            t.Rows.Add(i.Source.ToString(), i.Name, i.Location, i.Name, CategoryLabel(i.Category), V(i.Enabled), i.Source.ToString(), i.Publisher ?? NA, Sig(i.Signature), i.CategoryReason is { } r ? Loc.T(r) : "", i.Command);
        d.Sections.Add(new DetailSection
        {
            Title = T("פריטי הפעלה", "Startup items"), Table = t, ActionLabel = T("השבת את הנבחרים…", "Disable selected…"),
            Note = T("השבתה הפיכה (כמו במנהל המשימות). מדוד את זמן האתחול לפני ואחרי באמצעות סריקה חוזרת לאחר הפעלה מחדש.", "Disabling is reversible (same as Task Manager). Compare boot time before and after with a rescan after restart."),
            BuildPlan = rows => Plans(rows.Where(r => (string)r[5] == Loc.T("common.yes")).Select(r => P("startup.disable", ("source", (string)r["_source"]), ("name", (string)r["_name"]), ("location", (string)r["_location"])))),
        });
        var dis = Table("_source", "_name", "_location", T("שם", "Name"), T("מקור", "Source"));
        foreach (var i in items.Where(i => !i.Enabled && i.Source != StartupSource.Service)) dis.Rows.Add(i.Source.ToString(), i.Name, i.Location, i.Name, i.Source.ToString());
        if (dis.Rows.Count > 0)
            d.Sections.Add(new DetailSection { Title = T("פריטים מושבתים", "Disabled items"), Table = dis, ActionLabel = T("הפעל את הנבחרים…", "Enable selected…"),
                BuildPlan = rows => Plans(rows.Select(r => P("startup.enable", ("source", (string)r["_source"]), ("name", (string)r["_name"]), ("location", (string)r["_location"])))) });
        if (s.Services is { } svcs)
        {
            var st = Table("_name", T("שירות", "Service"), T("מצב", "State"), T("הפעלה", "Start mode"), T("חברה", "Company"), T("חתימה", "Signature"));
            foreach (var x in svcs.Where(x => !x.IsMicrosoft && x.StartMode == "Auto").OrderBy(x => x.DisplayName))
                st.Rows.Add(x.Name, x.DisplayName, x.State, x.StartMode + (x.DelayedAutoStart ? " (Delayed)" : ""), x.Company ?? NA, Sig(x.Signature));
            d.Sections.Add(new DetailSection { Title = T("שירותי צד שלישי שעולים אוטומטית", "Third-party auto-start services"), Table = st,
                ActionLabel = T("הגדר כידני…", "Set to Manual…"), Note = T("שירותי אבטחה ומערכת מוגנים ולא ניתן לשנותם.", "Security and system services are protected and cannot be changed."),
                BuildPlan = rows => Plans(rows.Select(r => P("service.setStartType", ("name", (string)r["_name"]), ("startType", "Manual")))) });
        }
    }

    static string CategoryLabel(StartupCategory c) => c switch
    {
        StartupCategory.Essential => T("חיוני", "Essential"), StartupCategory.Optional => T("אופציונלי", "Optional"),
        StartupCategory.Suspicious => T("חשוד", "Suspicious"), _ => T("דורש בדיקה", "Needs review"),
    };

    static void Storage(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Storage is not { } st) return;
        var vols = Table(T("כונן", "Drive"), T("תווית", "Label"), T("מערכת קבצים", "File system"), T("גודל", "Size"), T("פנוי", "Free"), "%");
        foreach (var v in st.Volumes) vols.Rows.Add(v.Name + (v.IsSystem ? " ★" : ""), v.Label ?? "", v.FileSystem ?? "", Fmt.Bytes(v.TotalBytes), Fmt.Bytes(v.FreeBytes), $"{v.FreePercent:0}%");
        d.Sections.Add(new DetailSection { Title = T("כוננים", "Volumes"), Table = vols });

        var cl = Table("_kind", T("קטגוריה", "Category"), T("גודל", "Size"), T("קבצים", "Files"), T("סוג", "Type"), T("תיאור", "Description"));
        foreach (var c in st.Cleanup.Where(c => !c.IsPersonal))
            cl.Rows.Add(c.Kind.ToString(), Loc.T(c.Title), Fmt.Bytes(c.SizeBytes), c.FileCount, c.SafeByDefault ? T("בטוח", "Safe") : T("לבדיקה", "Review"), Loc.T(c.Description));
        if (st.RecycleBin is { ItemCount: > 0 } rb) cl.Rows.Add("RecycleBin", T("סל המיחזור", "Recycle Bin"), Fmt.Bytes(rb.SizeBytes), rb.ItemCount, T("לבדיקה", "Review"), T("ריקון סל המיחזור אינו הפיך.", "Emptying the Recycle Bin is irreversible."));
        d.Sections.Add(new DetailSection { Title = T("ניקוי – קבצים זמניים ומטמון", "Cleanup – temporary files and caches"), Table = cl, ActionLabel = T("נקה את הנבחרים…", "Clean selected…"),
            Note = T("סיסמאות, עוגיות התחברות, היסטוריה וקבצים אישיים אינם נכללים. קבצים בשימוש ידולגו.", "Passwords, login cookies, history and personal files are not included. Files in use are skipped."),
            BuildPlan = rows => Plans(rows.Select(r => (string)r["_kind"] == "RecycleBin" ? P("recyclebin.empty") : P("cleanup.category", ("kind", (string)r["_kind"])))) });

        foreach (var c in st.Cleanup.Where(c => c.IsPersonal))
        {
            var pt = Table("_path", T("קובץ", "File"), T("גודל", "Size"), T("שונה לאחרונה", "Last modified"));
            foreach (var f in c.Files) pt.Rows.Add(f.Path, f.Path, Fmt.Bytes(f.SizeBytes), f.LastWriteUtc.ToLocalTime().ToString("d"));
            d.Sections.Add(new DetailSection { Title = $"{Loc.T(c.Title)} – {Fmt.Bytes(c.SizeBytes)}", Table = pt, ActionLabel = T("העבר לסל המיחזור…", "Move to Recycle Bin…"), Note = Loc.T(c.Description), BuildPlan = RecyclePlan });
        }
        if (st.LargestFiles is { } lf)
        {
            var t = Table("_path", T("קובץ", "File"), T("גודל", "Size"), T("שונה לאחרונה", "Last modified"));
            foreach (var f in lf) t.Rows.Add(f.Path, f.Path, Fmt.Bytes(f.SizeBytes), f.LastWriteUtc.ToLocalTime().ToString("d"));
            d.Sections.Add(new DetailSection { Title = T($"20 הקבצים הגדולים ({st.LargeScanRoot})", $"20 largest files ({st.LargeScanRoot})"), Table = t, ActionLabel = T("העבר לסל המיחזור…", "Move to Recycle Bin…"),
                Note = T("קבצים אישיים – בחר רק מה שבוודאות אינו נחוץ. קבצי מערכת חסומים אוטומטית.", "Personal files – select only what you are sure is not needed. System files are blocked automatically."), BuildPlan = RecyclePlan });
        }
        if (st.LargestFolders is { } lfo)
        {
            var t = Table(T("תיקייה", "Folder"), T("גודל", "Size"), T("קבצים", "Files"));
            foreach (var f in lfo) t.Rows.Add(f.Path, Fmt.Bytes(f.SizeBytes), f.FileCount);
            d.Sections.Add(new DetailSection { Title = T("20 התיקיות הגדולות", "20 largest folders"), Table = t });
        }
        if (st.Duplicates is { Count: > 0 } dup)
        {
            var t = Table("_path", T("קובץ כפול (העותק הראשון נשמר)", "Duplicate (first copy is kept)"), T("גודל", "Size"), T("קבוצה", "Group"));
            int g = 1;
            foreach (var grp in dup.OrderByDescending(x => x.WastedBytes).Take(100)) { foreach (var p in grp.Paths.Skip(1)) t.Rows.Add(p, p, Fmt.Bytes(grp.FileSize), $"#{g} ({grp.Hash[..8]})"); g++; }
            d.Sections.Add(new DetailSection { Title = T($"קבצים כפולים (אומתו ב-SHA-256) – {Fmt.Bytes(dup.Aggregate(0UL, (a, x) => a + x.WastedBytes))}", $"Duplicate files (SHA-256 verified) – {Fmt.Bytes(dup.Aggregate(0UL, (a, x) => a + x.WastedBytes))}"),
                Table = t, ActionLabel = T("העבר לסל המיחזור…", "Move to Recycle Bin…"), BuildPlan = RecyclePlan });
        }
        if (st.LeftoverFolders.Count > 0)
        {
            var t = Table(T("תיקייה", "Folder"));
            foreach (var f in st.LeftoverFolders) t.Rows.Add(f);
            d.Sections.Add(new DetailSection { Title = T("שאריות אפשריות של תוכנות שהוסרו", "Possible leftovers of removed programs"), Table = t, Note = T("לבדיקה ידנית בלבד – הזיהוי לפי שם ואינו ודאי.", "Manual review only – matching is by name and not certain.") });
        }
    }

    static List<PlanItem> RecyclePlan(IReadOnlyList<DataRow> rows)
    {
        var paths = rows.Select(r => (string)r["_path"]).ToList();
        return paths.Count == 0 ? new() : new() { new PlanItem(new ActionRequest("files.recycle", new Dictionary<string, string> { ["paths"] = string.Join("\n", paths) })) };
    }

    static void Software(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Programs is not { } progs) return;
        d.Info.Add(new(T("תוכנות מותקנות", "Installed programs"), progs.Count(p => !p.IsStoreApp).ToString()));
        d.Info.Add(new(T("אפליקציות Store", "Store apps"), progs.Count(p => p.IsStoreApp).ToString()));
        var t = Table("_key", "_store", T("שם", "Name"), T("מפרסם", "Publisher"), T("גרסה", "Version"), T("גודל", "Size"), T("הותקן", "Installed"), T("שימוש אחרון", "Last used"), T("חתימה", "Signature"), T("סוג", "Type"));
        foreach (var p in progs)
            t.Rows.Add(p.Key, p.IsStoreApp ? "1" : "0", p.Name, p.Publisher ?? NA, p.Version ?? NA, p.SizeBytes is { } sz ? Fmt.Bytes(sz) : NA, p.InstallDate?.ToString("d") ?? NA,
                p.LastUsed?.ToString("d") ?? NA, p.IsStoreApp ? "Store" : Sig(p.Signature), p.IsStoreApp ? "Store" : p.Scope);
        d.Sections.Add(new DetailSection { Title = T("כל התוכנות", "All programs"), Table = t, ActionLabel = T("הסר את הנבחרים…", "Uninstall selected…"),
            Note = T("הסרה מתבצעת רק דרך מסיר ההתקנה הרשמי של התוכנה. 'שימוש אחרון' מבוסס על הפעלות מהממשק בלבד ואינו זמין לכל התוכנות.", "Removal uses only the program's official uninstaller. 'Last used' is based on GUI launches only and is not available for every program."),
            BuildPlan = rows => Plans(rows.Select(r => (string)r["_store"] == "1" ? P("software.uninstallStoreApp", ("package", (string)r["_key"])) : P("software.uninstall", ("key", (string)r["_key"])))) });
    }

    static void Security(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Security is not { } sec) return;
        var df = sec.Defender;
        d.Info.Add(new("Microsoft Defender", df is null ? NA : $"{T("הגנה בזמן אמת", "Real-time")}: {V(df.RealTimeProtection)} · {T("גיל חתימות", "Signature age")}: {V(df.SignatureAgeDays)} {T("ימים", "days")} · {T("הגנת חבלה", "Tamper")}: {V(df.TamperProtected)}"));
        d.Info.Add(new(T("אנטי-וירוס נוסף", "Other antivirus"), sec.ThirdPartyAntivirus.Count > 0 ? string.Join(", ", sec.ThirdPartyAntivirus) : T("אין", "None")));
        d.Info.Add(new(T("חומת אש", "Firewall"), sec.Firewall.Count > 0 ? string.Join(" · ", sec.Firewall.Select(f => $"{f.Name}: {V(f.Enabled)}")) : NA));
        d.Info.Add(new(T("עדכון אחרון", "Last update"), sec.LastHotfixDate is { } h ? $"{h:d} ({sec.LastHotfixId})" : NA));
        d.Info.Add(new("UAC", V(sec.UacEnabled)));
        d.Info.Add(new(T("שולחן עבודה מרוחק (RDP)", "Remote Desktop (RDP)"), V(sec.RdpEnabled)));
        d.Info.Add(new("Secure Boot", V(sec.SecureBoot)));
        d.Info.Add(new("TPM", sec.Tpm is { } tpm ? (tpm.Present ? $"{T("קיים", "Present")} {tpm.SpecVersion} · {T("פעיל", "Enabled")}: {V(tpm.Enabled)}" : T("לא נמצא", "Not found")) : NA));
        d.Info.Add(new("BitLocker", sec.BitLocker.Count > 0 ? string.Join(" · ", sec.BitLocker.Select(b => $"{b.Drive} {b.ProtectionStatus}")) : NA));
        var acc = Table(T("חשבון", "Account"), T("פעיל", "Enabled"), T("מנהל", "Admin"), T("דורש סיסמה", "Password required"), T("כניסה אחרונה", "Last logon"));
        foreach (var a in sec.Accounts) acc.Rows.Add(a.Name, V(a.Enabled), V(a.IsAdmin), V(a.PasswordRequired), V(a.LastLogon));
        d.Sections.Add(new DetailSection { Title = T("חשבונות מקומיים", "Local accounts"), Table = acc });
        if (sec.RemoteTools.Count > 0)
        {
            var t = Table(T("כלי", "Tool"), T("מותקן", "Installed"), T("פעיל", "Running"), T("ראיה", "Evidence"));
            foreach (var r in sec.RemoteTools) t.Rows.Add(r.Name, V(r.Installed), V(r.Running), r.Evidence);
            d.Sections.Add(new DetailSection { Title = T("תוכנות שליטה מרחוק", "Remote access tools"), Table = t });
        }
        if (sec.SuspiciousProcesses.Count > 0)
        {
            var t = Table(T("תהליך", "Process"), T("נתיב", "Path"), T("חתימה", "Signature"), T("סיבה", "Reason"));
            foreach (var p in sec.SuspiciousProcesses) t.Rows.Add(p.Name, p.Path ?? NA, Sig(p.Signature), p.Description ?? "");
            d.Sections.Add(new DetailSection { Title = T("תהליכים חריגים (לבדיקה)", "Unusual processes (review)"), Table = t, Note = T("אין לקבוע שתוכנה היא נוזקה רק לפי שם או מיקום. מומלץ להריץ סריקת Defender.", "Do not conclude malware from name or location alone. Run a Defender scan.") });
        }
        var ports = Table(T("פרוטוקול", "Protocol"), T("כתובת", "Address"), T("פורט", "Port"), T("תהליך", "Process"));
        foreach (var p in sec.ListeningPorts.OrderBy(p => p.Port)) ports.Rows.Add(p.Protocol, p.Address, p.Port, p.ProcessName ?? p.Pid.ToString());
        if (ports.Rows.Count > 0) d.Sections.Add(new DetailSection { Title = T("פורטים מאזינים", "Listening ports"), Table = ports });
        var conns = Table(T("תהליך", "Process"), T("כתובת מרוחקת", "Remote address"), T("פורט", "Port"), T("מצב", "State"));
        foreach (var c in sec.Connections.OrderBy(c => c.ProcessName)) conns.Rows.Add(c.ProcessName ?? c.Pid.ToString(), c.RemoteAddress, c.RemotePort, c.State);
        if (conns.Rows.Count > 0) d.Sections.Add(new DetailSection { Title = T("חיבורי רשת פעילים", "Active network connections"), Table = conns });
        if (sec.BrowserExtensions.Count > 0)
        {
            var t = Table(T("דפדפן", "Browser"), T("פרופיל", "Profile"), T("תוסף", "Extension"), T("גרסה", "Version"), T("פעיל", "Enabled"), "ID");
            foreach (var e in sec.BrowserExtensions) t.Rows.Add(e.Browser, e.Profile, e.Name, e.Version ?? "", V(e.Enabled), e.Id);
            d.Sections.Add(new DetailSection { Title = T("תוספי דפדפן", "Browser extensions"), Table = t, Note = T("הסרת תוספים מתבצעת מתוך הגדרות הדפדפן.", "Remove extensions from the browser's settings.") });
        }
    }

    static void Backup(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Backup is not { } b) return;
        d.Info.Add(new("File History", b.FileHistoryConfigured is true ? $"{b.FileHistoryTarget} · {T("אחרון", "last")}: {V(b.FileHistoryLastBackup)}" : V(b.FileHistoryConfigured)));
        d.Info.Add(new("Windows Backup (image)", b.WindowsBackupConfigured is true ? $"{b.WindowsBackupTarget} · {T("אחרון", "last")}: {V(b.WindowsBackupLastRun)}" : V(b.WindowsBackupConfigured)));
        d.Info.Add(new(T("הגנת מערכת (שחזור)", "System Protection"), V(b.SystemRestoreEnabled)));
        d.Info.Add(new("OneDrive", b.OneDrive.Count == 0 ? T("לא מחובר", "Not signed in") : string.Join(" · ", b.OneDrive.Select(o => $"{o.Kind}: {(o.KnownFolderBackup ? string.Join("/", o.RedirectedFolders) : T("סנכרון בלבד", "sync only"))}"))));
        d.Info.Add(new(T("הערה", "Note"), T("סנכרון OneDrive אינו גיבוי אמיתי: מחיקה או הצפנה מסונכרנות גם לענן. נקודת שחזור אינה גיבוי קבצים.", "OneDrive sync is not a true backup: deletion or encryption syncs to the cloud too. A restore point is not a file backup.")));
        var rp = Table("#", T("תיאור", "Description"), T("נוצרה", "Created"), T("סוג", "Type"));
        foreach (var r in b.RestorePoints) rp.Rows.Add(r.Sequence, r.Description, r.Created.ToString("g"), r.Type);
        d.Sections.Add(new DetailSection { Title = T("נקודות שחזור", "Restore points"), Table = rp, ActionLabel = null });
        var dr = Table(T("כונן", "Drive"), T("תווית", "Label"), T("גודל", "Size"), T("פנוי", "Free"), "File History", T("גיבוי תמונה", "Image backup"));
        foreach (var x in b.BackupDrives) dr.Rows.Add(x.Drive, x.Label ?? "", Fmt.Bytes(x.TotalBytes), Fmt.Bytes(x.FreeBytes), V(x.HasFileHistory), V(x.HasImageBackup));
        if (dr.Rows.Count > 0) d.Sections.Add(new DetailSection { Title = T("כוננים לגיבוי", "Backup drives"), Table = dr });
    }

    static void Hardware(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Hardware is not { } h) return;
        d.Info.Add(new(T("מעבד", "CPU"), h.CpuName is null ? NA : $"{h.CpuName} · {h.CpuCores}C/{h.CpuThreads}T · {h.CpuMaxClockMhz} MHz"));
        d.Info.Add(new(T("לוח אם", "Motherboard"), $"{h.BaseboardManufacturer} {h.BaseboardProduct}".Trim() is { Length: > 0 } mb ? mb : NA));
        d.Info.Add(new("BIOS / UEFI", $"{h.BiosVendor} {h.BiosVersion} {h.BiosDate:d} · UEFI: {V(h.IsUefi)}"));
        d.Info.Add(new(T("זיכרון", "Memory"), $"{Fmt.Bytes(h.Memory.Aggregate(0UL, (a, m) => a + m.CapacityBytes))} · {h.Memory.Count}/{(h.MemorySlotsTotal?.ToString() ?? "?")} {T("חריצים", "slots")} · max {(h.MemoryMaxCapacityBytes is { } mx ? Fmt.Bytes(mx) : NA)}"));
        if (h.Battery is { } bat)
            d.Info.Add(new(T("סוללה", "Battery"), $"{bat.ChargePercent}% · {T("בריאות", "health")}: {(bat.HealthPercent is { } hp ? $"{hp:0}%" : NA)} · {T("תכנון", "design")}: {(bat.DesignCapacityMWh is { } dc ? $"{dc} mWh" : NA)} · {T("נוכחי", "full")}: {(bat.FullChargeCapacityMWh is { } fc ? $"{fc} mWh" : NA)} · {T("מחזורים", "cycles")}: {V(bat.CycleCount)}"));
        var temps = h.Temperatures.Count > 0 ? string.Join(" · ", h.Temperatures.Select(t => $"{t.Sensor}: {t.Celsius:0}°C")) : NA;
        d.Info.Add(new(T("טמפרטורות", "Temperatures"), temps));
        var mem = Table(T("חריץ", "Slot"), T("נפח", "Capacity"), T("מהירות", "Speed"), T("יצרן", "Manufacturer"), T("דגם", "Part number"), T("סוג", "Form"));
        foreach (var m in h.Memory) mem.Rows.Add(m.Slot ?? "", Fmt.Bytes(m.CapacityBytes), m.SpeedMhz is { } sp ? $"{sp} MHz" : NA, m.Manufacturer ?? "", m.PartNumber ?? "", m.FormFactor ?? "");
        d.Sections.Add(new DetailSection { Title = T("מודולי זיכרון", "Memory modules"), Table = mem });
        var gpu = Table(T("כרטיס מסך", "GPU"), T("זיכרון", "Memory"), T("דרייבר", "Driver"), T("תאריך דרייבר", "Driver date"), T("מצב", "Status"));
        foreach (var g in h.Gpus) gpu.Rows.Add(g.Name, g.MemoryBytes is { } mb2 ? Fmt.Bytes(mb2) : NA, g.DriverVersion ?? NA, g.DriverDate?.ToString("d") ?? NA, g.Status ?? NA);
        d.Sections.Add(new DetailSection { Title = T("גרפיקה", "Graphics"), Table = gpu });
        if (s.Storage?.PhysicalDisks is { Count: > 0 } disks)
        {
            var t = Table(T("כונן", "Drive"), T("סוג", "Type"), T("ממשק", "Bus"), T("נפח", "Size"), T("בריאות", "Health"), "SMART", T("טמפ'", "Temp"), T("שחיקה", "Wear"), T("שעות פעולה", "Power-on hours"));
            foreach (var x in disks) t.Rows.Add(x.Model, x.MediaType, x.BusType, Fmt.Bytes(x.SizeBytes), x.HealthStatus ?? NA, x.PredictFailure is null ? NA : x.PredictFailure.Value ? T("צפי כשל!", "Failure predicted!") : "OK",
                x.TemperatureC is { } tc ? $"{tc}°C" : NA, x.WearPercent is { } w ? $"{w}%" : NA, V(x.PowerOnHours));
            d.Sections.Add(new DetailSection { Title = T("כוננים פיזיים", "Physical drives"), Table = t });
        }
        if (h.ProblemDevices.Count > 0)
        {
            var t = Table(T("התקן", "Device"), T("קטגוריה", "Class"), T("קוד שגיאה", "Error code"), T("מזהה", "ID"));
            foreach (var x in h.ProblemDevices) t.Rows.Add(x.Name, x.Class ?? "", x.ErrorCode?.ToString() ?? "", x.DeviceId ?? "");
            d.Sections.Add(new DetailSection { Title = T("התקנים עם בעיה / דרייבר חסר", "Devices with problems / missing drivers"), Table = t });
        }
        if (h.UsbDevices.Count > 0)
        {
            var t = Table(T("התקן USB", "USB device"), T("קטגוריה", "Class"), T("מצב", "Status"));
            foreach (var x in h.UsbDevices) t.Rows.Add(x.Name, x.Class ?? "", x.Status ?? "");
            d.Sections.Add(new DetailSection { Title = T("התקני USB", "USB devices"), Table = t });
        }
    }

    static void Network(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Network is not { } n) return;
        d.Info.Add(new(T("אינטרנט", "Internet"), n.InternetReachable is true ? T("זמין", "Reachable") : $"{T("לא זמין", "Not reachable")} ({n.InternetCheckDetail})"));
        d.Info.Add(new("DNS", n.Dns is { } dns ? (dns.Success ? $"{dns.Milliseconds:0} ms" : $"{T("נכשל", "Failed")}: {dns.Error}") : NA));
        if (n.Wifi is { } w) d.Info.Add(new("Wi-Fi", $"{w.Ssid} · {T("עוצמה", "signal")} {w.SignalQualityPercent}% · {w.RxRateMbps:0}/{w.TxRateMbps:0} Mbps · {w.PhyType} · ch {w.Channel}"));
        d.Info.Add(new("Proxy", n.Proxy is { } px ? (px.Enabled ? px.Server ?? "" : T("כבוי", "Off")) + (px.AutoConfigUrl is not null ? $" · PAC: {px.AutoConfigUrl}" : "") + (px.WinHttpProxy is not null ? $" · WinHTTP: {px.WinHttpProxy}" : "") : NA));
        d.Info.Add(new("VPN", n.Adapters.Any(a => a.IsVpn && a.Status == "Up") ? string.Join(", ", n.Adapters.Where(a => a.IsVpn && a.Status == "Up").Select(a => a.Description)) : T("לא זוהה", "Not detected")));
        var pings = Table(T("יעד", "Target"), T("התקבלו", "Received"), T("איבוד", "Loss"), T("ממוצע", "Average"), T("מקסימום", "Max"), "Jitter");
        foreach (var p in n.Pings) pings.Rows.Add($"{p.Target} ({p.Label})", $"{p.Received}/{p.Sent}", $"{p.LossPercent:0}%", p.AvgMs is { } a ? $"{a:0} ms" : NA, p.MaxMs is { } mx ? $"{mx:0} ms" : NA, p.JitterMs is { } j ? $"{j:0} ms" : NA);
        d.Sections.Add(new DetailSection { Title = T("השהיה ואיבוד חבילות", "Latency and packet loss"), Table = pings });
        var ad = Table(T("מתאם", "Adapter"), T("סוג", "Type"), T("מצב", "Status"), T("מהירות", "Speed"), "IPv4", T("שער", "Gateway"), "DNS", "DHCP", "MAC");
        foreach (var a in n.Adapters.Where(a => !a.IsVirtual || a.Status == "Up"))
            ad.Rows.Add(a.Description, a.Type + (a.IsVpn ? " (VPN)" : ""), a.Status, a.SpeedBps > 0 ? $"{a.SpeedBps / 1_000_000.0:0} Mbps" : "", string.Join(", ", a.IPv4), string.Join(", ", a.Gateways), string.Join(", ", a.DnsServers), V(a.DhcpEnabled), a.Mac ?? "");
        d.Sections.Add(new DetailSection { Title = T("מתאמי רשת", "Network adapters"), Table = ad });
        if (n.ProcessUsage.Count > 0)
        {
            var t = Table(T("תהליך", "Process"), T("חיבורים", "Connections"), T("פעילים", "Established"));
            foreach (var p in n.ProcessUsage) t.Rows.Add(p.ProcessName, p.ConnectionCount, p.EstablishedCount);
            d.Sections.Add(new DetailSection { Title = T("חיבורים לפי תהליך", "Connections per process"), Table = t });
        }
    }

    static void Events(ModuleDetails d, SystemSnapshot s)
    {
        if (s.Events is not { } e) return;
        d.Info.Add(new(T("תקופה", "Period"), T($"{e.DaysCovered} ימים אחרונים", $"Last {e.DaysCovered} days")));
        d.Info.Add(new(T("מסכים כחולים", "Blue screens"), e.BugChecks.Count.ToString()));
        d.Info.Add(new(T("כיבויים לא צפויים", "Unexpected shutdowns"), e.UnexpectedShutdowns.ToString()));
        d.Info.Add(new(T("שגיאות חומרה (WHEA)", "Hardware errors (WHEA)"), e.WheaErrors.ToString()));
        d.Info.Add(new(T("שגיאות דיסק", "Disk errors"), e.DiskErrors.ToString()));
        if (e.BugChecks.Count > 0)
        {
            var t = Table(T("זמן", "Time"), T("קוד", "Code"), T("הסבר", "Meaning"), T("קובץ Dump", "Dump file"));
            foreach (var b in e.BugChecks) { var (bn, cause) = BugCheckCodes.Describe(b.Code); t.Rows.Add(b.Time.ToString("g"), $"{b.Code} {bn}", Loc.T(cause), b.DumpFile ?? ""); }
            d.Sections.Add(new DetailSection { Title = T("ניתוח מסכים כחולים (BSOD)", "Blue screen (BSOD) analysis"), Table = t });
        }
        if (e.Crashes.Count > 0)
        {
            var t = Table(T("זמן", "Time"), T("תוכנה", "Application"), T("רכיב", "Module"), T("קוד חריגה", "Exception"));
            foreach (var c in e.Crashes.Take(100)) t.Rows.Add(c.Time.ToString("g"), c.Application, c.Module ?? "", c.ExceptionCode ?? "");
            d.Sections.Add(new DetailSection { Title = T("קריסות תוכנות", "Application crashes"), Table = t });
        }
        if (e.CriticalAndErrors.Count > 0)
        {
            var t = Table(T("יומן", "Log"), T("מקור", "Source"), "ID", T("רמה", "Level"), T("כמות", "Count"), T("אחרון", "Last"), T("הודעה", "Message"));
            foreach (var x in e.CriticalAndErrors) t.Rows.Add(x.Log, x.Source, x.EventId, x.Level, x.Count, x.LastSeen.ToString("g"), x.SampleMessage ?? "");
            d.Sections.Add(new DetailSection { Title = T("שגיאות חוזרות ביומני האירועים", "Recurring Event Viewer errors"), Table = t });
        }
        if (e.CriticalServices.Count > 0)
        {
            var t = Table("_name", T("שירות", "Service"), T("צפוי", "Expected"), T("בפועל", "Actual"), T("הפעלה", "Start mode"));
            foreach (var x in e.CriticalServices) t.Rows.Add(x.Name, x.DisplayName, x.ExpectedState, x.ActualState, x.StartMode);
            d.Sections.Add(new DetailSection { Title = T("שירותים חיוניים", "Essential services"), Table = t, ActionLabel = T("הפעל מחדש את הנבחרים…", "Restart selected…"),
                BuildPlan = rows => Plans(rows.Select(r => P("service.restart", ("name", (string)r["_name"])))) });
        }
    }
}
