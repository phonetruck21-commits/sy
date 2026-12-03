using SY.Optimizer.Core.Storage;

namespace SY.Optimizer.Tests;

public sealed class FileScannerTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("syopt-").FullName;
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    string Write(string rel, byte[] data) { var p = Path.Combine(_root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, data); return p; }

    [Fact]
    public void Duplicates_AreConfirmedByHash_NotJustSize()
    {
        var a = new byte[2 * 1024 * 1024]; new Random(1).NextBytes(a);
        var b = (byte[])a.Clone(); b[^1] ^= 0xFF; // same size, different content
        Write("x/one.bin", a); Write("y/two.bin", a); Write("z/three.bin", b);
        var groups = FileScanner.FindDuplicates(new[] { _root }, minSize: 1024);
        var g = Assert.Single(groups);
        Assert.Equal(2, g.Paths.Count);
        Assert.DoesNotContain(g.Paths, p => p.EndsWith("three.bin"));
        Assert.Equal((ulong)a.Length, g.WastedBytes);
    }

    [Fact]
    public void Largest_ReturnsBiggestFirst_AndIsReadOnly()
    {
        Write("small.bin", new byte[10]); Write("big/big.bin", new byte[50_000]); Write("mid.bin", new byte[5_000]);
        var before = Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Length;
        var r = FileScanner.ScanLargest(_root, top: 2);
        Assert.Equal(2, r.Files.Count);
        Assert.EndsWith("big.bin", r.Files[0].Path);
        Assert.Equal(before, Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void Cancellation_IsHonoured()
    {
        Write("a.bin", new byte[10]);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => FileScanner.ScanLargest(_root, ct: cts.Token));
    }
}
