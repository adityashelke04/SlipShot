using System;
using System.Globalization;
using System.IO;

namespace SlipShot.Services;

// Local, bounded note of unexpected exceptions: type, message and stack only, never image data.
internal sealed class CrashLog
{
    private readonly string path;
    private readonly long limit;
    private readonly object gate = new();

    public CrashLog(string path, long limit = 256 * 1024) { this.path = Path.GetFullPath(path); this.limit = limit; }

    public void Write(string source, Exception? error)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // Keep one previous log so the size stays bounded at roughly twice the limit.
                if (File.Exists(path) && new FileInfo(path).Length >= limit) File.Move(path, path + ".old", true);
                string note = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + source + Environment.NewLine +
                    (error?.ToString() ?? "(no exception)") + Environment.NewLine + Environment.NewLine;
                if (note.Length > limit) note = note[..(int)limit];
                File.AppendAllText(path, note);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { }
    }
}
