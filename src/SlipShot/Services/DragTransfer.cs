using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;

namespace SlipShot.Services;

public sealed class DragTransferStore
{
    // Files this store may delete. Quick-save names end in "_001", so a saved capture never matches.
    // The .leftshot form is what versions up to 0.3.0-preview.1 wrote.
    private static readonly Regex OwnedName = new(
        @"^(SlipShot_[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{2}-[0-9]{2}-[0-9]{2}(-[0-9]+)?|\.leftshot-drag-[0-9a-f]{32})\.png$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const int MaximumFiles = 1024;
    private const long MaximumBytes = 1024L * 1024 * 1024;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);
    private readonly string directory;
    private readonly DragDiagnostics diagnostics;
    private readonly HashSet<string> active = new(StringComparer.OrdinalIgnoreCase);

    public DragTransferStore(string directory) : this(directory, DragDiagnostics.FromEnvironment()) { }

    internal DragTransferStore(string directory, DragDiagnostics diagnostics)
    {
        this.directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        this.diagnostics = diagnostics;
    }

    // Call only for an explicit drag, with frozen flattened pixels and, if already encoded, their PNG.
    public DragTransferLease Prepare(BitmapSource flattened, byte[]? encoded = null)
    {
        ArgumentNullException.ThrowIfNull(flattened);
        DragTrace trace = diagnostics.Begin();
        string path = "";
        bool created = false;
        MemoryStream? png = null;
        try
        {
            EnsurePlainDirectory();
            Directory.CreateDirectory(directory);
            EnsurePlainDirectory();
            encoded ??= ImageFiles.EncodePng(flattened);
            MakeRoom(encoded.Length);
            path = UnusedPath();
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.Write(encoded);
            }
            png = new MemoryStream(encoded, writable: false);
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, new[] { path }, autoConvert: false);
            data.SetData(DataFormats.Bitmap, flattened, autoConvert: false);
            data.SetData("PNG", png, autoConvert: false);
            active.Add(path);
            trace.Record("prepared", bytes: png.Length, width: flattened.PixelWidth, height: flattened.PixelHeight);
            return new DragTransferLease(data, path, png, Complete, trace);
        }
        catch (Exception error)
        {
            trace.Record("prepare_failed", error: error);
            png?.Dispose();
            if (created) TryDeleteOwned(path);
            throw;
        }
    }

    // The name is what the receiving app shows, so it reads like a saved screenshot.
    private string UnusedPath()
    {
        string stem = Path.Combine(directory, "SlipShot_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture));
        string path = stem + ".png";
        for (int index = 2; File.Exists(path) || Directory.Exists(path); index++) path = $"{stem}-{index}.png";
        return path;
    }

    // Removes expired files, then the oldest ones, until the new file fits. Refuses only when files in use block it.
    private void MakeRoom(long incoming)
    {
        DateTime cutoff = DateTime.UtcNow - Retention;
        List<FileInfo> files = new DirectoryInfo(directory).EnumerateFiles("*.png")
            .Where(file => OwnedName.IsMatch(file.Name) && (file.Attributes & FileAttributes.ReparsePoint) == 0)
            .OrderBy(file => file.LastWriteTimeUtc).ToList();
        int count = files.Count;
        long bytes = files.Sum(file => file.Length);
        foreach (FileInfo file in files)
        {
            bool full = count >= MaximumFiles || bytes > MaximumBytes - incoming;
            if (!full && file.LastWriteTimeUtc >= cutoff) return;
            if (active.Contains(file.FullName)) continue;
            long length = file.Length;
            TryDeleteOwned(file.FullName);
            // A file another app still holds open survives and keeps counting against the limits.
            if (File.Exists(file.FullName)) continue;
            count--;
            bytes -= length;
        }
        if (count >= MaximumFiles || bytes > MaximumBytes - incoming)
            throw new IOException("Temporary drag files are full and still in use by other apps. Close those apps, or use Copy or Save.");
    }

    private void Complete(string path, bool retain)
    {
        active.Remove(path);
        if (!retain)
        {
            TryDeleteOwned(path);
            return;
        }
        // A target may queue a read and return None, or open the file after this app exits.
        try
        {
            EnsurePlainDirectory();
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void TryDeleteOwned(string path)
    {
        if (!string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase) || !OwnedName.IsMatch(Path.GetFileName(path))) return;
        try
        {
            EnsurePlainDirectory();
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void EnsurePlainDirectory()
    {
        for (DirectoryInfo? folder = new(directory); folder is not null; folder = folder.Parent)
            if (folder.Exists && (folder.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Drag files cannot use a redirected folder. Move the portable app to a regular writable folder.");
    }
}

public sealed class DragTransferLease : IDisposable
{
    private readonly MemoryStream png;
    private readonly Action<string, bool> complete;
    private readonly DragPayload payload;
    private bool completed;

    public DataObject Data { get; }
    public string FilePath { get; }
    internal DragTrace Trace { get; }

    internal DragTransferLease(DataObject data, string filePath, MemoryStream png, Action<string, bool> complete, DragTrace trace)
    {
        Trace = trace;
        payload = new DragPayload(data, trace);
        Data = new DataObject(payload);
        FilePath = filePath;
        this.png = png;
        this.complete = complete;
    }

    public void Complete(bool accepted)
    {
        if (completed) return;
        completed = true;
        bool retain = accepted || payload.WasRead;
        complete(FilePath, retain);
        Trace.Record("completed", accepted: accepted, retained: retain);
        // Consumption and the final effect are independent; preserve data already handed to a target.
        if (!retain) png.Dispose();
    }

    public void Dispose() => Complete(false);
}
