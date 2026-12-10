using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using SlipShot.Services;

namespace SlipShot;
internal static class Program
{
    [STAThread]
    public static int Main()
    {
        // Share the legacy mutex so an older build cannot capture concurrently.
        using var instance=new Mutex(true,@"Local\LeftShot.Portable.0.1",out bool created);
        if(!created)
        {
            MessageBox.Show("SlipShot is already running. Find it in the notification area (tray) near the clock.","SlipShot",MessageBoxButton.OK,MessageBoxImage.Information);
            return 0;
        }
        // Also needed for the SDK-less DLL entry point, whose host manifest belongs to dotnet.
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        var crashes=new CrashLog(Path.Combine(AppContext.BaseDirectory,"data","crash.log"));
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>crashes.Write("Unhandled",e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException+=(_,e)=>{crashes.Write("Unobserved task",e.Exception);e.SetObserved();};
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        long lastNotice=-60_000;bool showing=false;
        app.DispatcherUnhandledException+=(_,e)=>
        {
            crashes.Write("UI",e.Exception);
            if(e.Exception is OutOfMemoryException)return;
            // Keep running so open editors with unsaved edits survive; notify at most once a minute.
            e.Handled=true;
            if(showing||Environment.TickCount64-lastNotice<60_000)return;
            showing=true;lastNotice=Environment.TickCount64;
            try {MessageBox.Show("Something went wrong in SlipShot. Save any open edits now, then restart SlipShot if it misbehaves.","SlipShot",MessageBoxButton.OK,MessageBoxImage.Warning);}
            finally {showing=false;}
        };
        using var controller=new AppController(app);
        app.Startup+=(_,_)=>controller.Start();
        return app.Run();
    }
}
