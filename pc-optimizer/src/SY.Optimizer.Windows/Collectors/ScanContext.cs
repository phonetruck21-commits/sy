using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Windows.Collectors;

public sealed record ScanProgress(int Percent, Bi Step);

public sealed class ScanContext
{
    public ScanMode Mode { get; init; }
    public CancellationToken Token { get; init; }
    public IProgress<ScanProgress>? Progress { get; init; }
    public int SampleSeconds { get; init; } = 8;
    public string? LargeScanRoot { get; init; }
    public bool IncludeDuplicates { get; init; } = true;
    public bool IsElevated { get; init; }
    public bool Deep => Mode != ScanMode.Quick;
}
