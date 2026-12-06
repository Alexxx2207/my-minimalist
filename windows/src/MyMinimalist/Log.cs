using System;
using System.Globalization;
using System.IO;

namespace MyMinimalist;

/// <summary>A small text log that never throws. Rolls over at 1 MB.</summary>
internal static class Log
{
    private const long MaxBytes = 1_000_000;
    private static readonly object Gate = new();
    private static string? path;

    /// <summary>Null switches logging off.</summary>
    public static void Init(string? file)
    {
        lock (Gate) path = file;
    }

    public static void Info(string message) => Write("INFO ", message);

    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string message, Exception? e = null) =>
        Write("ERROR", e is null ? message : $"{message}: {e}");

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            if (path is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes) File.Move(path, path + ".1", overwrite: true);
                var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                File.AppendAllText(path, $"{stamp} {level} {message}{Environment.NewLine}");
            }
            catch (Exception)
            {
                // Logging must never take anything down.
            }
        }
    }
}
