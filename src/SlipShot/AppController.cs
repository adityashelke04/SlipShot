using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SlipShot.Core;
using SlipShot.Services;
using SlipShot.UI;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace SlipShot;

internal sealed class AppController : IDisposable
{
    private readonly Application app;
    private readonly SettingsStore store=new(Path.Combine(AppContext.BaseDirectory,"data","settings.json"));
    private readonly IDesktopCapture capture=new DesktopCapture();
    private readonly DragTransferStore dragTransfers=new(Path.Combine(AppContext.BaseDirectory,"data","drag-out"));
    private readonly PreviewQueue<Card> cards=new();
    private readonly List<EditorWindow> editors=new();
    private readonly List<PinWindow> pins=new();
    private readonly Dictionary<EditorWindow,EditDocument> documents=new();
    private readonly CaptureGate captureGate=new();
    private readonly CancellationTokenSource lifetime=new();
    private AppSettings settings=new();
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripMenuItem? captureItem;
    private System.Drawing.Icon? icon;
    private Hotkeys? hotkeys;
    private bool hotkeyActive;
    private Captured? unpublished; // Delivered, shown once the capture gate frees.
    private SettingsWindow? preferences;
    private Captured? latest;
    private SelectionWindow? overlay;
    private CancellationTokenSource? activeCapture;
    private bool disposed;
    private bool exitRequested;
    private CancellationTokenSource? copyRequest;
    private CancellationTokenSource? delayRequest;
    private (CaptureMonitor Monitor,Int32Rect Rect)? lastRegion; // In memory only.
    private bool saving;
    internal AppController(Application app) => this.app=app;

    internal void Start()
    {
        settings=store.Load();Theme.Configure(settings.Appearance,settings.ReducedMotion);
        var menu=new Forms.ContextMenuStrip();
        captureItem=new Forms.ToolStripMenuItem("Capture region",null,(_,_)=>Dispatch(()=>_ = CaptureRegionAsync())) {ShortcutKeyDisplayString=settings.Hotkey,ShowShortcutKeys=true};
        captureItem.Font=new System.Drawing.Font(menu.Font,System.Drawing.FontStyle.Bold); // Default action, as for tray double-click.
        menu.Items.Add(captureItem);
        var repeatItem=menu.Items.Add("Repeat last region",null,(_,_)=>Dispatch(()=>_ = CaptureRegionAsync(repeat:true)));
        var delayed=new Forms.ToolStripMenuItem("Capture after delay");
        foreach(int seconds in new[]{3,5,10})delayed.DropDownItems.Add(seconds+" s",null,(_,_)=>Dispatch(()=>_ = CaptureAfterDelayAsync(seconds)));
        delayed.DropDownOpening+=(_,_)=> {delayed.DropDown.Renderer=menu.Renderer;delayed.DropDown.BackColor=menu.BackColor;delayed.DropDown.ForeColor=menu.ForeColor;};
        menu.Items.Add(delayed);
        var editItem=menu.Items.Add("Edit latest capture",null,(_,_)=>Dispatch(()=> {if(latest is not null) OpenEditor(latest);}));
        var showItem=menu.Items.Add("Show latest preview",null,(_,_)=>Dispatch(ReopenPreview));
        menu.Items.Add("Open captures folder",null,(_,_)=>Dispatch(()=>
        {
            try {CaptureFolder.Open(settings.SaveDirectory);}
            catch(Exception ex) when(IsExpected(ex)) {Notify("Captures folder unavailable. Check the save folder in Settings. "+Friendly(ex));}
        }));
        // Disable unavailable actions instead of explaining them in a balloon after the click.
        menu.Opening+=(_,_)=> {Theme.Apply(menu);editItem.Enabled=showItem.Enabled=latest is not null;repeatItem.Enabled=lastRegion is not null;};
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Settings",null,(_,_)=>Dispatch(OpenSettings));
        menu.Items.Add("Forget in-memory previews",null,(_,_)=>Dispatch(Forget));
        menu.Items.Add("Exit",null,(_,_)=>Dispatch(TryExit));
        icon=Branding.CreateTrayIcon();
        tray=new Forms.NotifyIcon {Icon=icon,Text="SlipShot · "+settings.Hotkey,ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=(_,_)=>Dispatch(()=>_ = CaptureRegionAsync());
        hotkeys=new Hotkeys();hotkeys.Invoked+=()=>_ = CaptureRegionAsync();
        hotkeyActive=hotkeys.Register(settings.Hotkey);UpdateTrayText();
        // One balloon: a second ShowBalloonTip would replace the first before it is read.
        string ready=hotkeyActive?"Ready · "+settings.Hotkey+" captures a region. Screenshots stay in memory until you save or deliberately drag them.":"Capture hotkey is unavailable. Use the tray menu and choose another binding in Settings.";
        Notify(store.LoadWarning is null?ready:store.LoadWarning+" "+ready);
        app.SessionEnding+=(_,e)=>
        {
            // Never lose unsaved edits silently at logoff; the user resolves them in the editor.
            foreach(var open in editors)open.FlushText();
            var dirty=documents.FirstOrDefault(pair=>pair.Value.IsDirty).Key;
            if(dirty is null)return;
            e.Cancel=true;dirty.Activate();Notify("Save or discard your SlipShot edits before signing out.");
        };
        SystemEvents.DisplaySettingsChanged+=DisplaysChanged;
        SystemEvents.UserPreferenceChanged+=PreferencesChanged;
    }

    private async Task CaptureAfterDelayAsync(int seconds)
    {
        if(disposed||exitRequested)return;
        delayRequest?.Cancel();
        using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        delayRequest=request;
        try
        {
            for(int left=seconds;left>0;left--){if(tray is not null)tray.Text="SlipShot · capturing in "+left+"s";await Task.Delay(1000,request.Token);}
        }
        catch(OperationCanceledException){return;}
        finally {if(ReferenceEquals(delayRequest,request)){delayRequest=null;if(!disposed)UpdateTrayText();}}
        await CaptureRegionAsync();
    }

    private async Task CaptureRegionAsync(bool repeat=false)
    {
        // Hiding a modal dialog would end its modal loop and strand its buttons.
        if(System.Windows.Interop.ComponentDispatcher.IsThreadModal||Native.HasOpenDialog()){Notify("Close the open SlipShot dialog before capturing.");return;}
        if(disposed||exitRequested||Dragging||!captureGate.TryBegin(out long generation)) return;
        var hidden=new List<Window>();
        Task<BitmapSource>? pending=null;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        activeCapture=cancel;
        try
        {
            var monitor=Native.MonitorAtPointer();
            Int32Rect reused=default;
            if(repeat&&lastRegion is {} last)
            {
                var refreshed=Native.RefreshMonitor(last.Monitor);
                // RefreshMonitor falls back to the pointer monitor when the remembered one is gone; require the same handle.
                repeat=refreshed.Handle==last.Monitor.Handle&&RegionMemory.TryReuse(last.Monitor.Bounds.Width,last.Monitor.Bounds.Height,refreshed.Bounds.Width,refreshed.Bounds.Height,last.Rect,out reused);
                if(repeat)monitor=refreshed;else Notify("That display changed, so select the region again.");
            }
            else if(repeat){repeat=false;Notify("No region to repeat yet. Select one now.");}
            long framePixels=(long)monitor.Bounds.Width*monitor.Bounds.Height;
            // Cards never refuse a capture: retire the oldest idle card until the new frame fits.
            bool retired=false;
            while(!ResourcePolicy.CanAllocate(RetainedBytes(),framePixels))
            {
                long before=RetainedBytes();
                if(cards.RetireOldest(x=>x.Window.IsDragging) is not Card old)break;
                old.Window.Close();retired=true;
                if(RetainedBytes()>=before)break; // Its image is still held elsewhere; retiring more frees nothing.
            }
            if(retired)LayoutCards();
            if(!ResourcePolicy.CanAllocate(RetainedBytes(),framePixels)) {Notify("Close an editor or pinned reference, or forget previews, before another capture to keep image memory bounded.");return;}
            foreach(Window window in app.Windows.Cast<Window>().ToArray())
            {
                if(window.IsVisible) {hidden.Add(window);Native.HideForCapture(window);}
            }
            // Allow the tray menu to close, then wait for DWM to present hidden own windows.
            await app.Dispatcher.InvokeAsync(()=> { },System.Windows.Threading.DispatcherPriority.ContextIdle);
            pending=capture.CaptureAsync(monitor,cancel.Token);
            BitmapSource frame=await pending.WaitAsync(TimeSpan.FromSeconds(3),cancel.Token);
            if(disposed||!captureGate.IsCurrent(generation))return;
            var intent=CaptureIntent.Preview;
            if(!repeat)
            {
                var b=monitor.Bounds;
                var window=new SelectionWindow(frame,monitor,WindowSnap.ToFrame(Native.SnapWindows(),b.Left,b.Top,frame.PixelWidth,frame.PixelHeight),settings.AdjustSelection);overlay=window;
                var selected=new TaskCompletionSource<Int32Rect?>(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed+=(_,_)=>selected.TrySetResult(window.Selection);
                window.Show();
                Int32Rect? rect=await selected.Task;
                overlay=null;intent=window.Intent;
                if(rect is null||cancel.IsCancellationRequested||!captureGate.IsCurrent(generation))return;
                reused=rect.Value;lastRegion=(monitor,reused);
            }
            await DeliverAsync(frame,reused,monitor,intent);
        }
        catch(TimeoutException) {cancel.Cancel();captureGate.Cancel();Notify("Capture timed out. Try again after the display is responsive, or use borderless/windowed mode.");}
        catch(OperationCanceledException) { }
        catch(Exception ex) when(IsExpected(ex)) {Notify("Capture unavailable. "+Friendly(ex));}
        finally
        {
            activeCapture=null;
            try
            {
                foreach(var window in hidden)
                {
                    if(disposed||!app.Windows.Cast<Window>().Contains(window))continue;
                    Native.ShowAfterCapture(window);
                }
            }
            finally // A window that fails to return must not block every later capture.
            {
                // A timed-out native call cannot be killed safely. Keep the capture gate occupied until it returns.
                if(pending is not null&&!pending.IsCompleted)
                {
                    _=pending.ContinueWith(task=> { _=task.Exception; Dispatch(()=> {captureGate.TryComplete(generation);ShowPreview();}); },TaskScheduler.Default);
                }
                else {captureGate.TryComplete(generation);if(!disposed)ShowPreview();}
            }
        }
    }

    private async Task DeliverAsync(BitmapSource frame,Int32Rect rect,CaptureMonitor monitor,CaptureIntent intent)
    {
        // Copy pixels into a detached bitmap: CroppedBitmap alone would retain the whole monitor frame.
        var crop=new CroppedBitmap(frame,rect);
        int stride=checked(rect.Width*4);var pixels=new byte[checked(stride*rect.Height)];
        crop.CopyPixels(pixels,stride,0);
        var image=BitmapSource.Create(rect.Width,rect.Height,96,96,PixelFormats.Bgra32,null,pixels,stride);image.Freeze();
        var captured=new Captured(image,monitor);latest=captured;
        unpublished=captured; // Older cards stay; the new one joins the stack below them.
        // Edit and Pin show their own window instead of the card; the card stays if they are refused.
        if(intent==CaptureIntent.Edit&&OpenEditor(captured)){unpublished=null;return;}
        if(intent==CaptureIntent.Pin)
        {try {Pin(image);unpublished=null;return;}catch(InvalidOperationException ex){Notify(ex.Message);}}
        if((settings.AutoCopy||intent==CaptureIntent.Copy)&&await PreviewCopyAsync(image))captured.Hint="Copied · Ctrl+V to paste";
        if(intent==CaptureIntent.Save&&await SaveAsync(captured.Document))captured.Hint="Saved as "+Path.GetFileName(captured.Document.SavedPath);
    }

    private void ShowPreview()
    {
        if(disposed||exitRequested||captureGate.IsBusy||unpublished is not Captured shot)return;
        unpublished=null;
        _=shot.Png; // Encode in the background now, so a drag starts without a pause.
        ImageFiles.RefreshSavedState(shot.Document);
        string? hint=shot.Hint;shot.Hint=null; // Show an intent's result once, not again on reopen.
        var card=new PreviewWindow(shot.Image,shot.Monitor,settings.PreviewSeconds,
            ()=>OpenEditor(shot),()=>CopyAsync(new EditDocument(shot.Image)),
            ()=>SaveAsync(shot.Document),()=> {try {Pin(shot.Image);}catch(InvalidOperationException ex){Notify(ex.Message);} },(source,image)=>DragImage(source,image,shot.Png),shot.Document,()=>CaptureFolder.Open(settings.SaveDirectory,shot.Document.SavedPath),hint);
        var entry=new Card(card,shot);
        foreach(var old in cards.Push(entry,x=>x.Window.IsDragging))old.Window.Close();
        // A card removed from the stack first (retired, forgotten) closes without relayout or resurfacing.
        card.Closed+=(_,_)=> {if(cards.Remove(entry))LayoutCards();};
        card.Loaded+=(_,_)=>LayoutCards();
        card.Show();
    }
    // Newest at the bottom of each monitor's work area; older cards shift up.
    private void LayoutCards()
    {
        if(disposed||exitRequested)return;
        var offsets=new Dictionary<IntPtr,double>();
        foreach(var (window,_) in cards.Items.Reverse())
        {
            if(!window.IsLoaded)continue;
            offsets.TryGetValue(window.Monitor,out double offset);
            offsets[window.Monitor]=offset+window.Place(offset)+PreviewStack.Gap(window.Scale);
        }
    }
    private bool Dragging=>cards.Items.Any(x=>x.Window.IsDragging);
    private Card? CardFor(BitmapSource image)=>cards.Items.LastOrDefault(x=>ReferenceEquals(x.Shot.Image,image));
    // A dragging card stays tracked so the Dragging guard keeps holding during DoDragDrop.
    private void CloseCards() {foreach(var card in cards.Items.Where(x=>!x.Window.IsDragging).ToArray()){cards.Remove(card);card.Window.Close();}}
    private void ReopenPreview()
    {
        if(captureGate.IsBusy||Dragging)return;
        if(latest is null){Notify("No capture retained. Choose Capture region to begin.");return;}
        try {latest=latest with {Monitor=Native.RefreshMonitor(latest.Monitor)};}
        catch(Exception ex) when(IsExpected(ex)){Notify("No display is available for the preview. The image remains available through Edit latest capture.");return;}
        if(CardFor(latest.Image) is Card shown){cards.Remove(shown);shown.Window.Close();}
        unpublished=latest;ShowPreview();
    }
    private void Forget()
    {if(Dragging)return;CloseCards();unpublished=null;latest=null;Notify("Preview memory released. Open editors and pinned references remain available.");}

    // The image is already flattened pixels detached from the monitor frame (see DeliverAsync).
    private void DragImage(DependencyObject source,BitmapSource image,Task<byte[]> png)
    {
        if(!ResourcePolicy.CanAllocate(RetainedBytes(),(long)image.PixelWidth*image.PixelHeight,2))throw new InvalidOperationException("Close another editor or reference before dragging this image.");
        bool held=Native.PrimaryButtonDown();
        using var transfer=dragTransfers.Prepare(image,png.GetAwaiter().GetResult());
        // Released while a large image was still encoding: starting now would drop it wherever the pointer is.
        if(held&&!Native.PrimaryButtonDown())return;
        try
        {
            transfer.Trace.Record("native_start",leftButtonDown:Native.PrimaryButtonDown());
            var effect=DragDrop.DoDragDrop(source,transfer.Data,DragDropEffects.Copy);
            transfer.Trace.Record("native_return", effect:(int)effect);
            transfer.Complete((effect&DragDropEffects.Copy)!=0);
        }
        catch(Exception error)
        {
            transfer.Trace.Record("native_failed",error:error);
            throw;
        }
    }

    private bool OpenEditor(Captured shot)
    {
        ImageFiles.RefreshSavedState(shot.Document);
        var existing=documents.FirstOrDefault(pair=>ReferenceEquals(pair.Value.Source,shot.Image)).Key;
        if(existing is not null){existing.Activate();CardFor(shot.Image)?.Window.Dismiss();return true;}
        if(editors.Count>=3){Notify("Three editors are already open. Close one before editing another capture.");return false;}
        var document=shot.Document.Fork();
        var editor=new EditorWindow(document,SaveAsync,CopyAsync,Pin,SaveAsAsync);
        editors.Add(editor);documents.Add(editor,document);
        editor.SourceInitialized+=(_,_)=>Native.Protect(editor,false);
        editor.Closed+=(_,_)=> {editors.Remove(editor);documents.Remove(editor);if(exitRequested)app.Dispatcher.BeginInvoke(new Action(TryExit));};
        editor.Show();editor.Activate(); // Explicit Edit interaction only.
        CardFor(shot.Image)?.Window.Dismiss();return true;
    }
    private void Pin(BitmapSource image)
    {
        if(pins.Count>=3||!ResourcePolicy.CanAllocate(RetainedBytes(),(long)image.PixelWidth*image.PixelHeight,1))throw new InvalidOperationException("Close a pinned reference or editor before pinning another image.");
        var pin=new PinWindow(image);pins.Add(pin);pin.Closed+=(_,_)=>pins.Remove(pin);pin.Show();
    }
    private async Task CopyAsync(EditDocument document)
    {
        if(!ResourcePolicy.CanAllocate(RetainedBytes(),(long)document.State.Crop.Width*(long)document.State.Crop.Height,5))throw new InvalidOperationException("There is not enough image memory to copy this capture. Close another editor/reference or save it instead.");
        copyRequest?.Cancel();
        using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        copyRequest=request;
        try {await ClipboardWriter.CopyAsync(DocumentRenderer.Render(document),new WindowsClipboardSink(),request.Token);} // Callers show Copied in their own window.
        finally {if(ReferenceEquals(copyRequest,request))copyRequest=null;}
    }
    private async Task<bool> PreviewCopyAsync(BitmapSource image)
    {try {await CopyAsync(new EditDocument(image));return true;}catch(OperationCanceledException){}catch(Exception ex) when(IsExpected(ex)){Notify("Capture is ready, but copying failed. Use Copy on the preview to retry.");}return false;}
    private Task<bool> SaveAsync(EditDocument document)
    {
        ImageFiles.RefreshSavedState(document);
        if(document.SavedPath is string existing && File.Exists(existing))return Task.FromResult(true);
        if(saving)return Task.FromResult(false);saving=true;
        try
        {
            if(!ResourcePolicy.CanAllocate(RetainedBytes(),(long)document.State.Crop.Width*(long)document.State.Crop.Height))throw new InvalidOperationException("Close another editor or reference before saving this image.");
            string folder=string.IsNullOrWhiteSpace(settings.SaveDirectory)?ImageFiles.DefaultSaveDirectory:settings.SaveDirectory;
            ImageFiles.SaveDocument(document,folder,DateTime.Now);
            return Task.FromResult(true); // Editor and card show Saved; errors still speak up.
        }
        catch(Exception ex) when(IsExpected(ex))
        {MessageBox.Show("Could not save to your SlipShot folder. Check the save folder in Settings, or use Save As in the editor. "+Friendly(ex),"SlipShot",MessageBoxButton.OK,MessageBoxImage.Warning);return Task.FromResult(false);}
        finally {saving=false;}
    }
    private Task<bool> SaveAsAsync(EditDocument document)
    {
        if(saving)return Task.FromResult(false);saving=true;
        try
        {
            if(!ResourcePolicy.CanAllocate(RetainedBytes(),(long)document.State.Crop.Width*(long)document.State.Crop.Height))throw new InvalidOperationException("Close another editor or reference before exporting this image.");
            string directory=settings.SaveDirectory??ImageFiles.DefaultSaveDirectory;
            if(!Directory.Exists(directory))directory=AppContext.BaseDirectory;
            var dialog=new SaveFileDialog {Title="Save flattened screenshot",Filter="PNG image|*.png|JPEG image|*.jpg",DefaultExt=".png",AddExtension=true,OverwritePrompt=false,InitialDirectory=directory,FileName=Path.GetFileName(ImageFiles.GenerateName(directory,DateTime.Now))};
            if(dialog.ShowDialog()!=true)return Task.FromResult(false);
            bool exists=File.Exists(dialog.FileName);
            if(exists&&MessageBox.Show("Replace the existing image? This cannot be undone.","SlipShot",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return Task.FromResult(false);
            // New-file writes remain non-overwriting even if another process creates a file after this check.
            var background=(Color)ColorConverter.ConvertFromString(settings.JpegBackground);
            ImageFiles.Save(DocumentRenderer.Render(document),dialog.FileName,exists,settings.JpegQuality,background);
            ImageFiles.RecordSavedFile(document,dialog.FileName,documents.Values.Concat(latest is null?Array.Empty<EditDocument>():new[]{latest.Document}));
            return Task.FromResult(true);
        }
        catch(Exception ex) when(IsExpected(ex)) {MessageBox.Show("Could not save the image. "+Friendly(ex),"SlipShot",MessageBoxButton.OK,MessageBoxImage.Warning);return Task.FromResult(false);}
        finally {saving=false;}
    }

    private void OpenSettings()
    {
        if(preferences is not null){preferences.Activate();return;}
        preferences=new SettingsWindow(settings,changed=>
        {
            bool changedBinding=changed.Hotkey!=settings.Hotkey;
            bool register=changedBinding||!hotkeyActive; // Retry an unchanged binding that failed at startup.
            if(register&&hotkeys?.Register(changed.Hotkey)!=true)return "That hotkey is already in use. Try Ctrl+Alt+Q; tray capture remains available.";
            if(register)hotkeyActive=true;
            try {store.Save(changed);}
            catch(Exception ex) when(IsExpected(ex)) {if(changedBinding){hotkeyActive=hotkeys?.Register(settings.Hotkey)==true;if(!hotkeyActive)hotkeys?.Unregister();UpdateTrayText();}return "Preferences could not be written beside the app. Choose a writable portable folder."+(hotkeyActive?"":" The capture hotkey is currently unavailable.");}
            settings=changed;Theme.Configure(settings.Appearance,settings.ReducedMotion);if(captureItem is not null)captureItem.ShortcutKeyDisplayString=settings.Hotkey;if(tray is not null){UpdateTrayText();if(tray.ContextMenuStrip is not null)Theme.Apply(tray.ContextMenuStrip);}return null;
        });
        preferences.Closed+=(_,_)=>preferences=null;preferences.Show();
    }
    private void TryExit()
    {
        if(disposed)return;
        if(Dragging){Notify("Finish or cancel the drag before exiting SlipShot.");return;}
        exitRequested=true;
        if(editors.Count>0)
        {
            var editor=editors[0];editor.Close();
            if(editors.Contains(editor)) {if(!editor.ClosePending){exitRequested=false;ShowPreview();}return;}
            if(editors.Count>0){app.Dispatcher.BeginInvoke(new Action(TryExit));return;}
        }
        unpublished=null;latest=null;CloseCards();activeCapture?.Cancel();delayRequest?.Cancel();
        app.Shutdown();
    }
    private long RetainedBytes() => documents.Values.Select(x=>x.Source).Concat(cards.Items.Select(x=>x.Shot.Image)).Concat(unpublished is null?Array.Empty<BitmapSource>():new[]{unpublished.Image}).Concat(latest is null?Array.Empty<BitmapSource>():new[]{latest.Image}).Distinct().Sum(x=>(long)x.PixelWidth*x.PixelHeight*4)+pins.Sum(x=>x.ImageBytes);
    private void DisplaysChanged(object? sender,EventArgs e)=>Dispatch(()=> {captureGate.Cancel();activeCapture?.Cancel();delayRequest?.Cancel();lastRegion=null;overlay?.Close();CloseCards();unpublished=null;Notify("Display changed. Pending previews were dismissed; the latest image is still available in the tray.");});
    private void PreferencesChanged(object sender,UserPreferenceChangedEventArgs e)=>Dispatch(()=>{Theme.Configure(settings.Appearance,settings.ReducedMotion);if(tray?.ContextMenuStrip is not null)Theme.Apply(tray.ContextMenuStrip);});
    private void UpdateTrayText() {if(tray is not null)tray.Text="SlipShot · "+(hotkeyActive?settings.Hotkey:"hotkey unavailable");}
    private void Dispatch(Action action) {if(!disposed&&!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(action);}
    private void Notify(string message) {if(!disposed)tray?.ShowBalloonTip(3500,"SlipShot",message,Forms.ToolTipIcon.Info);}
    private static bool IsExpected(Exception ex)=>ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException or NotSupportedException or OutOfMemoryException;
    private static string Friendly(Exception ex)=>ex switch
    {UnauthorizedAccessException=>"The destination is not writable. Choose another folder.",IOException=>"The file or device is unavailable. Choose another location or try again.",OutOfMemoryException=>"Image memory is full. Close editors or pinned references and try again.",_=>"Try again, or check Settings. Protected and exclusive-fullscreen content may be unavailable."};

    public void Dispose()
    {
        if(disposed)return;disposed=true;lifetime.Cancel();
        SystemEvents.DisplaySettingsChanged-=DisplaysChanged;SystemEvents.UserPreferenceChanged-=PreferencesChanged;
        hotkeys?.Dispose();if(tray is not null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Dispose();}icon?.Dispose();
        CloseCards();overlay?.Close();foreach(var pin in pins.ToArray())pin.Close();unpublished=null;latest=null;lifetime.Dispose();
    }
    private sealed record Captured(BitmapSource Image,CaptureMonitor Monitor)
    {
        public EditDocument Document {get;}=new(Image);public string? Hint {get;set;}
        private Task<byte[]>? png;
        // In memory only; no file exists until a drag. A failed encode (low memory) is retried on the next drag.
        public Task<byte[]> Png=>png is null or {IsFaulted:true}?png=Task.Run(()=>ImageFiles.EncodePng(Image)):png;
    }
    private sealed record Card(PreviewWindow Window,Captured Shot);
}
