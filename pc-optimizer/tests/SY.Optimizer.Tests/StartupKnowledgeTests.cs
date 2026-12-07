using SY.Optimizer.Core.Knowledge;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Tests;

public class StartupKnowledgeTests
{
    static StartupCategory Classify(string name, string cmd, SignatureState sig = SignatureState.Signed, bool exists = true, string? exe = null)
        => StartupKnowledge.Classify(new StartupItem { Name = name, Command = cmd, ExecutablePath = exe ?? cmd.Trim('"').Split('"')[0], Signature = sig, FileExists = exists }).Category;

    [Fact] public void SecurityHealth_IsEssential() => Assert.Equal(StartupCategory.Essential, Classify("SecurityHealth", @"C:\Windows\System32\SecurityHealthSystray.exe"));
    [Fact] public void Spotify_IsOptional() => Assert.Equal(StartupCategory.Optional, Classify("Spotify", @"C:\Users\u\AppData\Roaming\Spotify\Spotify.exe"));
    [Fact] public void EncodedPowerShell_IsSuspicious() => Assert.Equal(StartupCategory.Suspicious, Classify("Updater", "powershell.exe -w hidden -enc SQBFAFgA", SignatureState.Unknown, exe: @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"));
    [Fact] public void UnsignedFromTemp_IsSuspicious() => Assert.Equal(StartupCategory.Suspicious, Classify("abc", @"C:\Users\u\AppData\Local\Temp\abc.exe", SignatureState.Unsigned));
    [Fact] public void MissingTarget_NeedsReview() => Assert.Equal(StartupCategory.NeedsReview, Classify("OldTool", @"C:\Program Files\Old\old.exe", SignatureState.Unknown, exists: false));
    [Fact] public void UnknownUnsigned_NeedsReview() => Assert.Equal(StartupCategory.NeedsReview, Classify("xyz", @"C:\Tools\xyz.exe", SignatureState.Unsigned));
}
