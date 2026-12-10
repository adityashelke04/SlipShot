using System;
using System.Diagnostics;
using System.IO;

namespace SlipShot.Services;
internal static class CaptureFolder
{
    // A saved file that still exists is selected in Explorer; otherwise the configured folder opens.
    internal static ProcessStartInfo CreateOpenRequest(string? configuredFolder,string? savedFile=null)
    {
        var request=new ProcessStartInfo
        {
            FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
            UseShellExecute=false
        };
        if(savedFile is not null&&Path.IsPathFullyQualified(savedFile)&&File.Exists(savedFile))
        {
            // Separate arguments: ArgumentList quotes the path; Windows paths cannot contain quotes.
            request.ArgumentList.Add("/select,");request.ArgumentList.Add(Path.GetFullPath(savedFile));
            return request;
        }
        string folder=string.IsNullOrWhiteSpace(configuredFolder)?ImageFiles.DefaultSaveDirectory:configuredFolder;
        if(!Path.IsPathFullyQualified(folder))throw new ArgumentException("Choose a full capture-folder path in Settings.");
        folder=Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        request.ArgumentList.Add(folder);
        return request;
    }

    internal static void Open(string? configuredFolder,string? savedFile=null)
    {
        using var process=Process.Start(CreateOpenRequest(configuredFolder,savedFile));
        if(process is null)throw new InvalidOperationException("File Explorer could not be opened.");
    }
}
