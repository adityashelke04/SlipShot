using System;
using NUnitLite;
namespace SlipShot.Tests;
internal static class TestProgram
{
    [STAThread]
    public static int Main(string[] args) =>
        args is [CaptureRestoreTests.ChildSwitch, var report] ? CaptureRestoreTests.RunOnThisDesktop(report) : new AutoRun().Execute(args);
}
