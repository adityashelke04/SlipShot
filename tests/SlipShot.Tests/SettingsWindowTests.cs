using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NUnit.Framework;
using SlipShot.Services;
using SlipShot.UI;

namespace SlipShot.Tests;

[TestFixture, Apartment(ApartmentState.STA), NonParallelizable]
public class SettingsWindowTests
{
    [TestCase(ModifierKeys.Control|ModifierKeys.Alt, Key.S, "Ctrl+Alt+S")]
    [TestCase(ModifierKeys.Shift|ModifierKeys.Control, Key.F5, "Ctrl+Shift+F5")]
    [TestCase(ModifierKeys.Alt|ModifierKeys.Shift|ModifierKeys.Control, Key.F24, "Ctrl+Alt+Shift+F24")]
    public void RecordedShortcutsRoundTripThroughTryParse(ModifierKeys modifiers, Key key, string expected)
    {
        string? text = Hotkeys.Format(modifiers, key);
        Assert.That(text, Is.EqualTo(expected));
        Assert.That(Hotkeys.TryParse(text!, out _, out _), Is.True);
    }

    [TestCase(ModifierKeys.None, Key.S)]
    [TestCase(ModifierKeys.None, Key.F5)]
    [TestCase(ModifierKeys.Control|ModifierKeys.Windows, Key.S)]
    [TestCase(ModifierKeys.Control, Key.D1)]
    [TestCase(ModifierKeys.Control, Key.LeftCtrl)]
    [TestCase(ModifierKeys.Alt, Key.Space)]
    public void UnregistrableChordsAreNotRecorded(ModifierKeys modifiers, Key key) =>
        Assert.That(Hotkeys.Format(modifiers, key), Is.Null);

    [Test]
    public void EnterSavesAndFolderCanBeBrowsed()
    {
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Configure("Light", true);
        var window = new SettingsWindow(new AppSettings(), _ => null);
        try
        {
            var buttons = Descendants(window).OfType<Button>().ToList();
            Assert.That(buttons.Single(b => AutomationProperties.GetName(b) == "Save settings").IsDefault, Is.True);
            var browse = buttons.Single(b => AutomationProperties.GetName(b) == "Browse for quick-save folder");
            var folder = Descendants(window).OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == "Quick-save folder");
            Assert.That(LogicalTreeHelper.GetParent(browse), Is.SameAs(LogicalTreeHelper.GetParent(folder)));
        }
        finally { window.Close(); }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(node))
            if (child is DependencyObject item)
            {
                yield return item;
                foreach (DependencyObject descendant in Descendants(item)) yield return descendant;
            }
    }
}
