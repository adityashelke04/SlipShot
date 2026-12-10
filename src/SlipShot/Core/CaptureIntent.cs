using System.Windows.Input;

namespace SlipShot.Core;
public enum CaptureIntent { Preview, Copy, Save, Edit, Pin }
public static class CaptureIntents
{
    // Ctrl+Alt is AltGr on many layouts, so it never counts as a Ctrl shortcut.
    private static bool Ctrl(ModifierKeys modifiers) => (modifiers&(ModifierKeys.Control|ModifierKeys.Alt))==ModifierKeys.Control;
    // Null means the key does not finish the overlay.
    public static CaptureIntent? FromKey(Key key,ModifierKeys modifiers) => (key,Ctrl(modifiers)) switch
    {
        (Key.Enter,false) when (modifiers&ModifierKeys.Alt)==0 => CaptureIntent.Preview,
        (Key.Enter,true) or (Key.C,true) => CaptureIntent.Copy,
        (Key.S,true) => CaptureIntent.Save,
        (Key.E,true) => CaptureIntent.Edit,
        (Key.P,true) => CaptureIntent.Pin,
        _ => null
    };
    // Shift has no other meaning on mouse release; Ctrl wins when both are held.
    public static CaptureIntent FromRelease(ModifierKeys modifiers) =>
        Ctrl(modifiers)?CaptureIntent.Copy:(modifiers&ModifierKeys.Shift)!=0?CaptureIntent.Edit:CaptureIntent.Preview;
}
