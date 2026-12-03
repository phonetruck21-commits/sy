using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class SoftwareRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Software;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        if (s.Programs is not { } programs) yield break;

        foreach (var p in programs)
        {
            var note = SoftwareKnowledge.BloatwareNote(p.Name);
            if (note is null) continue;
            var fix = p.IsStoreApp ? FixProposal.Of("software.uninstallStoreApp", ("package", p.Key))
                    : p.UninstallString is not null ? FixProposal.Of("software.uninstall", ("key", p.Key)) : null;
            yield return F.Make("software.bloat", p.Key, Module, Severity.Low, Confidence.Medium, p.IsStoreApp ? "Get-AppxPackage" : "Registry Uninstall keys",
                new($"תוכנה שייתכן שמיותרת: {p.Name}", $"Possibly unnecessary software: {p.Name}"),
                new($"{note.He}. ייתכן שהיא בשימוש – ההחלטה שלך.", $"{note.En}. It may be in use – your decision."),
                new("אם אינך משתמש בה – הסר דרך המסיר הרשמי.", "If unused – remove using the official uninstaller."),
                new("הסרה אינה הפיכה; יש להתקין מחדש במידת הצורך.", "Removal is not reversible; reinstall if needed."),
                new("פחות תהליכי רקע ופרסומות.", "Fewer background processes and ads."), fix,
                ("publisher", p.Publisher ?? "-"), ("version", p.Version ?? "-"));
        }

        // Duplicate products (same normalized name, several versions)
        var groups = programs.Where(p => !p.IsStoreApp && !SoftwareKnowledge.AllowsSideBySide(p.Name))
            .GroupBy(p => SoftwareKnowledge.NormalizeName(p.Name)).Where(g => g.Key.Length >= 3 && g.Count() > 1);
        foreach (var g in groups)
            yield return F.Make("software.duplicate", g.Key, Module, Severity.Low, Confidence.Low, "Registry Uninstall keys",
                new($"ייתכן שמותקנות כמה גרסאות של {g.First().Name}", $"Several versions of {g.First().Name} may be installed"),
                new($"נמצאו: {string.Join(" | ", g.Select(x => $"{x.Name} {x.Version}"))}. לפעמים זה מכוון (תאימות).", $"Found: {string.Join(" | ", g.Select(x => $"{x.Name} {x.Version}"))}. Sometimes intentional (compatibility)."),
                new("בדוק אם הגרסה הישנה עדיין נחוצה והסר אותה במסך 'תוכנות'.", "Check whether the older version is still needed and remove it on the Software page."),
                F.NoChangeRisk, new("פינוי מקום וצמצום עדכונים כפולים.", "Frees space and reduces duplicate updaters."));

        // Unused programs (only where UserAssist data exists)
        var withUsage = programs.Where(p => p.LastUsed is not null).ToList();
        foreach (var p in withUsage.Where(p => (now.DateTime - p.LastUsed!.Value).TotalDays > 183 && (p.SizeBytes ?? 0) > 200UL * 1024 * 1024))
            yield return F.Make("software.unused", p.Key, Module, Severity.Info, Confidence.Low, p.LastUsedSource ?? "UserAssist",
                new($"לא נעשה שימוש ב-{p.Name} מזה חצי שנה", $"{p.Name} not used for 6+ months"),
                new($"הפעלה אחרונה שנרשמה: {Fmt.Date(p.LastUsed!.Value)}. הנתון מבוסס על הפעלות מהממשק הגרפי בלבד ולכן ודאות נמוכה.", $"Last recorded launch: {Fmt.Date(p.LastUsed!.Value)}. Based on GUI launches only, hence low confidence."),
                new("אם אינך צריך אותה – שקול להסיר.", "If you don't need it – consider removing it."),
                F.NoChangeRisk, new($"פינוי {Fmt.Bytes(p.SizeBytes ?? 0)}.", $"Frees {Fmt.Bytes(p.SizeBytes ?? 0)}."),
                p.UninstallString is not null && !p.IsStoreApp ? FixProposal.Of("software.uninstall", ("key", p.Key)) : null);

        if (programs.Count > 0 && withUsage.Count == 0)
            s.Gap(Module, "Program usage", "נתוני שימוש אחרון בתוכנות אינם זמינים במחשב זה (UserAssist ריק או מושבת)", "Program last-use data is not available on this PC (UserAssist empty or disabled)");
    }
}
