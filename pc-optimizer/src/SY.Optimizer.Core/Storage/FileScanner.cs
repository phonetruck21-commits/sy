using System.Security.Cryptography;
using SY.Optimizer.Core.Snapshot;

namespace SY.Optimizer.Core.Storage;

/// <summary>Read-only file system analysis: largest files/folders and content duplicates. Never deletes anything.</summary>
public static class FileScanner
{
    public sealed record LargeScanResult(List<FileEntry> Files, List<FolderEntry> Folders, long FilesScanned, int AccessDenied);

    static EnumerationOptions Options(bool recurse) => new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = recurse,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Offline,
        ReturnSpecialDirectories = false,
    };

    /// <summary>Finds the largest files and folders under <paramref name="root"/>.</summary>
    public static LargeScanResult ScanLargest(string root, int top = 20, IEnumerable<string>? excludePrefixes = null, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        var excludes = (excludePrefixes ?? Array.Empty<string>()).Select(Normalize).ToArray();
        var fileHeap = new PriorityQueue<FileEntry, ulong>();
        var dirSizes = new Dictionary<string, (ulong Size, int Count)>(StringComparer.OrdinalIgnoreCase);
        long scanned = 0; int denied = 0;
        var rootNorm = Normalize(root);
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            if (excludes.Any(e => Normalize(dir).StartsWith(e, StringComparison.OrdinalIgnoreCase))) continue;
            ulong localSize = 0; int localCount = 0;
            try
            {
                var di = new DirectoryInfo(dir);
                foreach (var f in di.EnumerateFiles("*", Options(false)))
                {
                    var len = (ulong)f.Length;
                    localSize += len; localCount++; scanned++;
                    var entry = new FileEntry(f.FullName, len, f.LastWriteTimeUtc);
                    if (fileHeap.Count < top) fileHeap.Enqueue(entry, len);
                    else if (fileHeap.TryPeek(out _, out var min) && len > min) { fileHeap.Dequeue(); fileHeap.Enqueue(entry, len); }
                    if (scanned % 5000 == 0) progress?.Report(scanned);
                }
                foreach (var sub in di.EnumerateDirectories("*", Options(false))) stack.Push(sub.FullName);
            }
            catch (UnauthorizedAccessException) { denied++; continue; }
            catch (IOException) { denied++; continue; }
            if (localSize == 0) continue;
            // add to this dir and every ancestor up to the root
            var cur = dir;
            while (cur is not null)
            {
                var prev = dirSizes.GetValueOrDefault(cur);
                dirSizes[cur] = (prev.Size + localSize, prev.Count + localCount);
                if (Normalize(cur).Equals(rootNorm, StringComparison.OrdinalIgnoreCase)) break;
                cur = Path.GetDirectoryName(cur);
            }
        }
        var files = new List<FileEntry>();
        while (fileHeap.Count > 0) files.Add(fileHeap.Dequeue());
        files.Reverse();

        var candidates = dirSizes.Where(kv => !Normalize(kv.Key).Equals(rootNorm, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(kv => kv.Value.Size).ToList();
        var folders = new List<FolderEntry>();
        foreach (var kv in candidates)
        {
            if (folders.Count >= top) break;
            // skip a folder if an already-selected child holds >= 80% of it (avoid redundant parent chains)
            var dominated = folders.Any(f => IsAncestor(kv.Key, f.Path) && f.SizeBytes >= kv.Value.Size * 0.8);
            if (dominated) continue;
            // replace a selected ancestor that this folder dominates
            folders.RemoveAll(f => IsAncestor(f.Path, kv.Key) && kv.Value.Size >= f.SizeBytes * 0.8);
            folders.Add(new FolderEntry(kv.Key, kv.Value.Size, kv.Value.Count));
        }
        return new LargeScanResult(files, folders.OrderByDescending(f => f.SizeBytes).ToList(), scanned, denied);
    }

    /// <summary>Finds files with identical content (size → partial hash → full SHA-256).</summary>
    public static List<DuplicateGroup> FindDuplicates(IEnumerable<string> roots, long minSize = 1024 * 1024, int maxGroups = 500, IProgress<long>? progress = null, CancellationToken ct = default)
    {
        var bySize = new Dictionary<long, List<string>>();
        long seen = 0;
        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", Options(true)))
            {
                ct.ThrowIfCancellationRequested();
                long len;
                try { len = f.Length; } catch { continue; }
                if (len < minSize) continue;
                if (!bySize.TryGetValue(len, out var l)) bySize[len] = l = new List<string>();
                l.Add(f.FullName);
                if (++seen % 2000 == 0) progress?.Report(seen);
            }
        }
        var groups = new List<DuplicateGroup>();
        foreach (var (size, paths) in bySize.Where(kv => kv.Value.Count > 1).OrderByDescending(kv => kv.Key))
        {
            ct.ThrowIfCancellationRequested();
            var partial = paths.GroupBy(p => SafeHash(p, 64 * 1024)).Where(g => g.Key is not null && g.Count() > 1);
            foreach (var pg in partial)
            {
                var full = pg.GroupBy(p => size <= 64 * 1024 ? pg.Key : SafeHash(p, null)).Where(g => g.Key is not null && g.Count() > 1);
                foreach (var fg in full)
                {
                    groups.Add(new DuplicateGroup(fg.Key!, (ulong)size, fg.ToList()));
                    if (groups.Count >= maxGroups) return groups;
                }
            }
        }
        return groups.OrderByDescending(g => g.WastedBytes).ToList();
    }

    /// <summary>Lists files under roots matching a filter, for cleanup previews.</summary>
    public static (ulong Size, int Count, List<FileEntry> Sample) Measure(IEnumerable<string> roots, Func<FileInfo, bool>? filter = null, int sample = 200, bool recurse = true, CancellationToken ct = default)
    {
        ulong size = 0; int count = 0;
        var heap = new PriorityQueue<FileEntry, ulong>();
        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", Options(recurse)))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (filter is not null && !filter(f)) continue;
                    var len = (ulong)f.Length;
                    size += len; count++;
                    var e = new FileEntry(f.FullName, len, f.LastWriteTimeUtc);
                    if (heap.Count < sample) heap.Enqueue(e, len);
                    else if (heap.TryPeek(out _, out var min) && len > min) { heap.Dequeue(); heap.Enqueue(e, len); }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        var list = new List<FileEntry>();
        while (heap.Count > 0) list.Add(heap.Dequeue());
        list.Reverse();
        return (size, count, list);
    }

    static string? SafeHash(string path, int? limit)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            using var sha = SHA256.Create();
            if (limit is null) return Convert.ToHexString(sha.ComputeHash(fs));
            var buf = new byte[limit.Value];
            var read = fs.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
            return Convert.ToHexString(sha.ComputeHash(buf, 0, read));
        }
        catch { return null; }
    }

    static bool IsAncestor(string ancestor, string path)
    {
        var a = Normalize(ancestor);
        return Normalize(path).StartsWith(a, StringComparison.OrdinalIgnoreCase) && Normalize(path).Length > a.Length;
    }

    static string Normalize(string p) => p.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
}
