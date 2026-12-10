using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SlipShot.Core;
using SlipShot.Services;

namespace SlipShot.UI;
// Borderless, translucent-capable reference. Native.Protect makes it non-activating, so every control is mouse-driven;
// the key handlers only run if something else gives the window focus.
internal sealed class PinWindow : Window
{
    public long ImageBytes { get; }
    internal double Zoom { get; private set; } = 1;
    private readonly Size _natural;
    private readonly Border _badge;
    private readonly TextBlock _label;
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(1) };
    internal PinWindow(BitmapSource bitmap)
    {
        Title="SlipShot · Pinned reference";WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;
        ShowActivated=false;Topmost=true;ShowInTaskbar=false;
        Theme.Apply(this); ImageBytes=(long)bitmap.PixelWidth*bitmap.PixelHeight*4;
        AutomationProperties.SetName(this,"Pinned screenshot reference");
        AutomationProperties.SetHelpText(this,"Drag to move. Ctrl+wheel zooms, wheel changes opacity, double-click resets, right-click for options.");
        var image=new Image { Source=bitmap,Stretch=Stretch.Fill };
        AutomationProperties.SetName(image,"Pinned screenshot reference");
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        _label=Theme.Text("",12);_label.TextWrapping=TextWrapping.NoWrap;
        _badge=new Border { Child=_label,Padding=new Thickness(8,3,8,3),CornerRadius=new CornerRadius(4),Margin=new Thickness(6),
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Opacity=0,IsHitTestVisible=false };
        _badge.SetResourceReference(Border.BackgroundProperty,"Panel");
        var frame=new Border { BorderThickness=new Thickness(1),Child=new Grid { Children={ image,_badge } } };
        frame.SetResourceReference(Border.BorderBrushProperty,"Accent");
        Content=frame;
        var system=VisualTreeHelper.GetDpi(this).DpiScaleX;
        _natural=new Size(bitmap.PixelWidth/system,bitmap.PixelHeight/system);
        var area=SystemParameters.WorkArea;
        Fit(ResourcePolicy.PinSize(bitmap.PixelWidth,bitmap.PixelHeight,system,area.Width,area.Height).Width/_natural.Width,false);
        ContextMenu=Menu();
        _hide.Tick+=(_,_)=>{_hide.Stop();if(Theme.MotionEnabled)_badge.BeginAnimation(OpacityProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(250)));else _badge.Opacity=0;};
        MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)Reset();else if(e.ButtonState==MouseButtonState.Pressed){try{DragMove();}catch(InvalidOperationException){}}};
        MouseWheel+=(_,e)=>{int step=Math.Sign(e.Delta);if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control))SetZoom(ResourcePolicy.PinStep(Zoom,step,.1,4));else SetOpacity(ResourcePolicy.PinStep(Opacity,step,.2,1));e.Handled=true;};
        KeyDown+=(_,e)=>{switch(e.Key){case Key.Escape:Close();break;case Key.Add or Key.OemPlus:SetZoom(ResourcePolicy.PinStep(Zoom,1,.1,4));break;
            case Key.Subtract or Key.OemMinus:SetZoom(ResourcePolicy.PinStep(Zoom,-1,.1,4));break;case Key.D0 or Key.NumPad0:Reset();break;default:return;}e.Handled=true;};
        // shortcut: sizes from system DPI, so 100% is 1:1 only on system-DPI monitors; pass the capture scale in to upgrade.
        SourceInitialized+=(_,_)=>Native.Protect(this,true);
        Closed+=(_,_)=>{_hide.Stop();image.Source=null;};
    }
    private ContextMenu Menu()
    {
        var menu=new ContextMenu();
        MenuItem Item(string header,Action action){var item=new MenuItem { Header=header };item.Click+=(_,_)=>action();return item;}
        menu.Items.Add(Item("Zoom 100%",()=>SetZoom(1)));
        var opacity=new MenuItem { Header="Opacity" };
        foreach(double value in new[] { 1,.75,.5 })opacity.Items.Add(Item($"{value*100:0}%",()=>SetOpacity(value)));
        menu.Items.Add(opacity);menu.Items.Add(new Separator());
        menu.Items.Add(Item("Close",Close));
        return menu;
    }
    internal void Reset(){SetZoom(1);SetOpacity(1);}
    internal void SetZoom(double zoom){Fit(Math.Clamp(zoom,.1,4),true);Flash($"Zoom {Zoom*100:0}%");}
    internal void SetOpacity(double opacity){Opacity=Math.Clamp(opacity,.2,1);Flash($"Opacity {Opacity*100:0}%");}
    // Resizes around the current centre; the +2 is the 1px accent frame.
    private void Fit(double zoom,bool keepCentre)
    {
        Zoom=zoom;
        double width=Math.Max(1,_natural.Width*Zoom)+2,height=Math.Max(1,_natural.Height*Zoom)+2;
        if(keepCentre&&double.IsFinite(Left)&&double.IsFinite(Top)){Left+=(Width-width)/2;Top+=(Height-height)/2;}
        Width=width;Height=height;
    }
    private void Flash(string text)
    {
        _label.Text=text;AutomationProperties.SetItemStatus(this,text);
        _badge.BeginAnimation(OpacityProperty,null);_badge.Opacity=1;_hide.Stop();_hide.Start();
    }
}
