using SY.Optimizer.Core.Models;

namespace SY.Optimizer.Core.Snapshot;

/// <summary>
/// Everything a scan collected. Collectors fill it; the diagnostic engine only reads it.
/// Nullable members mean "not collected / not available" and are never replaced with invented values.
/// </summary>
public sealed class SystemSnapshot
{
    public DateTimeOffset CollectedAt { get; set; } = DateTimeOffset.Now;
    public ScanMode Mode { get; set; }
    public bool IsElevated { get; set; }
    public TimeSpan Duration { get; set; }

    public MachineInfo Machine { get; set; } = new();
    public PerformanceData? Performance { get; set; }
    public List<StartupItem>? StartupItems { get; set; }
    public List<ServiceInfo>? Services { get; set; }
    public BootInfo? Boot { get; set; }
    public StorageData? Storage { get; set; }
    public List<InstalledProgram>? Programs { get; set; }
    public SecurityData? Security { get; set; }
    public BackupData? Backup { get; set; }
    public HardwareData? Hardware { get; set; }
    public NetworkData? Network { get; set; }
    public EventData? Events { get; set; }

    public List<DataGap> Gaps { get; set; } = new();

    public void Gap(ModuleKind module, string item, string he, string en)
    {
        lock (Gaps) { if (!Gaps.Any(g => g.Module == module && g.Item == item)) Gaps.Add(new DataGap(module, item, new Bi(he, en))); }
    }
}

public sealed class MachineInfo
{
    public string? ComputerName { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SystemSku { get; set; }
    public string? OsCaption { get; set; }
    public string? OsVersion { get; set; }
    public string? OsBuild { get; set; }
    public string? OsDisplayVersion { get; set; }
    public string? Architecture { get; set; }
    public string? UiLanguage { get; set; }
    public DateTimeOffset? InstallDate { get; set; }
    public DateTimeOffset? LastBoot { get; set; }
    public TimeSpan? Uptime { get; set; }
    public bool? IsLaptop { get; set; }
    public bool? IsSurface { get; set; }
    public string? ChassisType { get; set; }
    public string? UserName { get; set; }
    public bool? PendingReboot { get; set; }
    public List<string> PendingRebootReasons { get; set; } = new();
}

public sealed class PerformanceData
{
    public int SampleSeconds { get; set; }
    public List<double> CpuSeries { get; set; } = new();
    public double CpuAverage { get; set; }
    public double CpuPeak { get; set; }
    public int LogicalProcessors { get; set; }
    public ulong TotalMemoryBytes { get; set; }
    public ulong AvailableMemoryBytes { get; set; }
    public double MemoryUsedPercent { get; set; }
    public ulong? CommitLimitBytes { get; set; }
    public ulong? CommittedBytes { get; set; }
    public double? GpuPercent { get; set; }
    public List<DiskPerf> Disks { get; set; } = new();
    public List<ProcessInfo> TopProcesses { get; set; } = new();
    public int ProcessCount { get; set; }
    public int? HandleCount { get; set; }
}

public sealed class DiskPerf
{
    public string Name { get; set; } = "";
    public double ActiveTimePercent { get; set; }
    public double AvgResponseMs { get; set; }
    public double QueueLength { get; set; }
}

public sealed class ProcessInfo
{
    public int Pid { get; set; }
    public string Name { get; set; } = "";
    public string? Path { get; set; }
    public string? Company { get; set; }
    public string? Description { get; set; }
    public double CpuPercent { get; set; }
    public ulong WorkingSetBytes { get; set; }
    public ulong PrivateBytes { get; set; }
    /// <summary>Private bytes growth over the sample window (positive = growing).</summary>
    public long PrivateBytesGrowth { get; set; }
    public int HandleCount { get; set; }
    public SignatureState Signature { get; set; } = SignatureState.Unknown;
    public string? Signer { get; set; }
}

public enum SignatureState { Unknown, Signed, Unsigned, Invalid, NotChecked }

public enum StartupSource { RegistryRunUser, RegistryRunMachine, RegistryRunMachine32, StartupFolderUser, StartupFolderCommon, ScheduledTask, Service }

public enum StartupCategory { Essential, Optional, Suspicious, NeedsReview }

public sealed class StartupItem
{
    /// <summary>Stable key: source + location + name.</summary>
    public string Key => $"{Source}|{Location}|{Name}";
    public StartupSource Source { get; set; }
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string Command { get; set; } = "";
    public string? ExecutablePath { get; set; }
    public string? Publisher { get; set; }
    public SignatureState Signature { get; set; } = SignatureState.Unknown;
    public string? Signer { get; set; }
    public bool Enabled { get; set; } = true;
    public bool FileExists { get; set; } = true;
    public StartupCategory Category { get; set; } = StartupCategory.NeedsReview;
    public Bi? CategoryReason { get; set; }
}

public sealed class ServiceInfo
{
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string State { get; set; } = "";
    public string StartMode { get; set; } = "";
    public bool DelayedAutoStart { get; set; }
    public string? PathName { get; set; }
    public string? ExecutablePath { get; set; }
    public string? Company { get; set; }
    public bool IsMicrosoft { get; set; }
    public SignatureState Signature { get; set; } = SignatureState.Unknown;
}

public sealed class BootInfo
{
    /// <summary>Boot durations from Diagnostics-Performance event 100 (newest first).</summary>
    public List<BootRecord> Records { get; set; } = new();
    public string Source { get; set; } = "";
}

public sealed record BootRecord(DateTimeOffset Time, TimeSpan BootDuration, TimeSpan? MainPathDuration, TimeSpan? PostBootDuration);

public sealed class StorageData
{
    public List<VolumeInfo> Volumes { get; set; } = new();
    public List<PhysicalDiskInfo> PhysicalDisks { get; set; } = new();
    public List<CleanupCategory> Cleanup { get; set; } = new();
    public List<FileEntry>? LargestFiles { get; set; }
    public List<FolderEntry>? LargestFolders { get; set; }
    public List<DuplicateGroup>? Duplicates { get; set; }
    public string? LargeScanRoot { get; set; }
    public RecycleBinInfo? RecycleBin { get; set; }
    public List<string> LeftoverFolders { get; set; } = new();
}

public sealed class VolumeInfo
{
    public string Name { get; set; } = "";
    public string? Label { get; set; }
    public string? FileSystem { get; set; }
    public string DriveType { get; set; } = "";
    public ulong TotalBytes { get; set; }
    public ulong FreeBytes { get; set; }
    public bool IsSystem { get; set; }
    public double FreePercent => TotalBytes == 0 ? 0 : FreeBytes * 100.0 / TotalBytes;
}

public sealed class PhysicalDiskInfo
{
    public string DeviceId { get; set; } = "";
    public string Model { get; set; } = "";
    public string? Serial { get; set; }
    public string MediaType { get; set; } = "Unknown"; // SSD, HDD, SCM, Unknown
    public string BusType { get; set; } = "Unknown";   // NVMe, SATA, USB...
    public ulong SizeBytes { get; set; }
    public string? HealthStatus { get; set; }          // Healthy, Warning, Unhealthy
    public string? OperationalStatus { get; set; }
    public bool? PredictFailure { get; set; }          // SMART predictive failure flag
    public int? TemperatureC { get; set; }
    public int? WearPercent { get; set; }              // 0 = new, 100 = worn out
    public ulong? PowerOnHours { get; set; }
    public ulong? ReadErrorsUncorrected { get; set; }
    public ulong? WriteErrorsUncorrected { get; set; }
    public string? FirmwareVersion { get; set; }
}

public enum CleanupKind { UserTemp, WindowsTemp, BrowserCache, AppCache, CrashDumps, WindowsErrorReports, DeliveryOptimization, ThumbnailCache, OldDownloads, OldInstallers, RecycleBin, WindowsUpdateCache }

public sealed class CleanupCategory
{
    public CleanupKind Kind { get; set; }
    public Bi Title { get; set; } = Bi.Same("");
    public Bi Description { get; set; } = Bi.Same("");
    public ulong SizeBytes { get; set; }
    public int FileCount { get; set; }
    public List<string> Roots { get; set; } = new();
    /// <summary>Sample of files (path, size) shown before deletion.</summary>
    public List<FileEntry> Files { get; set; } = new();
    /// <summary>Personal data categories are never pre-selected.</summary>
    public bool IsPersonal { get; set; }
    public bool RequiresAdmin { get; set; }
    public bool SafeByDefault { get; set; }
    public Reversibility Reversibility { get; set; }
}

public sealed record FileEntry(string Path, ulong SizeBytes, DateTime LastWriteUtc);
public sealed record FolderEntry(string Path, ulong SizeBytes, int FileCount);
public sealed record DuplicateGroup(string Hash, ulong FileSize, List<string> Paths)
{
    public ulong WastedBytes => FileSize * (ulong)Math.Max(0, Paths.Count - 1);
}
public sealed record RecycleBinInfo(ulong SizeBytes, long ItemCount);

public sealed class InstalledProgram
{
    public string Key { get; set; } = "";          // registry hive\path or Appx package full name
    public string Name { get; set; } = "";
    public string? Publisher { get; set; }
    public string? Version { get; set; }
    public ulong? SizeBytes { get; set; }
    public DateTime? InstallDate { get; set; }
    public string? InstallLocation { get; set; }
    public string? UninstallString { get; set; }
    public string? QuietUninstallString { get; set; }
    public string? MainExecutable { get; set; }
    public SignatureState Signature { get; set; } = SignatureState.NotChecked;
    public string? Signer { get; set; }
    /// <summary>Last use from UserAssist (GUI launches only). Null = no reliable data.</summary>
    public DateTime? LastUsed { get; set; }
    public string? LastUsedSource { get; set; }
    public bool IsStoreApp { get; set; }
    public bool Is64Bit { get; set; }
    public string Scope { get; set; } = "Machine"; // Machine / User
}

public sealed class SecurityData
{
    public DefenderStatus? Defender { get; set; }
    public List<string> ThirdPartyAntivirus { get; set; } = new();
    public List<FirewallProfile> Firewall { get; set; } = new();
    public DateTime? LastHotfixDate { get; set; }
    public string? LastHotfixId { get; set; }
    public string? WindowsUpdateServiceState { get; set; }
    public bool? UacEnabled { get; set; }
    public bool? RdpEnabled { get; set; }
    public bool? SecureBoot { get; set; }
    public TpmInfo? Tpm { get; set; }
    public List<BitLockerVolume> BitLocker { get; set; } = new();
    public List<LocalAccount> Accounts { get; set; } = new();
    public List<NetConnection> Connections { get; set; } = new();
    public List<ListeningPort> ListeningPorts { get; set; } = new();
    public List<BrowserExtension> BrowserExtensions { get; set; } = new();
    public List<RemoteAccessTool> RemoteTools { get; set; } = new();
    public List<ProcessInfo> SuspiciousProcesses { get; set; } = new();
}

public sealed class DefenderStatus
{
    public bool? ServiceEnabled { get; set; }
    public bool? AntivirusEnabled { get; set; }
    public bool? RealTimeProtection { get; set; }
    public bool? TamperProtected { get; set; }
    public int? SignatureAgeDays { get; set; }
    public int? QuickScanAgeDays { get; set; }
    public int? FullScanAgeDays { get; set; }
    public string? EngineVersion { get; set; }
    public string? SignatureVersion { get; set; }
    public bool? IsPassiveMode { get; set; }
    public int? RecentThreats { get; set; }
}

public sealed record FirewallProfile(string Name, bool Enabled);
public sealed record TpmInfo(bool Present, bool? Enabled, bool? Activated, string? SpecVersion);
public sealed record BitLockerVolume(string Drive, string ProtectionStatus, string? ConversionStatus, int? EncryptionPercent);
public sealed record LocalAccount(string Name, bool Enabled, bool IsAdmin, bool PasswordRequired, bool IsBuiltIn, DateTime? LastLogon);
public sealed record NetConnection(string Protocol, string LocalAddress, int LocalPort, string RemoteAddress, int RemotePort, string State, int Pid, string? ProcessName);
public sealed record ListeningPort(string Protocol, string Address, int Port, int Pid, string? ProcessName);
public sealed record BrowserExtension(string Browser, string Profile, string Id, string Name, string? Version, bool Enabled);
public sealed record RemoteAccessTool(string Name, bool Installed, bool Running, string Evidence);

public sealed class BackupData
{
    public bool? FileHistoryConfigured { get; set; }
    public string? FileHistoryTarget { get; set; }
    public DateTime? FileHistoryLastBackup { get; set; }
    public bool? WindowsBackupConfigured { get; set; }
    public DateTime? WindowsBackupLastRun { get; set; }
    public string? WindowsBackupTarget { get; set; }
    public bool? SystemRestoreEnabled { get; set; }
    public List<RestorePointInfo> RestorePoints { get; set; } = new();
    public List<OneDriveAccount> OneDrive { get; set; } = new();
    public bool OneDriveRunning { get; set; }
    public List<BackupDrive> BackupDrives { get; set; } = new();
}

public sealed record RestorePointInfo(int Sequence, string Description, DateTime Created, string Type);
public sealed record OneDriveAccount(string Kind, string? Folder, bool KnownFolderBackup, List<string> RedirectedFolders);
public sealed record BackupDrive(string Drive, string? Label, ulong TotalBytes, ulong FreeBytes, bool HasFileHistory, bool HasImageBackup);

public sealed class HardwareData
{
    public string? CpuName { get; set; }
    public int? CpuCores { get; set; }
    public int? CpuThreads { get; set; }
    public int? CpuMaxClockMhz { get; set; }
    public int? CpuCurrentClockMhz { get; set; }
    public string? BaseboardManufacturer { get; set; }
    public string? BaseboardProduct { get; set; }
    public string? BiosVendor { get; set; }
    public string? BiosVersion { get; set; }
    public DateTime? BiosDate { get; set; }
    public bool? IsUefi { get; set; }
    public List<MemoryModule> Memory { get; set; } = new();
    public int? MemorySlotsTotal { get; set; }
    public ulong? MemoryMaxCapacityBytes { get; set; }
    public List<GpuInfo> Gpus { get; set; } = new();
    public List<TemperatureReading> Temperatures { get; set; } = new();
    public BatteryInfo? Battery { get; set; }
    public List<DeviceInfo> UsbDevices { get; set; } = new();
    public List<DeviceInfo> ProblemDevices { get; set; } = new();
}

public sealed record MemoryModule(string? Slot, ulong CapacityBytes, int? SpeedMhz, string? Manufacturer, string? PartNumber, string? FormFactor);
public sealed record GpuInfo(string Name, string? DriverVersion, DateTime? DriverDate, ulong? MemoryBytes, string? Status);
public sealed record TemperatureReading(string Sensor, double Celsius, string Source);
public sealed record DeviceInfo(string Name, string? DeviceId, string? Class, int? ErrorCode, string? Status);

public sealed class BatteryInfo
{
    public bool Present { get; set; }
    public string? Name { get; set; }
    public string? Chemistry { get; set; }
    public int? ChargePercent { get; set; }
    public string? Status { get; set; }
    public uint? DesignCapacityMWh { get; set; }
    public uint? FullChargeCapacityMWh { get; set; }
    public uint? CycleCount { get; set; }
    public string Source { get; set; } = "";
    public double? HealthPercent => DesignCapacityMWh is > 0 && FullChargeCapacityMWh is not null
        ? Math.Round(FullChargeCapacityMWh.Value * 100.0 / DesignCapacityMWh.Value, 1) : null;
}

public sealed class NetworkData
{
    public List<NetAdapter> Adapters { get; set; } = new();
    public WifiInfo? Wifi { get; set; }
    public List<PingResult> Pings { get; set; } = new();
    public DnsTest? Dns { get; set; }
    public bool? InternetReachable { get; set; }
    public string? InternetCheckDetail { get; set; }
    public ProxyInfo? Proxy { get; set; }
    public List<ProcessNetUsage> ProcessUsage { get; set; } = new();
}

public sealed class NetAdapter
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Type { get; set; } = "";
    public string Status { get; set; } = "";
    public long SpeedBps { get; set; }
    public string? Mac { get; set; }
    public List<string> IPv4 { get; set; } = new();
    public List<string> IPv6 { get; set; } = new();
    public List<string> Gateways { get; set; } = new();
    public List<string> DnsServers { get; set; } = new();
    public bool? DhcpEnabled { get; set; }
    public bool IsVpn { get; set; }
    public bool IsVirtual { get; set; }
    public long BytesSentPerSec { get; set; }
    public long BytesReceivedPerSec { get; set; }
    public bool HasApipaAddress => IPv4.Any(ip => ip.StartsWith("169.254.", StringComparison.Ordinal));
}

public sealed record WifiInfo(string? Ssid, int SignalQualityPercent, double? RxRateMbps, double? TxRateMbps, string? PhyType, int? Channel);
public sealed record PingResult(string Target, string Label, int Sent, int Received, double? AvgMs, double? MaxMs, double? JitterMs)
{
    public double LossPercent => Sent == 0 ? 100 : Math.Round((Sent - Received) * 100.0 / Sent, 1);
}
public sealed record DnsTest(string HostName, bool Success, double? Milliseconds, string? Error);
public sealed record ProxyInfo(bool Enabled, string? Server, string? AutoConfigUrl, bool AutoDetect, string? WinHttpProxy);
public sealed record ProcessNetUsage(int Pid, string ProcessName, int ConnectionCount, int EstablishedCount);

public sealed class EventData
{
    public int DaysCovered { get; set; }
    public List<EventSummary> CriticalAndErrors { get; set; } = new();
    public List<CrashEvent> Crashes { get; set; } = new();
    public List<BugCheckEvent> BugChecks { get; set; } = new();
    public int UnexpectedShutdowns { get; set; }
    public int WheaErrors { get; set; }
    public int DiskErrors { get; set; }
    public List<string> Minidumps { get; set; } = new();
    public List<ServiceCheck> CriticalServices { get; set; } = new();
}

public sealed record EventSummary(string Log, string Source, int EventId, string Level, int Count, DateTime LastSeen, string? SampleMessage);
public sealed record CrashEvent(DateTime Time, string Application, string? Module, string? ExceptionCode);
public sealed record BugCheckEvent(DateTime Time, string Code, string? Parameters, string? DumpFile);
public sealed record ServiceCheck(string Name, string DisplayName, string ExpectedState, string ActualState, string StartMode);
