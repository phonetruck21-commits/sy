using SY.Optimizer.Core.Actions;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Tests;

public class ActionCatalogTests
{
    static Dictionary<string, string> P(params (string K, string V)[] p) => p.ToDictionary(x => x.K, x => x.V);

    [Fact]
    public void UnknownAction_IsRejected()
        => Assert.False(ActionCatalog.Validate("format.c", P()).Ok);

    [Fact]
    public void EveryDefinition_HasBilingualTextAndCommand()
    {
        Assert.NotEmpty(ActionCatalog.All);
        Assert.Equal(ActionCatalog.All.Count, ActionCatalog.All.Select(a => a.Id).Distinct().Count());
        foreach (var a in ActionCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Title.He), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Title.En), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Purpose.He), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Consequences.En), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.CommandDisplay), a.Id);
        }
    }

    [Fact]
    public void UnexpectedParameter_IsRejected()
        => Assert.False(ActionCatalog.Validate("net.flushDns", P(("cmd", "del /s C:\\"))).Ok);

    [Fact]
    public void MissingParameter_IsRejected()
        => Assert.False(ActionCatalog.Validate("cleanup.category", P()).Ok);

    [Fact]
    public void EnumParameter_OnlyAllowedValues()
    {
        Assert.True(ActionCatalog.Validate("cleanup.category", P(("kind", "UserTemp"))).Ok);
        Assert.False(ActionCatalog.Validate("cleanup.category", P(("kind", "System32"))).Ok);
    }

    [Theory]
    [InlineData("WinDefend")]
    [InlineData("mpssvc")]
    [InlineData("wuauserv")]
    public void ProtectedServices_CannotChangeStartType(string svc)
        => Assert.False(ActionCatalog.Validate("service.setStartType", P(("name", svc), ("startType", "Disabled"))).Ok);

    [Fact]
    public void ThirdPartyService_CanBeSetToManual()
        => Assert.True(ActionCatalog.Validate("service.setStartType", P(("name", "AdobeARMservice"), ("startType", "Manual"))).Ok);

    [Fact]
    public void NoSecurityDisablingActionExists()
    {
        foreach (var a in ActionCatalog.All)
        {
            Assert.DoesNotContain("defender.disable", a.Id);
            Assert.DoesNotContain("firewall.disable", a.Id);
            Assert.DoesNotContain("uac", a.Id, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("registry.clean", a.Id, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SecurityEnablingActions_AreNotUndoable()
    {
        // Undo of "enable firewall" would disable a security feature – must never be offered.
        Assert.Equal(Reversibility.NotApplicable, ActionCatalog.Get("firewall.enable")!.Reversibility);
        Assert.Equal(Reversibility.NotApplicable, ActionCatalog.Get("restore.enableProtection")!.Reversibility);
    }

    [Fact]
    public void ProOnlyActions_RejectedInQuickMode()
    {
        foreach (var a in ActionCatalog.All.Where(a => a.ProOnly))
        {
            var r = ActionCatalog.Validate(a.Id, P(), ScanMode.Quick);
            Assert.False(r.Ok);
            Assert.Contains("PRO", r.Error);
        }
    }

    [Fact]
    public void RecyclePaths_GoThroughPathGuard()
    {
        Assert.True(ActionCatalog.Validate("files.recycle", P(("paths", @"C:\Users\dana\Downloads\old.iso"))).Ok);
        Assert.False(ActionCatalog.Validate("files.recycle", P(("paths", @"C:\Users\dana\Downloads\a.iso" + "\n" + @"C:\Windows\System32\kernel32.dll"))).Ok);
    }
}

public class PathGuardTests
{
    [Theory]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"c:\program files\App\app.exe")]
    [InlineData(@"C:\Program Files (x86)\App")]
    [InlineData(@"C:\ProgramData\Microsoft\Windows Defender\x")]
    [InlineData(@"C:\pagefile.sys")]
    [InlineData(@"D:\$Recycle.Bin\S-1-5\x")]
    [InlineData(@"C:\Users\dana\AppData\Local\Google\Chrome\User Data\Default\Login Data")]
    [InlineData(@"C:\Users\dana\AppData\Local\Google\Chrome\User Data\Default\Network\Cookies")]
    [InlineData(@"C:\Users\dana\AppData\Roaming\Mozilla\Firefox\Profiles\x\logins.json")]
    [InlineData(@"C:\Users\dana\AppData\Roaming\Microsoft\Credentials\abc")]
    [InlineData(@"C:\Users\dana\NTUSER.DAT")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Users\dana\..\..\Windows\win.ini")]
    [InlineData(@"Users\dana\file.txt")]
    [InlineData(@"\\server\share\file.txt")]
    [InlineData(@"C:\Users\dana\*.txt")]
    public void ProtectedOrInvalidPaths_AreRejected(string path) => Assert.False(PathGuard.Check(path).Ok, path);

    [Theory]
    [InlineData(@"C:\Users\dana\Downloads\setup.exe")]
    [InlineData(@"D:\Movies\old\movie.mkv")]
    [InlineData(@"C:\Users\dana\Documents\Windows\notes.txt")] // "Windows" deeper than root is a normal user folder
    public void NormalUserPaths_AreAllowed(string path) => Assert.True(PathGuard.Check(path).Ok, path);
}
