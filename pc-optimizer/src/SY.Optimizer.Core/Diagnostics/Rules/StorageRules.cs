using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class StorageRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Storage;
    const ulong GB = 1024UL * 1024 * 1024;
    const ulong MB = 1024UL * 1024;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var st = s.Storage;
        if (st is null) yield break;

        foreach (var v in st.Volumes.Where(v => v.TotalBytes > 0 && v.DriveType == "Fixed"))
        {
            var critical = v.IsSystem ? (v.FreePercent < 10 || v.FreeBytes < 10 * GB) : v.FreePercent < 5;
            var warn = v.IsSystem ? (v.FreePercent < 20 || v.FreeBytes < 25 * GB) : v.FreePercent < 10;
            if (!critical && !warn) continue;
            yield return F.Make("storage.lowFree", v.Name, Module, critical ? Severity.High : Severity.Medium, Confidence.High, "WMI Win32_LogicalDisk / DriveInfo",
                new($"מקום פנוי נמוך בכונן {v.Name}", $"Low free space on {v.Name}"),
                new($"נותרו {Fmt.Bytes(v.FreeBytes)} פנויים ({Fmt.Pct(v.FreePercent)}) מתוך {Fmt.Bytes(v.TotalBytes)}." + (v.IsSystem ? " בכונן המערכת זה פוגע בעדכונים, בקובץ ההחלפה ובביצועים." : ""),
                    $"{Fmt.Bytes(v.FreeBytes)} free ({Fmt.Pct(v.FreePercent)}) of {Fmt.Bytes(v.TotalBytes)}." + (v.IsSystem ? " On the system drive this hurts updates, the page file and performance." : "")),
                new("נקה קבצים זמניים ומטמון, ובדוק את רשימת הקבצים והתיקיות הגדולים ביותר.", "Clean temporary files and caches and review the largest files and folders."),
                F.NoChangeRisk, new("יציבות וביצועים.", "Stability and performance."), evidence: new[] { ("free", Fmt.Bytes(v.FreeBytes)), ("total", Fmt.Bytes(v.TotalBytes)) });
        }

        foreach (var c in st.Cleanup.Where(c => c.SafeByDefault && !c.IsPersonal && c.SizeBytes >= 200 * MB))
            yield return F.Make("storage.cleanup", c.Kind.ToString(), Module, c.SizeBytes >= 5 * GB ? Severity.Medium : Severity.Low, Confidence.High, string.Join("; ", c.Roots),
                new($"ניתן לפנות {Fmt.Bytes(c.SizeBytes)}: {c.Title.He}", $"{Fmt.Bytes(c.SizeBytes)} can be freed: {c.Title.En}"),
                c.Description,
                new("סקור את רשימת הקבצים ואשר ניקוי. קבצים נעולים ידולגו אוטומטית.", "Review the file list and approve cleanup. Locked files are skipped automatically."),
                new("מחיקה לצמיתות של קבצים זמניים. אינה כוללת סיסמאות, עוגיות או היסטוריית דפדפן.", "Permanent deletion of temporary files. Does not include passwords, cookies or browser history."),
                new($"פינוי עד {Fmt.Bytes(c.SizeBytes)}.", $"Frees up to {Fmt.Bytes(c.SizeBytes)}."),
                FixProposal.Of("cleanup.category", ("kind", c.Kind.ToString())), ("files", c.FileCount.ToString()), ("size", Fmt.Bytes(c.SizeBytes)));

        if (st.RecycleBin is { } rb && rb.SizeBytes >= 1 * GB)
            yield return F.Make("storage.recycleBin", "", Module, Severity.Low, Confidence.High, "SHQueryRecycleBin",
                new($"סל המיחזור מכיל {Fmt.Bytes(rb.SizeBytes)}", $"Recycle Bin holds {Fmt.Bytes(rb.SizeBytes)}"),
                new($"{rb.ItemCount} פריטים בסל המיחזור תופסים מקום בדיסק.", $"{rb.ItemCount} items in the Recycle Bin take disk space."),
                new("ודא שאין שם קבצים שתרצה לשחזר, ואז רוקן.", "Make sure nothing there needs restoring, then empty it."),
                new("הקבצים יימחקו לצמיתות.", "Files are deleted permanently."), new($"פינוי {Fmt.Bytes(rb.SizeBytes)}.", $"Frees {Fmt.Bytes(rb.SizeBytes)}."),
                FixProposal.Of("recyclebin.empty"));

        var personal = st.Cleanup.Where(c => c.IsPersonal && c.SizeBytes >= 1 * GB).ToList();
        foreach (var c in personal)
            yield return F.Make("storage.personalReview", c.Kind.ToString(), Module, Severity.Info, Confidence.High, string.Join("; ", c.Roots),
                new($"{c.Title.He}: {Fmt.Bytes(c.SizeBytes)} לבדיקה", $"{c.Title.En}: {Fmt.Bytes(c.SizeBytes)} to review"),
                c.Description,
                new("אלו קבצים אישיים – בחר ידנית מה להעביר לסל המיחזור במסך 'אחסון'. דבר לא נבחר מראש.", "These are personal files – select manually what to move to the Recycle Bin on the Storage page. Nothing is pre-selected."),
                F.NoChangeRisk, new($"פוטנציאל פינוי עד {Fmt.Bytes(c.SizeBytes)}.", $"Up to {Fmt.Bytes(c.SizeBytes)} potential."), evidence: ("files", c.FileCount.ToString()));

        if (st.Duplicates is { Count: > 0 } dups)
        {
            var wasted = dups.Aggregate(0UL, (a, d) => a + d.WastedBytes);
            if (wasted >= 500 * MB)
                yield return F.Make("storage.duplicates", "", Module, Severity.Info, Confidence.High, "SHA-256 content hash comparison",
                    new($"קבצים כפולים תופסים {Fmt.Bytes(wasted)}", $"Duplicate files waste {Fmt.Bytes(wasted)}"),
                    new($"נמצאו {dups.Count} קבוצות של קבצים זהים בתוכן (אומת באמצעות Hash).", $"Found {dups.Count} groups of files with identical content (verified by hash)."),
                    new("בחר במסך 'אחסון' אילו עותקים להעביר לסל המיחזור. השאר לפחות עותק אחד מכל קובץ.", "On the Storage page select which copies to move to the Recycle Bin. Keep at least one copy of each."),
                    F.NoChangeRisk, new($"פוטנציאל פינוי {Fmt.Bytes(wasted)}.", $"Potential {Fmt.Bytes(wasted)}."));
        }

        if (st.LeftoverFolders.Count > 0)
            yield return F.Make("storage.leftovers", "", Module, Severity.Info, Confidence.Low, "Program Files / AppData vs. installed programs",
                new($"{st.LeftoverFolders.Count} תיקיות שנראות כשאריות של תוכנות שהוסרו", $"{st.LeftoverFolders.Count} folders look like leftovers of removed programs"),
                new("תיקיות בשמות יצרנים/תוכנות שאינן מופיעות עוד ברשימת התוכנות המותקנות. ההתאמה לפי שם בלבד ולכן ודאות נמוכה.", "Folders named after vendors/programs no longer installed. Matching is by name only, hence low confidence."),
                new("בדוק ידנית לפני מחיקה. הכלי אינו מוחק תיקיות אלו אוטומטית.", "Review manually before deleting. The tool does not delete these automatically."),
                F.NoChangeRisk, new("פינוי מקום.", "Frees space."), evidence: ("folders", string.Join("; ", st.LeftoverFolders.Take(10))));
    }
}
