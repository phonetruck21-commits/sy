using System.Text;

namespace SY.Optimizer.Windows.Infrastructure;

/// <summary>Minimal rolling file log in the app's Logs folder. Never logs secrets; messages are diagnostic only.</summary>
public static class Log
{
    static readonly object Gate = new();
    public static string? Directory { get; set; }

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message) => Write("WARN", message, null);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    static void Write(string level, string message, Exception? ex)
    {
        if (Directory is null) return;
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"sy-{DateTime.Now:yyyyMMdd}.log");
                var sb = new StringBuilder().Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ').Append(level).Append(' ').Append(message);
                if (ex is not null) sb.Append(" | ").Append(ex.GetType().Name).Append(": ").Append(ex.Message).AppendLine().Append(ex.StackTrace);
                File.AppendAllText(file, sb.AppendLine().ToString(), Encoding.UTF8);
                foreach (var old in new DirectoryInfo(Directory).GetFiles("sy-*.log").OrderByDescending(f => f.Name).Skip(14)) old.Delete();
            }
        }
        catch { }
    }
}
