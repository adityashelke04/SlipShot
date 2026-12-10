using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SlipShot.Services;
using SlipShot.UI;

namespace SlipShot.Tests;
[TestFixture,NonParallelizable]
public class ReliabilityTests
{
    private string root="";
    [SetUp] public void Setup(){root=Path.Combine(AppContext.BaseDirectory,"test-temp",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);}
    [TearDown] public void Cleanup(){Directory.Delete(root,true);}

    [Test] public void CrashLogStaysBoundedAndKeepsOnePreviousFile()
    {
        string path=Path.Combine(root,"data","crash.log");var log=new CrashLog(path,2048);
        for(int i=0;i<50;i++)log.Write("UI",new InvalidOperationException("failure "+i));
        Assert.That(File.ReadAllText(path),Does.Contain("InvalidOperationException").And.Contain("failure 49"));
        Assert.That(new FileInfo(path).Length,Is.LessThan(2048*2));
        Assert.That(new FileInfo(path+".old").Length,Is.LessThan(2048*2));
        Assert.That(Directory.GetFiles(Path.GetDirectoryName(path)!),Has.Length.EqualTo(2));
    }

    [Test] public void CorruptSettingsAreKeptAsBackupBeforeDefaultsApply()
    {
        string path=Path.Combine(root,"settings.json");var store=new SettingsStore(path);
        File.WriteAllText(path+".corrupt","older backup");File.WriteAllText(path,"{broken");
        Assert.That(store.Load(),Is.EqualTo(new AppSettings()));
        Assert.That(store.LoadWarning,Does.Contain(".corrupt"));
        // The earlier recovery copy survives; the new one gets a timestamped name.
        Assert.That(File.Exists(path),Is.False);Assert.That(File.ReadAllText(path+".corrupt"),Is.EqualTo("older backup"));
        string[] backups=Directory.GetFiles(root,"settings.json.*.corrupt");
        Assert.That(backups,Has.Length.EqualTo(1));Assert.That(File.ReadAllText(backups[0]),Is.EqualTo("{broken"));
        store.Save(new AppSettings());
        Assert.That(File.ReadAllText(backups[0]),Is.EqualTo("{broken"));
    }

    [Test] public void DefaultSaveFolderIsStoredAsNullSoItFollowsThePortableDrive()
    {
        string fallback=ImageFiles.DefaultSaveDirectory;
        Assert.That(SettingsWindow.FolderSetting(fallback),Is.Null);
        Assert.That(SettingsWindow.FolderSetting(fallback.ToUpperInvariant()+"\\"),Is.Null);
        Assert.That(SettingsWindow.FolderSetting("  "),Is.Null);
        Assert.That(SettingsWindow.FolderSetting(root),Is.EqualTo(root));
    }

    [TestCase("GetDC")][TestCase("CreateCompatibleDC")][TestCase("CreateDIBSection")][TestCase("SelectObject")][TestCase("BitBlt")]
    public void CaptureInteropReportsCurrentWin32Errors(string name)
    {
        var method=typeof(DesktopCapture).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static)!;
        Assert.That(method.GetCustomAttribute<DllImportAttribute>()!.SetLastError,Is.True);
    }

    [Test] public void CrashLogSwallowsUnwritableLocation()
    {
        string blocked=Path.Combine(root,"blocked");File.WriteAllText(blocked,"file, not folder");
        Assert.DoesNotThrow(()=>new CrashLog(Path.Combine(blocked,"crash.log")).Write("UI",new Exception("x")));
    }
}
