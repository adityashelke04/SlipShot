using System.Windows.Input;
using NUnit.Framework;
using SlipShot.Core;

namespace SlipShot.Tests;
public class CaptureIntentTests
{
    [TestCase(Key.Enter,ModifierKeys.None,CaptureIntent.Preview)]
    [TestCase(Key.Enter,ModifierKeys.Shift,CaptureIntent.Preview)]
    [TestCase(Key.Enter,ModifierKeys.Control,CaptureIntent.Copy)]
    [TestCase(Key.C,ModifierKeys.Control,CaptureIntent.Copy)]
    [TestCase(Key.S,ModifierKeys.Control,CaptureIntent.Save)]
    [TestCase(Key.E,ModifierKeys.Control,CaptureIntent.Edit)]
    [TestCase(Key.P,ModifierKeys.Control,CaptureIntent.Pin)]
    [TestCase(Key.S,ModifierKeys.Control|ModifierKeys.Shift,CaptureIntent.Save)]
    public void FinishingKeysMapToIntents(Key key,ModifierKeys modifiers,CaptureIntent expected) => Assert.That(CaptureIntents.FromKey(key,modifiers),Is.EqualTo(expected));

    [TestCase(Key.C,ModifierKeys.None)] [TestCase(Key.S,ModifierKeys.None)] [TestCase(Key.F,ModifierKeys.None)]
    [TestCase(Key.Space,ModifierKeys.None)] [TestCase(Key.Left,ModifierKeys.Control)] [TestCase(Key.Escape,ModifierKeys.None)]
    [TestCase(Key.C,ModifierKeys.Control|ModifierKeys.Alt)] [TestCase(Key.Enter,ModifierKeys.Alt)]
    public void OtherKeysDoNotFinish(Key key,ModifierKeys modifiers) => Assert.That(CaptureIntents.FromKey(key,modifiers),Is.Null);

    [TestCase(ModifierKeys.None,CaptureIntent.Preview)]
    [TestCase(ModifierKeys.Control,CaptureIntent.Copy)]
    [TestCase(ModifierKeys.Shift,CaptureIntent.Edit)]
    [TestCase(ModifierKeys.Control|ModifierKeys.Shift,CaptureIntent.Copy)]
    [TestCase(ModifierKeys.Alt,CaptureIntent.Preview)]
    public void MouseReleaseModifiersMapToIntents(ModifierKeys modifiers,CaptureIntent expected) => Assert.That(CaptureIntents.FromRelease(modifiers),Is.EqualTo(expected));
}
