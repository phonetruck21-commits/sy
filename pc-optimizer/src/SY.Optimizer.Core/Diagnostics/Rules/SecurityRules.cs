using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class SecurityRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Security;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var sec = s.Security;
        if (sec is null) yield break;
        var d = sec.Defender;
        var thirdParty = sec.ThirdPartyAntivirus;
        var defenderActive = d?.RealTimeProtection == true && d.AntivirusEnabled != false && d.IsPassiveMode != true;

        if (d is not null && !defenderActive && thirdParty.Count == 0)
            yield return F.Make("sec.av.none", "", Module, Severity.Critical, Confidence.High, "WMI root\\Microsoft\\Windows\\Defender MSFT_MpComputerStatus; root\\SecurityCenter2",
                new("אין הגנת אנטי-וירוס פעילה", "No active antivirus protection"),
                new("ההגנה בזמן אמת של Microsoft Defender כבויה ולא זוהה אנטי-וירוס אחר. המחשב חשוף לנוזקות.", "Microsoft Defender real-time protection is off and no other antivirus was detected. The PC is exposed to malware."),
                new("הפעל את ההגנה בזמן אמת דרך 'אבטחת Windows' > 'הגנה מפני וירוסים ואיומים'.", "Turn on real-time protection in Windows Security > Virus & threat protection."),
                F.NoChangeRisk, new("הגנה מפני נוזקות.", "Malware protection."),
                null, ("realTime", d.RealTimeProtection?.ToString() ?? "?"));

        if (thirdParty.Count > 1)
            yield return F.Make("sec.av.multiple", "", Module, Severity.Medium, Confidence.Medium, "WMI root\\SecurityCenter2 AntiVirusProduct",
                new("מותקנים כמה מוצרי אנטי-וירוס", "Multiple antivirus products installed"),
                new($"זוהו: {string.Join(", ", thirdParty)}. שני מנועי אנטי-וירוס פעילים במקביל גורמים להאטה ולהתנגשויות.", $"Detected: {string.Join(", ", thirdParty)}. Two active antivirus engines cause slowness and conflicts."),
                new("השאר מוצר אחד בלבד (Defender מספיק לרוב המשתמשים) והסר את השאר דרך המסיר הרשמי.", "Keep a single product (Defender suffices for most users) and remove the rest via their official uninstaller."),
                F.NoChangeRisk, new("ביצועים ויציבות.", "Performance and stability."));

        if (d is not null && defenderActive)
        {
            if (d.SignatureAgeDays is >= 3)
                yield return F.Make("sec.defender.signatures", "", Module, d.SignatureAgeDays >= 7 ? Severity.High : Severity.Medium, Confidence.High, "MSFT_MpComputerStatus.AntivirusSignatureAge",
                    new("הגדרות הווירוסים של Defender אינן עדכניות", "Defender definitions are out of date"),
                    new($"החתימות עודכנו לפני {d.SignatureAgeDays} ימים.", $"Definitions were last updated {d.SignatureAgeDays} days ago."),
                    new("עדכן חתימות עכשיו.", "Update definitions now."), F.NoChangeRisk, new("זיהוי איומים חדשים.", "Detects new threats."),
                    FixProposal.Of("defender.updateSignatures"), ("ageDays", d.SignatureAgeDays.ToString()!));
            if (d.QuickScanAgeDays is >= 14)
                yield return F.Make("sec.defender.scanAge", "", Module, Severity.Low, Confidence.High, "MSFT_MpComputerStatus.QuickScanAge",
                    new("לא בוצעה סריקת Defender לאחרונה", "No recent Defender scan"),
                    new($"הסריקה המהירה האחרונה הייתה לפני {d.QuickScanAgeDays} ימים.", $"The last quick scan was {d.QuickScanAgeDays} days ago."),
                    new("הרץ סריקה מהירה.", "Run a quick scan."), new("עומס זמני על המחשב.", "Temporary load."), new("וידוא שהמחשב נקי.", "Confirms the PC is clean."),
                    FixProposal.Of("defender.quickScan"));
            if (d.TamperProtected == false)
                yield return F.Make("sec.defender.tamper", "", Module, Severity.Medium, Confidence.High, "MSFT_MpComputerStatus.IsTamperProtected",
                    new("הגנה מפני שינויים (Tamper Protection) כבויה", "Tamper Protection is off"),
                    new("נוזקה או תוכנה אחרת יכולה לכבות את Defender.", "Malware or other software can turn Defender off."),
                    new("הפעל ב'אבטחת Windows' > 'הגדרות הגנה מפני וירוסים' > 'הגנה מפני שינויים'. (לא ניתן להפעיל מתוכנה – בכוונה.)", "Enable in Windows Security > Virus & threat protection settings > Tamper Protection. (Cannot be enabled by software – by design.)"),
                    F.NoChangeRisk, new("הקשחת ההגנה.", "Hardens protection."));
            if (d.RecentThreats is > 0)
                yield return F.Make("sec.defender.threats", "", Module, Severity.High, Confidence.High, "Get-MpThreatDetection",
                    new($"Defender זיהה {d.RecentThreats} איומים לאחרונה", $"Defender detected {d.RecentThreats} threats recently"),
                    new("ייתכן שהאיומים טופלו, אך כדאי לוודא.", "The threats may have been handled, but verify."),
                    new("פתח 'אבטחת Windows' > 'היסטוריית הגנה' ובדוק שכל האיומים הוסרו. הרץ סריקה מלאה.", "Open Windows Security > Protection history and verify all threats were removed. Run a full scan."),
                    F.NoChangeRisk, new("וידוא ניקיון.", "Confirms cleanup."), FixProposal.Of("defender.fullScan"));
        }
        else if (d is null)
            s.Gap(Module, "Defender", "מצב Microsoft Defender לא זמין (ייתכן שמנוהל ע\"י אנטי-וירוס אחר או חסום)", "Microsoft Defender status unavailable (possibly replaced by another antivirus or blocked)");

        foreach (var fw in sec.Firewall.Where(f => !f.Enabled))
            yield return F.Make("sec.firewall.off", fw.Name, Module, fw.Name == "Public" ? Severity.High : Severity.Medium, Confidence.High, "WMI root\\StandardCimv2 MSFT_NetFirewallProfile",
                new($"חומת האש כבויה בפרופיל {fw.Name}", $"Firewall is off for the {fw.Name} profile"),
                new("חומת האש חוסמת חיבורים נכנסים לא רצויים. כאשר היא כבויה שירותים במחשב חשופים לרשת.", "The firewall blocks unwanted inbound connections. When off, services on the PC are exposed to the network."),
                new("הפעל את חומת האש (אלא אם מוצר אבטחה אחר מנהל אותה – בדוק).", "Turn the firewall on (unless another security product manages it – verify)."),
                new("תוכנות שהסתמכו על חומת אש כבויה יבקשו אישור.", "Apps relying on a disabled firewall will request permission."), new("צמצום חשיפה לרשת.", "Reduced network exposure."),
                FixProposal.Of("firewall.enable", ("profile", fw.Name)));

        if (sec.LastHotfixDate is { } hf)
        {
            var days = (now.DateTime - hf).TotalDays;
            if (days > 35)
                yield return F.Make("sec.updates.old", "", Module, days > 60 ? Severity.High : Severity.Medium, Confidence.Medium, "WMI Win32_QuickFixEngineering.InstalledOn",
                    new("עדכוני Windows לא הותקנו לאחרונה", "Windows updates not installed recently"),
                    new($"העדכון האחרון שזוהה ({sec.LastHotfixId}) הותקן ב-{Fmt.Date(hf)}, לפני {(int)days} ימים. Microsoft משחררת עדכוני אבטחה מדי חודש.", $"The latest detected update ({sec.LastHotfixId}) was installed on {Fmt.Date(hf)}, {(int)days} days ago. Microsoft releases security updates monthly."),
                    new("פתח Windows Update והתקן עדכונים. אם העדכון נכשל – הרץ 'איפוס רכיבי Windows Update' במרכז התיקון.", "Open Windows Update and install updates. If it fails – run 'Reset Windows Update components' in the repair center."),
                    F.NoChangeRisk, new("סגירת פרצות אבטחה.", "Closes security holes."), evidence: ("lastHotfix", Fmt.Date(hf)));
        }

        if (sec.UacEnabled == false)
            yield return F.Make("sec.uac.off", "", Module, Severity.High, Confidence.High, @"Registry HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System\EnableLUA",
                new("בקרת חשבון משתמש (UAC) כבויה", "User Account Control (UAC) is off"),
                new("ללא UAC כל תוכנה רצה עם הרשאות מלאות ויכולה לשנות את המערכת בלי אישור.", "Without UAC every program runs with full rights and can change the system without consent."),
                new("הפעל UAC בלוח הבקרה > חשבונות משתמשים > שינוי הגדרות בקרת חשבון משתמש (דורש אתחול).", "Turn UAC on in Control Panel > User Accounts > Change User Account Control settings (requires restart)."),
                F.NoChangeRisk, new("הגנה משמעותית מפני נוזקות.", "Significant malware protection."));

        if (sec.RdpEnabled == true)
            yield return F.Make("sec.rdp.enabled", "", Module, Severity.Medium, Confidence.High, @"Registry HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server\fDenyTSConnections",
                new("שולחן עבודה מרוחק (RDP) מופעל", "Remote Desktop (RDP) is enabled"),
                new("המחשב מקבל חיבורי שולחן עבודה מרוחק. אם אין בזה צורך – זהו פתח תקיפה נפוץ.", "The PC accepts Remote Desktop connections. If not needed – it is a common attack vector."),
                new("כבה בהגדרות > מערכת > שולחן עבודה מרוחק אם אינו בשימוש. אם נדרש – ודא סיסמה חזקה ו-NLA.", "Turn off in Settings > System > Remote Desktop if unused. If needed – ensure a strong password and NLA."),
                F.NoChangeRisk, new("צמצום חשיפה.", "Reduced exposure."));

        if (sec.SecureBoot == false)
            yield return F.Make("sec.secureBoot.off", "", Module, Severity.Medium, Confidence.High, @"Registry HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State",
                new("Secure Boot כבוי", "Secure Boot is off"),
                new("Secure Boot מונע טעינת קוד זדוני לפני Windows (Bootkits). נדרש גם ל-Windows 11.", "Secure Boot prevents malicious code loading before Windows (bootkits). Also required for Windows 11."),
                new("הפעל ב-BIOS/UEFI. לפני כן ודא שהדיסק במבנה GPT ושהמערכת במצב UEFI – אחרת המחשב לא יעלה. מומלץ לטכנאי.", "Enable in BIOS/UEFI. First make sure the disk is GPT and boots in UEFI mode – otherwise the PC won't boot. Technician recommended."),
                new("הפעלה במערכת שאינה UEFI/GPT תמנע עלייה.", "Enabling on a non-UEFI/GPT system prevents boot."), new("הגנה ברמת האתחול.", "Boot-level protection."));
        else if (sec.SecureBoot is null)
            s.Gap(Module, "Secure Boot", "מצב Secure Boot לא זמין (מערכת Legacy BIOS או חוסר הרשאה)", "Secure Boot state unavailable (Legacy BIOS or insufficient rights)");

        if (sec.Tpm is { } tpm)
        {
            if (!tpm.Present)
                yield return F.Make("sec.tpm.missing", "", Module, Severity.Low, Confidence.Medium, "WMI root\\CIMV2\\Security\\MicrosoftTpm Win32_Tpm",
                    new("לא זוהה שבב TPM", "No TPM detected"),
                    new("TPM נדרש להצפנת BitLocker ול-Windows 11. ייתכן שהוא כבוי ב-BIOS (fTPM/PTT).", "TPM is needed for BitLocker and Windows 11. It may be disabled in BIOS (fTPM/PTT)."),
                    new("בדוק ב-BIOS אפשרות Intel PTT / AMD fTPM.", "Check BIOS for Intel PTT / AMD fTPM."), F.NoChangeRisk, new("תמיכה בהצפנה ושדרוג.", "Enables encryption and upgrade."));
            else if (tpm.SpecVersion is { } sv && !sv.TrimStart().StartsWith("2.", StringComparison.Ordinal))
                yield return F.Make("sec.tpm.old", "", Module, Severity.Low, Confidence.Medium, "Win32_Tpm.SpecVersion",
                    new("גרסת TPM ישנה (1.2)", "Old TPM version (1.2)"),
                    new("Windows 11 דורש TPM 2.0.", "Windows 11 requires TPM 2.0."), new("בדוק עדכון קושחה ל-TPM אצל יצרן המחשב.", "Check for a TPM firmware update from the PC maker."), F.NoChangeRisk, new("תאימות.", "Compatibility."));
        }
        else s.Gap(Module, "TPM", "מצב TPM דורש הרשאות מנהל או אינו זמין", "TPM state requires administrator rights or is unavailable");

        var sysBl = sec.BitLocker.FirstOrDefault(b => b.Drive.StartsWith("C", StringComparison.OrdinalIgnoreCase));
        if (sysBl is not null && s.Machine.IsLaptop == true && !sysBl.ProtectionStatus.Equals("On", StringComparison.OrdinalIgnoreCase))
            yield return F.Make("sec.bitlocker.off", "", Module, Severity.Medium, Confidence.High, "WMI Win32_EncryptableVolume",
                new("כונן המערכת במחשב הנייד אינו מוצפן", "Laptop system drive is not encrypted"),
                new("אם המחשב יאבד או ייגנב – ניתן לקרוא את כל הקבצים מהדיסק.", "If the laptop is lost or stolen, all files can be read from the disk."),
                new("שקול להפעיל BitLocker / הצפנת מכשיר ולשמור את מפתח השחזור במקום בטוח (חשבון Microsoft או הדפסה).", "Consider enabling BitLocker / Device Encryption and store the recovery key safely (Microsoft account or printout)."),
                new("אובדן מפתח השחזור = אובדן גישה לנתונים.", "Losing the recovery key means losing access to data."), new("הגנה על מידע אישי.", "Protects personal data."));
        else if (sec.BitLocker.Count == 0 && !s.IsElevated)
            s.Gap(Module, "BitLocker", "מצב BitLocker דורש הרשאות מנהל", "BitLocker state requires administrator rights");

        var enabledAccounts = sec.Accounts.Where(a => a.Enabled).ToList();
        var guest = enabledAccounts.FirstOrDefault(a => a.IsBuiltIn && a.Name.Equals("Guest", StringComparison.OrdinalIgnoreCase));
        if (guest is not null)
            yield return F.Make("sec.accounts.guest", "", Module, Severity.Medium, Confidence.High, "WMI Win32_UserAccount",
                new("חשבון האורח (Guest) מופעל", "Guest account is enabled"),
                new("חשבון אורח מאפשר כניסה ללא סיסמה.", "The Guest account allows sign-in without a password."),
                new("השבת את חשבון האורח בניהול המחשב > משתמשים וקבוצות מקומיים.", "Disable it in Computer Management > Local Users and Groups."), F.NoChangeRisk, new("צמצום גישה לא מורשית.", "Reduces unauthorised access."));

        foreach (var a in enabledAccounts.Where(a => a.IsAdmin && !a.PasswordRequired))
            yield return F.Make("sec.accounts.noPassword", a.Name, Module, Severity.High, Confidence.Medium, "WMI Win32_UserAccount.PasswordRequired",
                new($"חשבון מנהל ללא חובת סיסמה: {a.Name}", $"Administrator account without required password: {a.Name}"),
                new("ייתכן שהחשבון ללא סיסמה. חשבונות Microsoft מקושרים עשויים להיראות כך גם כשיש סיסמה – יש לאמת.", "The account may have no password. Linked Microsoft accounts may look like this even with a password – verify."),
                new("ודא שלחשבון יש סיסמה חזקה או PIN של Windows Hello.", "Make sure the account has a strong password or Windows Hello PIN."), F.NoChangeRisk, new("הגנה על המחשב.", "Protects the PC."));

        var admins = enabledAccounts.Count(a => a.IsAdmin);
        if (admins > 2)
            yield return F.Make("sec.accounts.admins", "", Module, Severity.Low, Confidence.High, "Local group Administrators (S-1-5-32-544)",
                new($"{admins} חשבונות עם הרשאות מנהל", $"{admins} accounts with administrator rights"),
                new($"חשבונות מנהל: {string.Join(", ", enabledAccounts.Where(a => a.IsAdmin).Select(a => a.Name))}. כל חשבון מנהל נוסף מרחיב את הסיכון.", $"Administrators: {string.Join(", ", enabledAccounts.Where(a => a.IsAdmin).Select(a => a.Name))}. Each extra admin increases risk."),
                new("השאר הרשאות מנהל רק למי שצריך. עבודה יומיומית מומלצת בחשבון רגיל.", "Keep admin rights only for those who need them. Use a standard account day to day."), F.NoChangeRisk, new("צמצום סיכון.", "Reduced risk."));

        foreach (var t in sec.RemoteTools)
            yield return F.Make("sec.remoteTool", t.Name, Module, t.Running ? Severity.Medium : Severity.Low, Confidence.High, t.Evidence,
                new($"תוכנת שליטה מרחוק: {t.Name}" + (t.Running ? " (פעילה)" : ""), $"Remote access software: {t.Name}" + (t.Running ? " (running)" : "")),
                new("תוכנות שליטה מרחוק לגיטימיות, אך משמשות גם נוכלים ('תמיכה טכנית' מזויפת). ודא שאתה מכיר ומאשר אותה.", "Remote access tools are legitimate but also used by scammers (fake 'tech support'). Make sure you know and approve it."),
                new("אם אינך מזהה את התוכנה או לא התקנת אותה – הסר אותה והחלף סיסמאות.", "If you don't recognise it or didn't install it – remove it and change passwords."),
                F.NoChangeRisk, new("מניעת גישה לא מורשית.", "Prevents unauthorised access."));

        foreach (var p in sec.SuspiciousProcesses)
            yield return F.Make("sec.process.suspicious", p.Name.ToLowerInvariant() + "|" + p.Path, Module, Severity.Medium, Confidence.Low, "Running processes + Authenticode",
                new($"תהליך לא חתום רץ ממיקום חריג: {p.Name}", $"Unsigned process running from an unusual location: {p.Name}"),
                new($"הנתיב: {p.Path}. תוכנות לגיטימיות רבות רצות מ-AppData ללא חתימה, ולכן זה אינו הוכחה לנוזקה.", $"Path: {p.Path}. Many legitimate apps run unsigned from AppData, so this is not proof of malware."),
                new("אם אינך מזהה את התוכנה – הרץ סריקת Defender מלאה.", "If you don't recognise it – run a full Defender scan."),
                F.NoChangeRisk, new("זיהוי נוזקה אפשרית.", "Detect possible malware."), FixProposal.Of("defender.quickScan"));

        var publicListeners = sec.ListeningPorts.Where(l => (l.Address is "0.0.0.0" or "::") && l.Pid > 4 && l.Port is not (135 or 139 or 445 or 5040 or 7680) && l.Port < 49152).ToList();
        if (publicListeners.Count > 0)
            yield return F.Make("sec.ports.listening", "", Module, Severity.Info, Confidence.Medium, "MSFT_NetTCPConnection (Listen)",
                new($"{publicListeners.Count} פורטים מאזינים לכל הרשתות", $"{publicListeners.Count} ports listening on all networks"),
                new($"פורטים: {string.Join(", ", publicListeners.Take(12).Select(l => $"{l.Port} ({l.ProcessName ?? l.Pid.ToString()})"))}. חומת האש מגנה עליהם כשהיא פעילה.", $"Ports: {string.Join(", ", publicListeners.Take(12).Select(l => $"{l.Port} ({l.ProcessName ?? l.Pid.ToString()})"))}. The firewall protects them when enabled."),
                new("ודא שאתה מזהה את התוכנות המאזינות.", "Make sure you recognise the listening programs."), F.NoChangeRisk, new("מודעות לחשיפה.", "Exposure awareness."));

        if (sec.BrowserExtensions.Count > 0)
        {
            var count = sec.BrowserExtensions.Count(e => e.Enabled);
            if (count > 15)
                yield return F.Make("sec.extensions.many", "", Module, Severity.Low, Confidence.High, "Browser profile extension folders",
                    new($"{count} תוספי דפדפן פעילים", $"{count} active browser extensions"),
                    new("תוספים רבים מאטים את הדפדפן, וחלקם אוספים מידע. רשימה מלאה במסך 'אבטחה'.", "Many extensions slow the browser and some collect data. Full list on the Security page."),
                    new("הסר תוספים שאינך מכיר או משתמש בהם, מתוך הגדרות הדפדפן.", "Remove extensions you don't recognise or use, from the browser settings."), F.NoChangeRisk, new("פרטיות וביצועים.", "Privacy and performance."));
        }
    }
}
