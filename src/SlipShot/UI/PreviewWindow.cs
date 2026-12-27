using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SlipShot.Core;
using SlipShot.Services;

namespace SlipShot.UI;

internal sealed class PreviewWindow : Window
{
    private readonly DispatcherTimer timer;
    private readonly CaptureMonitor monitor;
    private readonly TranslateTransform translation = new();
    private readonly PreviewGesture gesture = new();
    private readonly Stopwatch clock = new();
    private readonly TimeSpan previewDuration;
    private PreviewLifetime lifetime;
    private bool dragging;
    private bool closeRequested;
    private bool copying;
    private bool saving;

    internal bool IsDragging => dragging;

    internal PreviewWindow(BitmapSource image, CaptureMonitor monitor, int seconds, Action edit, Func<Task> copy,
        Func<Task<bool>> save, Action pin, Action<DependencyObject, BitmapSource>? drag = null,EditDocument? document=null,Action? openLocation=null,string? status=null)
    {
        this.monitor = monitor;
        previewDuration = TimeSpan.FromSeconds(seconds);
        lifetime = new PreviewLifetime(previewDuration);
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += Tick;
        Title = "SlipShot capture preview";
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = Math.Max(180, Math.Min(328, monitor.Work.Width / monitor.Scale - 32));
        MaxHeight = Math.Max(120, monitor.Work.Height / monitor.Scale - 32);
        Theme.Apply(this);

        var stack = new StackPanel { Margin = new Thickness(14) };
        var heading = new DockPanel();
        Button close = Theme.IconButton("Dismiss preview", "M 3,3 L 13,13 M 13,3 L 3,13", Dismiss, size: 28);
        close.MinHeight = 28;
        close.Margin = new Thickness(0);
        close.Padding = new Thickness(7);
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement mark = Branding.Mark(18);
        mark.Margin = new Thickness(0, 0, 8, 0);
        titleRow.Children.Add(mark);
        TextBlock title = Theme.Text("Capture ready", 14);
        title.FontWeight = FontWeights.SemiBold;
        titleRow.Children.Add(title);
        heading.Children.Add(titleRow);
        stack.Children.Add(heading);

        var thumbnail = new Image
        {
            Source = image,
            Height = Math.Clamp((Width - 28) * image.PixelHeight / image.PixelWidth, 88, 190),
            Stretch = Stretch.Uniform
        };
        RenderOptions.SetBitmapScalingMode(thumbnail, BitmapScalingMode.HighQuality);
        var imageButton = new Button
        {
            Content = thumbnail,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 12, 0, 10),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = "Click to edit. Dragging creates a temporary PNG beside SlipShot."
        };
        imageButton.SetResourceReference(BackgroundProperty, "Canvas");
        AutomationProperties.SetName(imageButton, "Edit captured image, or drag it to another app");
        imageButton.SizeChanged += (_, _) => imageButton.Clip = new RectangleGeometry(new Rect(imageButton.RenderSize), 8, 8);
        stack.Children.Add(imageButton);

        var metadata = new Grid();
        metadata.ColumnDefinitions.Add(new ColumnDefinition());
        metadata.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock hint = Theme.Text(status ?? "Drag image to another app", 11, true);
        hint.TextWrapping = TextWrapping.NoWrap;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        hint.ToolTip = imageButton.ToolTip;
        // The card never takes focus, so status changes are announced as a polite live region.
        AutomationProperties.SetLiveSetting(hint, AutomationLiveSetting.Polite);
        EventHandler announce = (_, _) => UIElementAutomationPeer.CreatePeerForElement(hint)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        var hintText = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        hintText.AddValueChanged(hint, announce);
        metadata.Children.Add(hint);
        TextBlock dimensions = Theme.Text($"{image.PixelWidth} × {image.PixelHeight}", 11, true);
        dimensions.Margin = new Thickness(8, 0, 0, 0);
        dimensions.TextWrapping = TextWrapping.NoWrap;
        Grid.SetColumn(dimensions, 1);
        metadata.Children.Add(dimensions);
        stack.Children.Add(metadata);

        var actions = new UniformGrid { Columns = 4 };
        AddAction("Edit", "M 2,11 L 1,15 L 5,14 L 14,5 L 10,1 Z M 8,3 L 12,7", edit, true);
        Button? copyButton=null;
        copyButton=AddAction("Copy", "M 5,5 L 14,5 L 14,15 L 5,15 Z M 2,11 L 1,11 L 1,1 L 10,1 L 10,2", ()=>_ = CopyImageAsync());
        bool savedHere=document?.IsSaved==true;
        Button? saveButton=null;
        saveButton=AddAction("Save", "M 2,1 L 11,1 L 15,5 L 15,15 L 1,15 L 1,1 Z M 5,1 L 5,6 L 11,6 L 11,1 M 5,15 L 5,10 L 11,10 L 11,15", ()=>_ = SaveImageAsync());
        UpdateSaveState();if(document is not null)document.Changed+=UpdateSaveState;
        MouseEnter+=(_,_)=>{if(document is not null)ImageFiles.RefreshSavedState(document);};
        AddAction("Pin", "M 5,1 L 11,1 M 6,1 L 6,6 L 3,10 L 13,10 L 10,6 L 10,1 M 8,10 L 8,15", pin);
        var actionGroup = new Border { Child = actions, CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Margin = new Thickness(0, 12, 0, 0) };
        actionGroup.SetResourceReference(Border.BackgroundProperty, "Canvas");
        stack.Children.Add(actionGroup);
        var footer = new Grid { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock retention = Theme.Text($"Auto-hide: {seconds}s · Latest in tray", 11, true);
        retention.VerticalAlignment = VerticalAlignment.Center;
        retention.TextWrapping = TextWrapping.NoWrap;
        retention.TextTrimming = TextTrimming.CharacterEllipsis;
        retention.ToolTip = $"Auto-hides after {seconds} seconds, with up to {seconds*2} additional seconds of hover grace. Holding/dragging pauses it. Accepted drops and data read by another app keep a temporary PNG in data/drag-out for about 24 hours, even if the drag is then canceled; a later drag cleans it up, sooner if the folder is full.";
        footer.Children.Add(retention);
        if(openLocation is not null)
        {
            Button folderButton = Theme.IconButton("Open file location", "M 1,5 L 1,2 L 6,2 L 8,5 L 15,5 L 15,14 L 1,14 Z M 1,5 L 15,5", () =>
            {
                try {openLocation();hint.Text=File.Exists(document?.SavedPath)?"Saved file shown in folder":"Capture folder opened";}
                catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {hint.Text="Folder unavailable · check Settings";hint.ToolTip=error.Message;}
                if(!lifetime.IsDismissing){lifetime=new PreviewLifetime(previewDuration);clock.Restart();}
            }, size: 28);
            folderButton.Margin = new Thickness(8, 0, 0, 0);
            folderButton.SetResourceReference(Control.BorderBrushProperty, "Border");
            folderButton.ToolTip = "Open captures folder";
            Grid.SetColumn(folderButton, 1);
            footer.Children.Add(folderButton);
        }
        stack.Children.Add(footer);

        var card = new Border { Child = stack, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), RenderTransform = translation };
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Border");
        Content = new ScrollViewer { Content = card, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        imageButton.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (dragging || lifetime.IsDismissing) return;
            gesture.Press(e.GetPosition(imageButton));
            if (!imageButton.CaptureMouse()) gesture.Cancel();
        };
        imageButton.PreviewMouseMove += (_, e) =>
        {
            if (dragging || !gesture.Holding) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                gesture.Cancel();
                imageButton.ReleaseMouseCapture();
                return;
            }
            if (!gesture.Move(e.GetPosition(imageButton), SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance)) return;
            e.Handled = true;
            dragging = true;
            imageButton.ReleaseMouseCapture();
            hint.Text = "Drop into an app that accepts files";
            try
            {
                drag?.Invoke(imageButton, image);
                hint.Text = "Ready to drag again";
                hint.ToolTip = imageButton.ToolTip;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                ArgumentException or NotSupportedException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
            {
                hint.Text = "Drag unavailable · use Copy or Save";
                hint.ToolTip = error.Message;
            }
            finally
            {
                gesture.Cancel();
                dragging = false;
                lifetime = new PreviewLifetime(previewDuration);
                clock.Restart();
                if (closeRequested) Close();
                else if (IsVisible) timer.Start();
            }
        };
        imageButton.PreviewMouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (dragging) return;
            bool clicked = gesture.Release();
            imageButton.ReleaseMouseCapture();
            if (clicked && new Rect(imageButton.RenderSize).Contains(e.GetPosition(imageButton)) && !lifetime.IsDismissing) edit();
        };
        imageButton.LostMouseCapture += (_, _) => { if (!dragging) gesture.Cancel(); };
        imageButton.Click += (_, _) => { if (!gesture.Holding && !dragging && !lifetime.IsDismissing) edit(); };
        imageButton.QueryContinueDrag += (_, e) =>
        {
            if (!closeRequested) return;
            e.Action = DragAction.Cancel;
            e.Handled = true;
        };

        SourceInitialized += (_, _) => Native.Protect(this, true);
        // WPF rescales from the top-left on a DPI change; re-anchor to the bottom-left stack slot.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(() => Place(placedOffset)));
        Loaded += (_, _) =>
        {
            Place();
            if (Theme.MotionEnabled && !lifetime.IsDismissing)
            {
                translation.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-24, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                Theme.AnimateEntrance(this);
            }
            clock.Start();
            timer.Start();
        };
        Closed += (_, _) => { timer.Stop(); clock.Stop(); gesture.Cancel(); thumbnail.Source = null;hintText.RemoveValueChanged(hint, announce);if(document is not null)document.Changed-=UpdateSaveState; };

        void UpdateSaveState()
        {
            bool alreadySaved=document?.IsSaved??savedHere;
            saveButton!.IsEnabled=!saving&&!alreadySaved;
            if(saveButton.Content is StackPanel content && content.Children[1] is TextBlock label)label.Text=alreadySaved?"Saved":"Save";
            AutomationProperties.SetName(saveButton,alreadySaved?"Image saved":"Save");
        }
        async Task SaveImageAsync()
        {
            if(saving||(document?.IsSaved??savedHere))return;
            saving=true;UpdateSaveState();hint.Text="Saving image…";
            try {savedHere=await save();hint.Text=!savedHere?"Not saved · try again":document?.SavedPath is string path?"Saved as "+Path.GetFileName(path):"Saved to your capture folder";}
            catch(Exception error){hint.Text="Save failed · try again";hint.ToolTip=error.Message;}
            finally {saving=false;UpdateSaveState();if(!lifetime.IsDismissing){lifetime=new PreviewLifetime(previewDuration);clock.Restart();}}
        }

        async Task CopyImageAsync()
        {
            if(copying)return;copying=true;copyButton!.IsEnabled=false;hint.Text="Copying image…";
            try {await copy();hint.Text="Copied · Ctrl+V to paste";}
            catch(OperationCanceledException) {hint.Text="A newer copy replaced this one";}
            catch(Exception error) {hint.Text="Copy failed · try again";hint.ToolTip=error.Message;}
            finally {copying=false;copyButton.IsEnabled=true;if(!lifetime.IsDismissing){lifetime=new PreviewLifetime(previewDuration);clock.Restart();}}
        }

        Button AddAction(string label, string path, Action action, bool primary = false)
        {
            Button button = Theme.Button(label, action, primary);
            button.Margin = new Thickness(1, 0, 1, 0);
            button.Padding = new Thickness(5, 6, 5, 6);
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Theme.Glyph(path, 13));
            var text = new TextBlock { Text = label, FontSize = 12, Margin = new Thickness(5, 0, 0, 0) };
            text.SetResourceReference(TextBlock.ForegroundProperty, primary ? "OnAccent" : "Ink");
            content.Children.Add(text);
            button.Content = content;
            actions.Children.Add(button);
            return button;
        }
    }

    private double placedOffset;
    internal IntPtr Monitor => monitor.Handle;
    internal double Scale => monitor.Scale;

    // Returns the placed physical height so the controller can stack older cards above this one.
    internal double Place(double offset = 0)
    {
        placedOffset = offset;
        Rect rect = PreviewStack.Bounds(new Rect(monitor.Work.Left, monitor.Work.Top, monitor.Work.Width, monitor.Work.Height), monitor.Scale, new Size(ActualWidth, ActualHeight), offset);
        Native.Place(this, new Native.RectI { Left = (int)rect.Left, Top = (int)rect.Top, Right = (int)rect.Right, Bottom = (int)rect.Bottom });
        return rect.Height;
    }

    private void Tick(object? sender, EventArgs e)
    {
        TimeSpan elapsed = clock.Elapsed;
        clock.Restart();
        // Close from the timer even if a fade is replaced, disabled or never receives Completed.
        if (lifetime.IsDismissing) {if(lifetime.AdvanceDismissal(elapsed))Close();return;}
        if (!dragging && gesture.CancelReleasedHold(Native.PrimaryButtonDown()) && IsMouseCaptureWithin && Mouse.Captured is UIElement captured)
            captured.ReleaseMouseCapture();
        IntPtr handle=new WindowInteropHelper(this).Handle;
        bool passive=Native.PointerInside(handle) || (Native.GetForegroundWindow()==handle && IsKeyboardFocusWithin);
        if (lifetime.Advance(elapsed,passive,!IsVisible || gesture.Holding || dragging || copying || saving)) Dismiss();
    }

    internal void Dismiss()
    {
        if (dragging) { closeRequested = true; return; }
        if (lifetime.IsDismissing) return;
        gesture.Cancel();
        TimeSpan duration = lifetime.BeginDismiss(Theme.MotionEnabled);
        if (duration == TimeSpan.Zero) { Close(); return; }
        clock.Restart();timer.Start();
        var fade = new DoubleAnimation(0, duration);
        BeginAnimation(OpacityProperty, fade);
        translation.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-16, TimeSpan.FromMilliseconds(120)));
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!dragging) return;
        closeRequested = true;
        e.Cancel = true;
    }
}
