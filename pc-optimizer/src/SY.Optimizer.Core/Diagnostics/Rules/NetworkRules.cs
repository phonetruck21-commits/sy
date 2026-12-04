using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Diagnostics.Rules;

public sealed class NetworkRules : IRuleSet
{
    public ModuleKind Module => ModuleKind.Network;

    public IEnumerable<Finding> Evaluate(SystemSnapshot s, DateTimeOffset now)
    {
        var n = s.Network;
        if (n is null) yield break;
        var up = n.Adapters.Where(a => a.Status == "Up" && !a.IsVirtual).ToList();

        if (up.Count == 0)
        {
            yield return F.Make("net.noAdapter", "", Module, Severity.High, Confidence.High, "System.Net.NetworkInformation",
                new("אין חיבור רשת פעיל", "No active network connection"),
                new("לא נמצא מתאם רשת מחובר (כבל או Wi-Fi).", "No connected network adapter (cable or Wi-Fi) was found."),
                new("בדוק כבל/מצב טיסה/מתג Wi-Fi ושמנהל ההתקן של כרטיס הרשת מותקן.", "Check the cable, airplane mode, Wi-Fi switch and that the network driver is installed."), F.NoChangeRisk, new("חיבור לרשת.", "Network connectivity."));
            yield break;
        }

        foreach (var a in up.Where(a => a.HasApipaAddress && a.IPv4.All(ip => ip.StartsWith("169.254.", StringComparison.Ordinal))))
            yield return F.Make("net.apipa", a.Name, Module, Severity.High, Confidence.High, "System.Net.NetworkInformation IPv4",
                new($"המתאם {a.Name} לא קיבל כתובת IP מהנתב", $"Adapter {a.Name} did not get an IP from the router"),
                new("כתובת 169.254.x.x פירושה שהמחשב לא קיבל כתובת משרת DHCP (הנתב).", "A 169.254.x.x address means the PC got no address from DHCP (the router)."),
                new("הפעל מחדש את הנתב ונסה חידוש כתובת IP.", "Restart the router and try renewing the IP address."), new("החיבור ינותק לרגע.", "The connection drops briefly."), new("החזרת חיבור.", "Restores connectivity."),
                FixProposal.Of("net.renewIp"));

        var gw = n.Pings.FirstOrDefault(p => p.Label == "gateway");
        var inet = n.Pings.Where(p => p.Label == "internet").ToList();

        if (n.InternetReachable == false)
        {
            var gwOk = gw is { Received: > 0 };
            yield return F.Make("net.noInternet", "", Module, Severity.High, Confidence.High, "Ping + HTTP connectivity test (msftconnecttest.com)",
                new("אין גישה לאינטרנט", "No internet access"),
                new(gwOk ? "הנתב עונה אך אין יציאה לאינטרנט – התקלה כנראה בנתב/ספק או ב-DNS." : "גם הנתב אינו עונה – התקלה כנראה בחיבור המקומי (כבל, Wi-Fi או נתב).",
                    gwOk ? "The router responds but there is no internet – the fault is likely the router/ISP or DNS." : "The router doesn't respond either – the fault is likely local (cable, Wi-Fi or router)."),
                new(gwOk ? "הפעל מחדש את הנתב/מודם. אם נמשך – פנה לספק. נסה ניקוי מטמון DNS." : "בדוק חיבור פיזי ו-Wi-Fi, הפעל מחדש נתב.", gwOk ? "Restart the router/modem. If it persists – contact your ISP. Try flushing DNS." : "Check physical connection and Wi-Fi; restart the router."),
                F.NoChangeRisk, new("החזרת גישה לאינטרנט.", "Restores internet access."), gwOk ? FixProposal.Of("net.flushDns") : null, ("detail", n.InternetCheckDetail ?? "-"));
        }

        if (gw is { Sent: > 0 } && gw.LossPercent >= 2)
            yield return F.Make("net.loss.gateway", "", Module, gw.LossPercent >= 10 ? Severity.High : Severity.Medium, Confidence.Medium, $"ICMP ping {gw.Target} ×{gw.Sent}",
                new($"איבוד חבילות לנתב: {Fmt.Pct(gw.LossPercent)}", $"Packet loss to router: {Fmt.Pct(gw.LossPercent)}"),
                new("איבוד חבילות ברשת המקומית מעיד על Wi-Fi חלש/עמוס, הפרעות או כבל פגום.", "Local packet loss indicates weak/congested Wi-Fi, interference or a bad cable."),
                new("התקרב לנתב, עבור לתדר 5GHz או לחיבור כבל, והחלף כבל רשת אם יש.", "Move closer to the router, switch to 5GHz or a cable, and replace the network cable if used."), F.NoChangeRisk, new("חיבור יציב.", "Stable connection."));

        foreach (var p in inet.Where(p => p.Received > 0 && p.LossPercent >= 3))
            yield return F.Make("net.loss.internet", p.Target, Module, p.LossPercent >= 10 ? Severity.High : Severity.Medium, Confidence.Medium, $"ICMP ping {p.Target} ×{p.Sent}",
                new($"איבוד חבילות לאינטרנט ({p.Target}): {Fmt.Pct(p.LossPercent)}", $"Packet loss to internet ({p.Target}): {Fmt.Pct(p.LossPercent)}"),
                new(gw is { LossPercent: < 2 } ? "הרשת המקומית תקינה, ולכן האיבוד כנראה אצל ספק האינטרנט." : "ייתכן שמקור הבעיה ברשת המקומית.", gw is { LossPercent: < 2 } ? "The local network is fine, so the loss is likely at the ISP." : "The problem may be on the local network."),
                new("בצע בדיקה חוזרת. אם נמשך – פנה לספק עם תוצאות הבדיקה.", "Re-test. If it persists – contact the ISP with these results."), F.NoChangeRisk, new("חיבור יציב.", "Stable connection."));

        var bestInet = inet.Where(p => p.AvgMs is not null).OrderBy(p => p.AvgMs).FirstOrDefault();
        if (bestInet?.AvgMs is >= 100)
            yield return F.Make("net.latency", "", Module, bestInet.AvgMs >= 200 ? Severity.Medium : Severity.Low, Confidence.Medium, $"ICMP ping {bestInet.Target}",
                new($"זמן תגובה גבוה לאינטרנט: {Fmt.Num(bestInet.AvgMs.Value)}ms", $"High internet latency: {Fmt.Num(bestInet.AvgMs.Value)}ms"),
                new("השהיה גבוהה פוגעת בשיחות וידאו ובמשחקים.", "High latency hurts video calls and games."),
                new("בדוק אם הורדות/גיבוי לענן רצים ברקע, ונסה חיבור כבל.", "Check for background downloads/cloud backup and try a wired connection."), F.NoChangeRisk, new("תגובה מהירה יותר.", "Snappier response."));

        if (n.Dns is { } dns)
        {
            if (!dns.Success && n.InternetReachable != false)
                yield return F.Make("net.dns.fail", "", Module, Severity.High, Confidence.Medium, "System.Net.Dns resolution test",
                    new("כשל בתרגום שמות (DNS)", "DNS resolution failure"),
                    new($"תרגום {dns.HostName} נכשל: {dns.Error}", $"Resolving {dns.HostName} failed: {dns.Error}"),
                    new("נקה מטמון DNS. אם נמשך – בדוק את שרתי ה-DNS המוגדרים בנתב.", "Flush the DNS cache. If it persists – check the router's DNS servers."), F.NoChangeRisk, new("גלישה תקינה.", "Normal browsing."), FixProposal.Of("net.flushDns"));
            else if (dns.Milliseconds is >= 300)
                yield return F.Make("net.dns.slow", "", Module, Severity.Low, Confidence.Low, "System.Net.Dns resolution test",
                    new($"DNS איטי: {Fmt.Num(dns.Milliseconds.Value)}ms", $"Slow DNS: {Fmt.Num(dns.Milliseconds.Value)}ms"),
                    new("תרגום שמות איטי מאט את פתיחת האתרים.", "Slow name resolution delays opening websites."),
                    new("נקה מטמון DNS; שקול שרתי DNS מהירים בנתב.", "Flush DNS; consider faster DNS servers on the router."), F.NoChangeRisk, new("גלישה מהירה יותר.", "Faster browsing."), FixProposal.Of("net.flushDns"));
        }

        if (n.Wifi is { } w && w.SignalQualityPercent < 45)
            yield return F.Make("net.wifi.weak", "", Module, w.SignalQualityPercent < 25 ? Severity.High : Severity.Medium, Confidence.High, "Native WiFi API (WlanQueryInterface)",
                new($"קליטת Wi-Fi חלשה: {w.SignalQualityPercent}%", $"Weak Wi-Fi signal: {w.SignalQualityPercent}%"),
                new($"עוצמת האות לרשת {w.Ssid} נמוכה – גורם לאיטיות ולניתוקים.", $"Signal to {w.Ssid} is weak – causes slowness and drops."),
                new("התקרב לנתב, הרחק ממכשולים, או הוסף מגדיל טווח/Mesh.", "Move closer to the router, away from obstacles, or add an extender/mesh."), F.NoChangeRisk, new("חיבור יציב ומהיר.", "Stable, faster connection."));

        if (n.Proxy is { } px && (px.Enabled || px.AutoConfigUrl is not null || px.WinHttpProxy is not null))
            yield return F.Make("net.proxy", "", Module, Severity.Low, Confidence.Medium, @"Registry HKCU\...\Internet Settings, WinHTTP",
                new("מוגדר שרת Proxy", "A proxy server is configured"),
                new($"Proxy: {px.Server ?? px.AutoConfigUrl ?? px.WinHttpProxy}. אם לא הוגדר בכוונה (למשל ע\"י מקום העבודה) – זה עלול לנבע מתוכנה זדונית או פרסומית.", $"Proxy: {px.Server ?? px.AutoConfigUrl ?? px.WinHttpProxy}. If not set intentionally (e.g. by your workplace) it may come from malicious or adware software."),
                new("ודא שה-Proxy מוכר. אם לא – כבה אותו בהגדרות > רשת ואינטרנט > Proxy.", "Make sure it is known. If not – turn it off in Settings > Network & internet > Proxy."), F.NoChangeRisk, new("גלישה ישירה ובטוחה.", "Direct, safer browsing."));

        foreach (var vpn in n.Adapters.Where(a => a.IsVpn && a.Status == "Up"))
            yield return F.Make("net.vpn", vpn.Name, Module, Severity.Info, Confidence.Medium, "Network adapters",
                new($"מתאם VPN פעיל: {vpn.Description}", $"Active VPN adapter: {vpn.Description}"),
                new("VPN עשוי להשפיע על מהירות, DNS וגישה לרשת המקומית.", "A VPN may affect speed, DNS and local network access."),
                new("אם יש בעיות גלישה – נסה לנתק את ה-VPN ולבדוק שוב.", "If browsing has issues – disconnect the VPN and re-test."), F.NoChangeRisk, new("אבחון מדויק יותר.", "More accurate diagnosis."));

        foreach (var a in up.Where(a => a.Type == "Ethernet" && a.SpeedBps is > 0 and <= 100_000_000))
            yield return F.Make("net.linkSpeed", a.Name, Module, Severity.Low, Confidence.High, "NetworkInterface.Speed",
                new($"מהירות קישור נמוכה: {a.SpeedBps / 1_000_000} Mbps", $"Low link speed: {a.SpeedBps / 1_000_000} Mbps"),
                new("חיבור כבל ב-100Mbps ומטה מגביל חבילות אינטרנט מהירות – לרוב כבל ישן/פגום או יציאה ישנה.", "A wired link at 100Mbps or less limits fast internet plans – usually an old/damaged cable or port."),
                new("החלף לכבל CAT5e/CAT6 ובדוק את יציאת הנתב.", "Replace with a CAT5e/CAT6 cable and check the router port."), F.NoChangeRisk, new("ניצול מלא של מהירות האינטרנט.", "Full use of internet speed."));
    }
}
