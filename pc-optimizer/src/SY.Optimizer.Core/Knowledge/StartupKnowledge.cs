using System.Text.RegularExpressions;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Knowledge;

/// <summary>Classifies startup entries into essential / optional / suspicious / needs-review using documented rules.</summary>
public static class StartupKnowledge
{
    static readonly Regex Essential = new(@"SecurityHealth|Windows ?Defender|MsMpEng|ctfmon|RtkAudUService|Realtek|Synaptics|ELAN|Alps|SynTP|igfx|Intel\(R\) Graphics|Intel Graphics|NVIDIA Display|AMD (Radeon|Software)|RadeonSoftware|Bluetooth|Dolby|Waves ?MaxxAudio|Conexant|IAStorIcon|SurfaceService|Surface ?DTX|Pen ?Service|Touch|HotKey|Fn ?Key|Lenovo ?(Vantage|Hotkeys)|HP ?(Hotkey|Audio)|Dell ?(Audio|Peripheral)|ASUS ?(Optimization|ATK)|BitLocker|VMware Tools|VBoxTray", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex Optional = new(@"OneDrive|Teams|Spotify|Discord|Steam|Epic ?Games|EpicGamesLauncher|Skype|Zoom|Slack|WhatsApp|Telegram|Dropbox|Google ?Drive|iCloud|iTunes|Adobe|Acrobat|Creative Cloud|CCXProcess|Edge.*(Autolaunch|Startup)|MicrosoftEdgeAutoLaunch|GoogleUpdate|Google Update|Update(r)?\b|Updater|Uplay|Ubisoft|Origin|EA ?app|Battle\.net|GOG|Opera|Brave|Chrome|Firefox|Messenger|Cortana|Phone ?Link|Your ?Phone|Copilot|Java ?Update|jusched|Logitech|Razer|Corsair|SteelSeries|CCleaner|uTorrent|BitTorrent|qBittorrent|Grammarly|Notion|Evernote|Webex|AnyDesk|TeamViewer", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex SuspiciousLocation = new(@"\\AppData\\Local\\Temp\\|\\Windows\\Temp\\|\\Users\\Public\\|\\ProgramData\\[^\\]+\.exe|\\AppData\\Roaming\\[^\\]+\.exe$|\\Downloads\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex ScriptHost = new(@"\b(powershell|pwsh|wscript|cscript|mshta|rundll32|regsvr32)(\.exe)?\b.*(-enc|-encodedcommand|-w(indowstyle)? hidden|http[s]?://|javascript:|vbscript:)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static (StartupCategory Category, Bi Reason) Classify(StartupItem item)
    {
        var text = $"{item.Name} {item.Command} {item.Publisher}";
        var path = item.ExecutablePath ?? item.Command;

        if (ScriptHost.IsMatch(item.Command))
            return (StartupCategory.Suspicious, new("מפעיל סקריפט מוסתר או מקודד / מוריד מהאינטרנט – דפוס נפוץ בנוזקות. מומלץ לבדוק לפני הסרה.", "Launches a hidden/encoded script or downloads from the internet – a pattern common in malware. Review before removal."));

        if (!item.FileExists && item.ExecutablePath is not null)
            return (StartupCategory.NeedsReview, new("הקובץ שהפריט מפעיל לא קיים – כנראה שארית של תוכנה שהוסרה.", "The target file does not exist – probably a leftover from an uninstalled program."));

        if (SuspiciousLocation.IsMatch(path) && item.Signature != SignatureState.Signed)
            return (StartupCategory.Suspicious, new("רץ מתיקייה זמנית/ציבורית ללא חתימה דיגיטלית תקפה. שם או מיקום לא מוכר אינם הוכחה לנוזקה – יש לבדוק.", "Runs from a temp/public folder without a valid signature. An unfamiliar name or location is not proof of malware – review it."));

        if (Essential.IsMatch(text) && item.Signature != SignatureState.Invalid)
            return (StartupCategory.Essential, new("רכיב מערכת, אבטחה או מנהל התקן חומרה (שמע, מגע, מקלדת, גרפיקה).", "System, security or hardware driver component (audio, touch, keyboard, graphics)."));

        if (item.Signature == SignatureState.Invalid)
            return (StartupCategory.Suspicious, new("חתימה דיגיטלית לא תקפה.", "Invalid digital signature."));

        if (Optional.IsMatch(text))
            return (StartupCategory.Optional, new("תוכנה נוחה אך לא הכרחית לעליית המחשב. ניתן להפעיל ידנית בעת הצורך.", "Convenient but not required at boot. Can be started manually when needed."));

        if (item.Signature == SignatureState.Signed)
            return (StartupCategory.Optional, new("תוכנה חתומה של צד שלישי. השבתה בטוחה בדרך כלל, אך בדוק אם היא דרושה לך.", "Signed third-party program. Usually safe to disable, but check whether you need it."));

        return (StartupCategory.NeedsReview, new("אין מספיק מידע לסיווג (אין חתימה או יצרן מזוהה). מומלץ לבדוק ידנית.", "Not enough information to classify (no signature or known publisher). Review manually."));
    }
}
