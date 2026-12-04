using SY.Optimizer.Core.Privacy;

namespace SY.Optimizer.Tests;

public class RedactorTests
{
    [Fact]
    public void RemovesPersonalIdentifiers()
    {
        var r = new Redactor().AddKnown("DESKTOP-DANA", "[PC]").AddKnown("dana", "[USER]");
        var input = "PC DESKTOP-DANA user dana, path C:\\Users\\dana\\Documents\\salary 2024.xlsx, mail dana@example.co.il, ip 192.168.1.23, mac 00:1A:2B:3C:4D:5E, phone 052-546-6304, sid S-1-5-21-1-2-3-1001";
        var o = r.Redact(input);
        Assert.DoesNotContain("dana", o, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DESKTOP", o);
        Assert.DoesNotContain("192.168.1.23", o);
        Assert.DoesNotContain("00:1A:2B", o);
        Assert.DoesNotContain("546-6304", o);
        Assert.DoesNotContain("S-1-5-21", o);
        Assert.DoesNotContain(".xlsx", o);
        Assert.Contains("[EMAIL]", o);
    }

    [Fact]
    public void KeepsPublicDnsAndTechnicalText()
    {
        var o = new Redactor().Redact("Ping 1.1.1.1 ok; 8.8.8.8 ok; BugCheck 0x0000009F; disk wear 12%");
        Assert.Contains("1.1.1.1", o);
        Assert.Contains("8.8.8.8", o);
        Assert.Contains("0x0000009F", o);
        Assert.Contains("12%", o);
    }

    [Fact]
    public void ShortKnownValues_AreIgnored_ToAvoidOverRedaction()
        => Assert.Equal("a big disk", new Redactor().AddKnown("a", "[X]").Redact("a big disk"));
}
