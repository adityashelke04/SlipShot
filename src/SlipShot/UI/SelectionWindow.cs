using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using SlipShot.Core;
using SlipShot.Services;

namespace SlipShot.UI;

internal sealed class SelectionWindow : Window
{
    private readonly CaptureMonitor monitor;
    private readonly SelectionSurface surface;
    private readonly IReadOnlyList<Int32Rect> windows;
    private Point? anchor;
    private Point endpoint;
    // Optional step after the release: the selection stays, with handles, until it is confirmed.
    internal const int MoveGrip=8; // 0–7 are EditorWindow.Handles.
    private readonly bool adjust;
    private int grip=-1;
    private Point gripStart;
    private Rect original;
    public Int32Rect? Selection { get; private set; }
    public CaptureIntent Intent { get; private set; }
    // windows: snap targets in frame pixels, topmost first, captured once with the frame.
    internal SelectionWindow(BitmapSource frame,CaptureMonitor monitor,IReadOnlyList<Int32Rect>? windows=null,bool adjust=false)
    {
        this.monitor=monitor; this.adjust=adjust; this.windows=windows??Array.Empty<Int32Rect>();
        Title="SlipShot — select within this monitor";
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; ShowInTaskbar=false; Topmost=true;
        Width=monitor.Bounds.Width/monitor.Scale; Height=monitor.Bounds.Height/monitor.Scale;
        Background=Brushes.Black; Cursor=Cursors.Cross;
        surface=new SelectionSurface(frame); Content=surface;
        SourceInitialized+=(_,_)=> { Native.Place(this,monitor.Bounds); HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(Messages); };
        Loaded+=(_,_)=> { Native.Place(this,monitor.Bounds); Focus(); };
        MouseLeftButtonDown+=(_,e)=>
        {
            bool restart=surface.Adjusting;
            if(restart)
            {
                gripStart=PixelPoint(e.GetPosition(surface)); grip=GripAt(surface.Selection,gripStart,Reach); original=surface.Selection;
                if(grip==MoveGrip && e.ClickCount==2) { Confirm(); return; }
                if(grip>=0) { CaptureMouse(); return; }
                surface.Adjusting=false; Cursor=Cursors.Cross; // Pressing outside starts a new selection.
            }
            if(e.ClickCount==2 && !restart) { SelectAll(); return; }
            anchor=PixelPoint(e.GetPosition(surface)); endpoint=anchor.Value; surface.Hover=WindowSnap.HitTest(this.windows,anchor.Value); CaptureMouse(); Update();
        };
        MouseMove+=(_,e)=>
        {
            var p=PixelPoint(e.GetPosition(surface));
            if(surface.Adjusting)
            {
                if(!IsMouseCaptured) { Cursor=GripAt(surface.Selection,p,Reach) is >=0 and var at?EditorWindow.HandleCursor(at,Cursors.SizeAll):Cursors.Cross; return; }
                surface.Selection=Adjust(original,grip,p-gripStart,FrameSize);
                // The loupe follows the edge being placed, not the pointer a few pixels beside it.
                surface.Pointer=grip==MoveGrip?null:EditorWindow.Handles(surface.Selection)[grip]; surface.InvalidateVisual(); return;
            }
            // Leaving the click slop turns a window click into a free drag.
            if(anchor.HasValue && IsMouseCaptured) { if(!WindowSnap.IsClick(anchor.Value,p)) surface.Hover=null; endpoint=p; Update(); return; }
            var hover=WindowSnap.HitTest(this.windows,p);
            // Repaint only when the hovered window or the source pixel under the pointer changes; 4K frames make every render costly.
            if(hover!=surface.Hover || surface.Pointer is not { } old || (int)old.X!=(int)p.X || (int)old.Y!=(int)p.Y) { surface.Pointer=p; surface.Hover=hover; surface.InvalidateVisual(); }
        };
        MouseLeftButtonUp+=(_,e)=>
        {
            if(surface.Adjusting) { ReleaseMouseCapture(); return; }
            if(!anchor.HasValue) return;
            endpoint=PixelPoint(e.GetPosition(surface)); var intent=CaptureIntents.FromRelease(Keyboard.Modifiers);
            if(surface.Hover is { } snapped) Offer(snapped,intent);
            else if(WindowSnap.IsClick(anchor.Value,endpoint)) { anchor=null; ReleaseMouseCapture(); }
            else if(Region() is { } region) Offer(region,intent);
        };
        LostMouseCapture+=(_,_)=> { if(surface.Adjusting) { surface.Pointer=null; surface.InvalidateVisual(); } else if(IsVisible) { anchor=null; surface.Selection=Rect.Empty; surface.InvalidateVisual(); } };
        KeyDown+=Keys;
        Deactivated+=(_,_)=> { if(IsVisible) Close(); };
    }
    private IntPtr Messages(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
    { if(msg==0x7E || msg==0x2E0) Dispatcher.BeginInvoke(new Action(Close)); return IntPtr.Zero; }
    // Map through the rendered surface size, not the nominal monitor scale, to keep
    // selection coordinates aligned with the displayed frame after WPF layout.
    private Point PixelPoint(Point point) => new(Math.Clamp(point.X/Math.Max(1,surface.ActualWidth)*surface.Frame.PixelWidth,0,surface.Frame.PixelWidth),Math.Clamp(point.Y/Math.Max(1,surface.ActualHeight)*surface.Frame.PixelHeight,0,surface.Frame.PixelHeight));
    private void Update() { surface.Selection=GeometryUtil.Normalize(anchor!.Value,endpoint,new Rect(0,0,surface.Frame.PixelWidth,surface.Frame.PixelHeight)); surface.Pointer=endpoint; surface.InvalidateVisual(); }
    private Int32Rect? Region()
    {
        Update(); var r=surface.Selection;
        if(r.IsEmpty || r.Width<1 || r.Height<1) { anchor=null; ReleaseMouseCapture(); return null; }
        return GeometryUtil.ToPixelRect(r);
    }
    private void Finish() { if(Region() is { } region) { Selection=region; Close(); } }
    // A released selection. Ctrl or Shift on release already names the result, so only a plain release is adjustable.
    internal void Offer(Int32Rect rect,CaptureIntent intent=CaptureIntent.Preview)
    {
        Intent=intent;
        if(!adjust || intent!=CaptureIntent.Preview) { Selection=rect; Close(); return; }
        anchor=null; surface.Adjusting=true; surface.Hover=null; surface.Pointer=null; surface.Selection=new Rect(rect.X,rect.Y,rect.Width,rect.Height);
        ReleaseMouseCapture(); surface.InvalidateVisual();
    }
    private void Confirm() { Selection=GeometryUtil.ToPixelRect(surface.Selection); Close(); }
    private Size FrameSize => new(surface.Frame.PixelWidth,surface.Frame.PixelHeight);
    private double Reach => 10*surface.Frame.PixelWidth/Math.Max(1,surface.ActualWidth);
    // Moves the selection or the edges held by one grip, in whole pixels, inside the frame.
    internal static Rect Adjust(Rect r,int grip,Vector delta,Size frame)
    {
        delta=new Vector(Math.Round(delta.X),Math.Round(delta.Y));
        if(grip==MoveGrip) return new Rect(Math.Clamp(r.X+delta.X,0,frame.Width-r.Width),Math.Clamp(r.Y+delta.Y,0,frame.Height-r.Height),r.Width,r.Height);
        var p=EditorWindow.Handles(r)[grip]+delta;
        return EditorWindow.ResizeBounds(r,grip,new Point(Math.Clamp(p.X,0,frame.Width),Math.Clamp(p.Y,0,frame.Height)));
    }
    // Handle under the pointer, else MoveGrip inside, else -1. Handles reach less far inward on small selections so those can still be moved.
    internal static int GripAt(Rect r,Point p,double reach)
    {
        bool inside=r.Contains(p); if(inside) reach=Math.Min(reach,Math.Min(r.Width,r.Height)/4);
        int best=inside?MoveGrip:-1; var handles=EditorWindow.Handles(r);
        for(int i=0;i<handles.Length;i++)
        {
            double distance=Math.Max(Math.Abs(handles[i].X-p.X),Math.Abs(handles[i].Y-p.Y));
            if(distance<=reach) { reach=distance; best=i; }
        }
        return best;
    }
    private void SelectAll() { anchor=new Point(0,0); endpoint=new Point(surface.Frame.PixelWidth,surface.Frame.PixelHeight); Finish(); }
    private void Keys(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape) { Close(); e.Handled=true; return; }
        int w=surface.Frame.PixelWidth,h=surface.Frame.PixelHeight;
        // Intent keys finish at any time: mid-drag, in keyboard mode, or with no anchor (whole monitor).
        if(CaptureIntents.FromKey(e.Key,Keyboard.Modifiers) is { } intent) { Intent=intent; if(surface.Adjusting) Confirm(); else if(anchor.HasValue) Finish(); else SelectAll(); e.Handled=true; return; }
        if(!anchor.HasValue && !surface.Adjusting && e.Key==Key.F) { Intent=CaptureIntent.Preview; SelectAll(); e.Handled=true; return; }
        if(e.Key==Key.Space && !anchor.HasValue && !surface.Adjusting) { surface.Hover=null; anchor=surface.Pointer??new Point(w/2d,h/2d); endpoint=anchor.Value; Update(); e.Handled=true; return; }
        int step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?10:1;
        Vector move=e.Key switch { Key.Left=>new(-step,0),Key.Right=>new(step,0),Key.Up=>new(0,-step),Key.Down=>new(0,step),_=>default };
        if(move==default) return;
        if(surface.Adjusting)
        {
            // Ctrl+arrows move the bottom-right corner instead of the whole selection.
            if(!IsMouseCaptured) { surface.Selection=Adjust(surface.Selection,(Keyboard.Modifiers&ModifierKeys.Control)!=0?4:MoveGrip,move,FrameSize); surface.InvalidateVisual(); }
            e.Handled=true; return;
        }
        // No anchor yet: arrows move the virtual crosshair that Space anchors at.
        var p=(anchor.HasValue?endpoint:surface.Pointer??new Point(w/2d,h/2d))+move; p=new Point(Math.Clamp(p.X,0,w),Math.Clamp(p.Y,0,h));
        if(anchor.HasValue) { endpoint=p; Update(); } else { surface.Pointer=p; surface.InvalidateVisual(); }
        e.Handled=true;
    }
    private sealed class SelectionSurface(BitmapSource frame) : FrameworkElement
    {
        private const int Patch=11; private const double Lens=121;
        private BitmapSource? bgra;
        internal BitmapSource Frame=>frame;
        internal Rect Selection=Rect.Empty;
        internal Point? Pointer;
        internal Int32Rect? Hover;
        internal bool Adjusting;
        protected override void OnRender(DrawingContext dc)
        {
            var viewport=new Rect(0,0,ActualWidth,ActualHeight);
            dc.DrawImage(frame,viewport);
            var shown=Hover is { } h?new Rect(h.X,h.Y,h.Width,h.Height):Selection;
            var selected=shown.IsEmpty?Rect.Empty:new Rect(shown.X/frame.PixelWidth*ActualWidth,shown.Y/frame.PixelHeight*ActualHeight,shown.Width/frame.PixelWidth*ActualWidth,shown.Height/frame.PixelHeight*ActualHeight);
            var shade=new SolidColorBrush(Color.FromArgb(145,0,0,0));
            if(selected.IsEmpty) dc.DrawRectangle(shade,null,viewport);
            else
            {
                dc.DrawGeometry(shade,null,new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(viewport),new RectangleGeometry(selected)));
                dc.DrawRectangle(null,new Pen(Brushes.White,Hover is null?1:2),selected);
                if(Adjusting) foreach(var knob in EditorWindow.Handles(selected)) dc.DrawRectangle(Brushes.White,new Pen(Brushes.Black,1),new Rect(knob.X-4,knob.Y-4,8,8));
            }
            string label=Adjusting?$"{Selection.Width:0} × {Selection.Height:0} px · Enter or double-click captures · Drag inside to move, handles to resize · Esc cancels\nArrows move, Ctrl+arrows resize, Shift for 10 px · Ctrl+C copy · Ctrl+S save · Ctrl+E edit · Ctrl+P pin":Hover is { } w?$"{w.Width} × {w.Height} px · Click to capture this window · Drag for a region · Esc cancels\nCtrl+click copies, Shift+click edits":Selection.IsEmpty?"Click a window or drag a region · Enter or F captures the whole monitor · Esc cancels\nKeyboard: arrows move, Space starts, arrows adjust, Enter captures\nCtrl+C copy · Ctrl+S save · Ctrl+E edit · Ctrl+P pin · Ctrl+release copies, Shift+release edits":$"{Math.Ceiling(Selection.Width):0} × {Math.Ceiling(Selection.Height):0} px · Release or Enter to capture · Esc cancels\nCtrl+C copy · Ctrl+S save · Ctrl+E edit · Ctrl+P pin";
            var text=Text(label);
            var panel=new SolidColorBrush(Color.FromArgb(240,20,20,19));
            double x=Math.Max(12,(ActualWidth-text.Width)/2),y=24;
            // Keep the hint off the handles while they are in use, when there is room below.
            if(Adjusting && selected.Top<y+text.Height+16 && selected.Bottom<ActualHeight-text.Height-48) y=ActualHeight-text.Height-24;
            dc.DrawRoundedRectangle(panel,null,new Rect(x-12,y-8,text.Width+24,text.Height+16),8,8);
            dc.DrawText(text,new Point(x,y));
            if(Pointer is not { } p) return;
            int px=Math.Min((int)p.X,frame.PixelWidth-1),py=Math.Min((int)p.Y,frame.PixelHeight-1);
            // One-pixel CopyPixels per repaint keeps memory flat instead of caching a full 4K BGRA copy.
            var bgr=new byte[4]; new CroppedBitmap(bgra??=frame.Format==PixelFormats.Bgra32?frame:new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0),new Int32Rect(px,py,1,1)).CopyPixels(bgr,4,0);
            var info=Text($"{px}, {py} · {GeometryUtil.HexColor(Color.FromRgb(bgr[2],bgr[1],bgr[0]))}");
            var box=new Size(Math.Max(Lens,info.Width+16),Lens+info.Height+12);
            var at=GeometryUtil.LoupePlacement(new Point((px+.5)/frame.PixelWidth*ActualWidth,(py+.5)/frame.PixelHeight*ActualHeight),box,new Size(ActualWidth,ActualHeight),20);
            var lens=new Rect(at.X+(box.Width-Lens)/2,at.Y,Lens,Lens); double cell=Lens/Patch;
            dc.DrawRoundedRectangle(panel,null,new Rect(at,box),6,6);
            var src=GeometryUtil.LoupeSource(px,py,Patch,frame.PixelWidth,frame.PixelHeight);
            var zoom=new DrawingGroup(); RenderOptions.SetBitmapScalingMode(zoom,BitmapScalingMode.NearestNeighbor);
            using(var g=zoom.Open()) g.DrawImage(new CroppedBitmap(frame,src),new Rect(lens.X+(src.X-px+Patch/2)*cell,lens.Y+(src.Y-py+Patch/2)*cell,src.Width*cell,src.Height*cell));
            dc.DrawDrawing(zoom);
            var center=new Rect(lens.X+Patch/2*cell,lens.Y+Patch/2*cell,cell,cell);
            dc.DrawRectangle(null,new Pen(Brushes.Black,3),center); dc.DrawRectangle(null,new Pen(Brushes.White,1),center);
            dc.DrawRectangle(null,new Pen(Brushes.White,1),lens);
            dc.DrawText(info,new Point(at.X+(box.Width-info.Width)/2,lens.Bottom+6));
        }
        private FormattedText Text(string s) => new(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),14,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
