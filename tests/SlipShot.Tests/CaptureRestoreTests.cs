using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using NUnit.Framework;
using SlipShot.Services;

namespace SlipShot.Tests;

// Real windows are needed to reproduce this, so a child process shows them on a private desktop the user never sees.
[TestFixture, NonParallelizable]
public sealed class CaptureRestoreTests
{
    internal const string ChildSwitch = "--capture-restore-child";

    [Test]
    public void WindowsHiddenForACaptureComeBackInTheSameState()
    {
        string name = "SlipShotTest" + Guid.NewGuid().ToString("N");
        string report = Path.Combine(AppContext.BaseDirectory, name + ".txt");
        IntPtr desktop = CreateDesktop(name, null, IntPtr.Zero, 0, 0x10000000 /* GENERIC_ALL */, IntPtr.Zero);
        if (desktop == IntPtr.Zero) Assert.Ignore("No private desktop is available in this session.");
        try
        {
            string host = Environment.ProcessPath!;
            // Under "dotnet SlipShot.Tests.dll" the host is dotnet itself and needs the assembly path.
            string assembly = Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                ? $" \"{typeof(CaptureRestoreTests).Assembly.Location}\"" : "";
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = name };
            if (!CreateProcess(null, new StringBuilder($"\"{host}\"{assembly} {ChildSwitch} \"{report}\""), IntPtr.Zero, IntPtr.Zero,
                false, 0x08000000 /* CREATE_NO_WINDOW */, IntPtr.Zero, null, ref startup, out ProcessInfo child)) throw new Win32Exception();
            try
            {
                if (WaitForSingleObject(child.Process, 30000) != 0) { TerminateProcess(child.Process, 1); Assert.Fail("The window check did not finish."); }
            }
            finally { CloseHandle(child.Thread); CloseHandle(child.Process); }
            Assert.That(File.ReadAllText(report), Is.EqualTo("Normal ok; Maximized ok; Minimized ok; "));
        }
        finally { CloseDesktop(desktop); File.Delete(report); }
    }

    internal static int RunOnThisDesktop(string report)
    {
        foreach (WindowState state in new[] { WindowState.Normal, WindowState.Maximized, WindowState.Minimized })
        {
            string result;
            try
            {
                var window = new Window { Width = 200, Height = 120, WindowState = state };
                window.Show();
                Pump();
                IntPtr handle = new WindowInteropHelper(window).Handle;
                Native.HideForCapture(window);
                Pump();
                bool hidden = !Native.IsWindowVisible(handle);
                Native.ShowAfterCapture(window);
                Pump();
                result = !hidden ? "stayed visible" : !Native.IsWindowVisible(handle) ? "never came back"
                    : window.WindowState != state ? "became " + window.WindowState : "ok";
                window.Close();
            }
            catch (Exception error) { result = error.GetType().Name; }
            File.AppendAllText(report, $"{state} {result}; ");
        }
        return 0;
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size; public string? Reserved, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, ReservedSize; public IntPtr ReservedData, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
    [DllImport("user32.dll", EntryPoint = "CreateDesktopW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, string? device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string? application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
        bool inherit, uint flags, IntPtr environment, string? folder, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
