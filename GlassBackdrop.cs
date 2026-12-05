using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Numerics;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Forms=System.Windows.Forms;

// A transparent composition target sits immediately behind the WPF content.
// Each glass shape clips its own host-backdrop visual; no whole-HWND accent effect.
internal sealed class GlassBackdrop : Forms.Form {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int left,top,right,bottom; }
    [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopInterop {
        void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool topmost,[MarshalAs(UnmanagedType.Interface)]out DesktopWindowTarget target);
        void EnsureOnThread(uint id);
    }
    [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int size,thread,apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr controller);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd,int command);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
    [DllImport("gdi32")] static extern IntPtr CreatePolyPolygonRgn(System.Drawing.Point[] points,int[] counts,int polygons,int mode);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr handle);
    readonly Window window;
    readonly Func<IEnumerable<FrameworkElement>> shapes;
    readonly Func<double> radius;
    readonly Func<int> strength;
    readonly Func<Geometry> silhouette;
    string regionKey;
    bool shown;
    int currentStrength=-1;
    [ThreadStatic] static Compositor compositor;
    [ThreadStatic] static IntPtr queueController;
    DesktopWindowTarget compositionTarget;
    Windows.UI.Composition.ContainerVisual glassRoot;
    CompositionBackdropBrush backdrop;
    sealed class GlassShape : IDisposable {
        public SpriteVisual visual;
        public CompositionRoundedRectangleGeometry geometry;
        public CompositionGeometricClip clip;
        public void Dispose(){visual.Dispose();clip.Dispose();geometry.Dispose();}
    }
    readonly List<GlassShape> glassShapes=new List<GlassShape>();
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override void OnPaintBackground(Forms.PaintEventArgs e){}
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);regionKey=null;currentStrength=-1;shown=false;
        if(compositor==null){
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions{size=12,thread=2,apartment=2},out queueController));
            compositor=new Compositor();
        }
        int enabled=1;Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(Handle,17,ref enabled,4)); // DWMWA_USE_HOSTBACKDROPBRUSH
        ((DesktopInterop)(object)compositor).CreateDesktopWindowTarget(Handle,false,out compositionTarget);
        glassRoot=compositor.CreateContainerVisual();backdrop=compositor.CreateHostBackdropBrush();compositionTarget.Root=glassRoot;
    }
    protected override void OnHandleDestroyed(EventArgs e){
        foreach(var shape in glassShapes)shape.Dispose();glassShapes.Clear();
        if(glassRoot!=null){glassRoot.Dispose();glassRoot=null;}
        if(backdrop!=null){backdrop.Dispose();backdrop=null;}
        if(compositionTarget!=null){compositionTarget.Dispose();compositionTarget=null;}
        base.OnHandleDestroyed(e);
    }
    protected override Forms.CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle=(cp.ExStyle&~0x80000)|0x082000A0;return cp;}}
    void PutGlassShapes(Geometry geometry,Matrix parent,ref int index){
        var transform=geometry.Transform.Value;transform.Append(parent);
        var group=geometry as GeometryGroup;
        if(group!=null){foreach(var child in group.Children)PutGlassShapes(child,transform,ref index);return;}
        var rectangle=geometry as RectangleGeometry;var ellipse=geometry as EllipseGeometry;
        if(rectangle==null&&ellipse==null)throw new InvalidOperationException("Unsupported glass silhouette");
        var bounds=rectangle!=null?rectangle.Rect:new System.Windows.Rect(ellipse.Center.X-ellipse.RadiusX,ellipse.Center.Y-ellipse.RadiusY,ellipse.RadiusX*2,ellipse.RadiusY*2);
        bounds=System.Windows.Rect.Transform(bounds,transform);
        double rx=(rectangle!=null?rectangle.RadiusX:ellipse.RadiusX)*Math.Abs(transform.M11);
        double ry=(rectangle!=null?rectangle.RadiusY:ellipse.RadiusY)*Math.Abs(transform.M22);
        // Leave the antialiased WPF rim visible; backdrop pixels never extend outside it.
        bounds.Inflate(-.75,-.75);if(bounds.IsEmpty||bounds.Width<=0||bounds.Height<=0)return;
        if(index==glassShapes.Count){
            var added=new GlassShape{visual=compositor.CreateSpriteVisual(),geometry=compositor.CreateRoundedRectangleGeometry()};
            added.clip=compositor.CreateGeometricClip(added.geometry);added.visual.Clip=added.clip;added.visual.Brush=backdrop;
            glassShapes.Add(added);glassRoot.Children.InsertAtTop(added.visual);
        }
        var shape=glassShapes[index++];var size=new Vector2((float)bounds.Width,(float)bounds.Height);
        shape.geometry.Size=size;shape.geometry.CornerRadius=new Vector2((float)Math.Max(0,Math.Min(rx-.75,bounds.Width/2)),(float)Math.Max(0,Math.Min(ry-.75,bounds.Height/2)));
        shape.visual.Size=size;shape.visual.Offset=new Vector3((float)bounds.X,(float)bounds.Y,0);
    }
    void SyncGlassVisuals(Geometry outline,Matrix scale){
        int count=0;PutGlassShapes(outline,scale,ref count);
        while(glassShapes.Count>count){var last=glassShapes[glassShapes.Count-1];glassRoot.Children.Remove(last.visual);last.Dispose();glassShapes.RemoveAt(glassShapes.Count-1);}
    }
    public GlassBackdrop(Window target,Func<IEnumerable<FrameworkElement>> items,Func<double> corners,Func<int> amount,Func<Geometry> outline=null){
        window=target; shapes=items;radius=corners;strength=amount;silhouette=outline;
        ShowInTaskbar=false;FormBorderStyle=Forms.FormBorderStyle.None;
        BackColor=System.Drawing.Color.Black;
        target.LayoutUpdated+=OnLayout;
        target.LocationChanged+=OnLayout;
        target.Activated+=OnLayout;
        target.IsVisibleChanged+=delegate{Sync();};
        target.Closed+=delegate{target.LayoutUpdated-=OnLayout;target.LocationChanged-=OnLayout;target.Activated-=OnLayout;Dispose();};
    }
    void OnLayout(object sender,EventArgs args){Sync();}
    public void Sync(){
        if(IsDisposed)return;
        int amount=strength();
        var src=PresentationSource.FromVisual(window) as HwndSource;
        if(src==null || !window.IsVisible || window.WindowState==System.Windows.WindowState.Minimized || window.Opacity<.01 || amount<=0){
            if(shown){ShowWindow(Handle,0);shown=false;}return;
        }
        Rect pos;if(!GetWindowRect(src.Handle,out pos))return;
        var scale=src.CompositionTarget.TransformToDevice;
        var shapeOutlines=new GeometryGroup{FillRule=FillRule.Nonzero};
        foreach(var item in shapes()){
            if(item==null || !item.IsVisible || item.ActualWidth<=0 || item.ActualHeight<=0)continue;
            var origin=item.TranslatePoint(new Point(),window);
            var border=item as System.Windows.Controls.Border;
            double corner=border==null?radius():border.CornerRadius.TopLeft+border.BorderThickness.Left/2;
            shapeOutlines.Children.Add(new RectangleGeometry(new System.Windows.Rect(origin.X,origin.Y,item.ActualWidth,item.ActualHeight),corner,corner));
        }
        if(shapeOutlines.Children.Count==0){if(shown){ShowWindow(Handle,0);shown=false;}return;}
        var outline=silhouette==null?shapeOutlines:silhouette();
        // A custom silhouette must be ready before showing any blur. Never substitute its bounding box.
        if(silhouette!=null&&outline==null){if(shown){ShowWindow(Handle,0);shown=false;}return;}
        // GeometryGroup/RectangleGeometry.ToString can return only a type name. A flattened path
        // provides an actual coordinate key, so every animation frame gets its own native mask.
        // Keep native integer-pixel blur safely inside the antialiased WPF edge on every surface.
        var edgeBand=outline.GetWidenedPathGeometry(new Pen(Brushes.Black,1.5/Math.Min(scale.M11,scale.M22)));
        var contour=Geometry.Combine(outline,edgeBand,GeometryCombineMode.Exclude,null).GetFlattenedPathGeometry(.20,ToleranceType.Absolute);
        string key=scale.M11+":"+scale.M22+":"+contour.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(amount!=currentStrength){
            var nativeHandle=Handle; // Creates the composition target before setting visual opacity.
            glassRoot.Opacity=Math.Max(0,Math.Min(1,amount/100f));
            currentStrength=amount;
        }
        if(key!=regionKey){
            SyncGlassVisuals(outline,scale);
            IntPtr region=IntPtr.Zero;
            {
                var points=new List<System.Drawing.Point>();var counts=new List<int>();
                foreach(var figure in contour.Figures){
                    int start=points.Count;
                    points.Add(new System.Drawing.Point((int)Math.Round(figure.StartPoint.X*scale.M11),(int)Math.Round(figure.StartPoint.Y*scale.M22)));
                    foreach(var segment in figure.Segments){
                        var line=segment as PolyLineSegment;
                        if(line!=null)foreach(var p in line.Points)points.Add(new System.Drawing.Point((int)Math.Round(p.X*scale.M11),(int)Math.Round(p.Y*scale.M22)));
                        var single=segment as LineSegment;
                        if(single!=null)points.Add(new System.Drawing.Point((int)Math.Round(single.Point.X*scale.M11),(int)Math.Round(single.Point.Y*scale.M22)));
                    }
                    counts.Add(points.Count-start);
                }
                if(counts.Count>0)region=CreatePolyPolygonRgn(points.ToArray(),counts.ToArray(),counts.Count,2);
            }
            if(region==IntPtr.Zero){ShowWindow(Handle,0);shown=false;return;}
            if(SetWindowRgn(Handle,region,true)==0){DeleteObject(region);ShowWindow(Handle,0);shown=false;return;}
            regionKey=key;
        }
        Rect current;
        if(shown && GetWindow(Handle,3)==src.Handle && GetWindowRect(Handle,out current) && current.left==pos.left && current.top==pos.top && current.right==pos.right && current.bottom==pos.bottom)return;
        SetWindowPos(Handle,src.Handle,pos.left,pos.top,pos.right-pos.left,pos.bottom-pos.top,0x50);
        shown=true;
    }
}
