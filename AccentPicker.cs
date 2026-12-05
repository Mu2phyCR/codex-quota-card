using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using PixelRect=System.Drawing.Rectangle;

public partial class Tile {
    Window picker;
    Border pickerFrame;
    GlassBackdrop pickerBlur;
    AccentEditor colorEditor;

    void PlacePickerAtSettings(){
        var owner=new WindowInteropHelper(settings).Handle;
        var child=new WindowInteropHelper(picker).Handle;
        Bounds box;
        if(child==IntPtr.Zero || !GetWindowRect(owner,out box))return;
        var area=System.Windows.Forms.Screen.FromHandle(owner).WorkingArea;
        var scale=HwndSource.FromHwnd(owner).CompositionTarget.TransformToDevice;
        int gap=(int)Math.Ceiling(8*scale.M11);
        picker.Width=Math.Min(english?310:276,area.Width/scale.M11);picker.MaxHeight=area.Height/scale.M22;
        picker.UpdateLayout();picker.Measure(new Size(picker.Width,picker.MaxHeight));
        int w=(int)Math.Ceiling(picker.Width*scale.M11);
        int h=(int)Math.Ceiling(picker.DesiredSize.Height*scale.M22);
        int x=Math.Max(area.Left,Math.Min(area.Right-w,box.L)),y=Math.Max(area.Top,Math.Min(area.Bottom-h,box.T));
        var sides=new[]{new PixelRect(box.L-gap-w,y,w,h),new PixelRect(box.R+gap,y,w,h),
            new PixelRect(x,box.T-gap-h,w,h),new PixelRect(x,box.B+gap,w,h)};
        var other=PixelRect.Empty;
        Bounds db;
        if(detail!=null && GetWindowRect(new WindowInteropHelper(detail).Handle,out db))other=PixelRect.FromLTRB(db.L,db.T,db.R,db.B);
        var anchor=PixelRect.FromLTRB(box.L,box.T,box.R,box.B);
        PixelRect best=PixelRect.Empty;long smallestOverlap=long.MaxValue;
        foreach(var side in sides){
            var candidate=new PixelRect(Math.Max(area.Left,Math.Min(area.Right-w,side.X)),Math.Max(area.Top,Math.Min(area.Bottom-h,side.Y)),w,h);
            var a=PixelRect.Intersect(anchor,candidate);var b=PixelRect.Intersect(other,candidate);
            long overlap=2L*a.Width*a.Height+(long)b.Width*b.Height;
            if(overlap<smallestOverlap){smallestOverlap=overlap;best=candidate;}
            if(overlap==0)break;
        }
        Bounds current;
        if(GetWindowRect(child,out current) && (current.L!=best.X || current.T!=best.Y))
            SetWindowPos(child,IntPtr.Zero,best.X,best.Y,0,0,0x15);
    }

    void ChooseAccent(){
        if(settings==null)return;
        if(picker!=null){PlacePanels();picker.Activate();return;}
        picker=GlassWindow(T("编辑强调色"),english?310:276);picker.Owner=settings;AnchorPanel(picker);
        picker.Left=settings.Left;picker.Top=settings.Top;
        pickerFrame=Frame();picker.Content=pickerFrame;
        pickerBlur=new GlassBackdrop(picker,()=>new[]{pickerFrame},()=>PanelCorner,()=>prefs.WindowFrost??prefs.Frost);
        var body=new StackPanel{Margin=new Thickness(7)};
        Header(body,T("编辑强调色"),picker);
        colorEditor=new AccentEditor(accent,chosen=>{if(chosen!=accent)SetAccent(chosen);});
        colorEditor.PutDefaultFirst(DefaultAccent);
        body.Children.Add(colorEditor);
        pickerFrame.Child=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        picker.Closed+=delegate{picker=null;pickerFrame=null;pickerBlur=null;colorEditor=null;};
        picker.Show();PlacePanels();picker.Activate();
    }

    sealed class AccentEditor : StackPanel {
        readonly Action<Color> apply;
        readonly TextBox code;
        readonly Border sample;
        readonly ColorPad plane,hueBar;
        readonly UniformGrid presets=new UniformGrid{Columns=6};
        Color current;
        double hue,saturation,value;

        public AccentEditor(Color initial,Action<Color> commit){
            apply=commit;
            var summary=new DockPanel{Margin=new Thickness(2,6,2,8),LastChildFill=false};
            summary.Children.Add(LabelFor(T("当前颜色")));
            sample=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Margin=new Thickness(6,0,0,0)};
            sample.SetResourceReference(Border.BorderBrushProperty,"ControlEdge");summary.Children.Add(sample);
            code=new TextBox{Width=87,Height=27,MaxLength=7,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=T("输入 #RRGGBB，按回车应用")};
            AutomationProperties.SetName(code,T("十六进制色号"));
            code.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){CommitCode();code.SelectAll();e.Handled=true;}};
            code.LostKeyboardFocus+=delegate{CommitCode();};
            DockPanel.SetDock(code,Dock.Right);summary.Children.Add(code);
            var hexLabel=LabelFor(T("色号"));hexLabel.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(hexLabel,Dock.Right);summary.Children.Add(hexLabel);
            Children.Add(summary);
            Children.Add(LabelFor(T("基本颜色")));
            string[] colors={"254E78","3080F3","006D73","32AC74","89AF38","E8B942","E58439","E95762","CB61AC","8764D6","252A33","F4F6FA"};
            string[] names={T("深蓝"),T("蓝"),T("深青"),T("绿"),T("草绿"),T("金黄"),T("橙"),T("红"),T("粉"),T("紫"),T("炭黑"),T("瓷白")};
            for(int i=0;i<colors.Length;i++){
                Color tone=(Color)ColorConverter.ConvertFromString("#"+colors[i]);
                string name=names[i];
                var dot=new Border{Width=20,Height=20,CornerRadius=new CornerRadius(10),Background=new SolidColorBrush(tone),BorderThickness=new Thickness(1)};
                dot.SetResourceReference(Border.BorderBrushProperty,"ControlEdge");
                var btn=ButtonFor("",()=>{Display(tone);apply(tone);});
                btn.Content=dot;btn.Tag=tone;btn.Height=28;btn.Padding=new Thickness(1);btn.ToolTip=name+" · #"+colors[i];
                AutomationProperties.SetName(btn,name);presets.Children.Add(btn);
            }
            Children.Add(presets);
            var padLabel=LabelFor(T("选色板"));padLabel.Margin=new Thickness(0,7,0,5);Children.Add(padLabel);
            plane=new ColorPad(this,false){Height=108};
            hueBar=new ColorPad(this,true){Height=22,Margin=new Thickness(0,5,0,0)};
            Children.Add(plane);Children.Add(hueBar);Display(initial);
        }
        static TextBlock LabelFor(string text){return new TextBlock{Text=text,FontSize=12,VerticalAlignment=VerticalAlignment.Center};}
        public void PutDefaultFirst(Color color){
            var first=(Button)presets.Children[0];
            if((Color)first.Tag==color)return;
            for(int i=1;i<presets.Children.Count;i++){
                var candidate=(Button)presets.Children[i];
                if((Color)candidate.Tag!=color)continue;
                presets.Children.RemoveAt(i);presets.Children.RemoveAt(0);
                presets.Children.Insert(0,candidate);presets.Children.Insert(i,first);
                return;
            }
        }
        void CommitCode(){
            string text=code.Text.Trim();if(text.StartsWith("#"))text=text.Substring(1);
            int rgb;
            if(text.Length==6 && Int32.TryParse(text,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb)){
                var chosen=Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
                Display(chosen);apply(chosen);
            }else UpdatePreview();
        }
        public void Display(Color chosen){
            if(current!=chosen){
                double r=chosen.R/255.0,g=chosen.G/255.0,b=chosen.B/255.0;
                double top=Math.Max(r,Math.Max(g,b)),delta=top-Math.Min(r,Math.Min(g,b));
                value=top;saturation=top==0?0:delta/top;
                if(delta!=0){
                    double sector=top==r?(g-b)/delta:top==g?(b-r)/delta+2:(r-g)/delta+4;
                    hue=(sector+6)%6/6;
                }
                current=chosen;
            }
            UpdatePreview();
        }
        static Color Hsv(double h,double s,double v){
            double phase=(h%1)*6;
            double c=v*s,x=c*(1-Math.Abs(phase%2-1)),m=v-c;
            double r=0,g=0,b=0;
            switch((int)phase){
                case 0:r=c;g=x;break;case 1:r=x;g=c;break;case 2:g=c;b=x;break;
                case 3:g=x;b=c;break;case 4:r=x;b=c;break;case 5:r=c;b=x;break;
            }
            return Color.FromRgb((byte)Math.Round((r+m)*255),(byte)Math.Round((g+m)*255),(byte)Math.Round((b+m)*255));
        }
        void UpdatePreview(){
            sample.Background=new SolidColorBrush(current);
            code.Text=String.Format("#{0:X2}{1:X2}{2:X2}",current.R,current.G,current.B);
            foreach(Button btn in presets.Children){
                var dot=(Border)btn.Content;
                if((Color)btn.Tag==current){
                    var tone=(Color)btn.Tag;
                    dot.Child=new TextBlock{Text="✓",Effect=null,Foreground=.299*tone.R+.587*tone.G+.114*tone.B>155?Brushes.Black:Brushes.White,
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,FontSize=11};
                }else dot.Child=null;
            }
            plane.InvalidateVisual();hueBar.InvalidateVisual();
        }
        sealed class ColorPad : FrameworkElement {
            readonly AccentEditor editor;
            readonly bool hueOnly;
            readonly LinearGradientBrush spectrum=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            static readonly LinearGradientBrush WhiteFade=new LinearGradientBrush(Colors.White,Color.FromArgb(0,255,255,255),0);
            static readonly LinearGradientBrush BlackFade=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Colors.Black,90);
            static ColorPad(){WhiteFade.Freeze();BlackFade.Freeze();}
            public ColorPad(AccentEditor owner,bool hue){
                editor=owner;hueOnly=hue;Focusable=true;Cursor=Cursors.Cross;
                AutomationProperties.SetName(this,hue?T("色相"):T("饱和度和明度"));
                for(int i=0;i<=6;i++)spectrum.GradientStops.Add(new GradientStop(Hsv(i/6.0,1,1),i/6.0));
                spectrum.Freeze();
            }
            Rect Area(){return new Rect(4,hueOnly?5:3,Math.Max(1,ActualWidth-8),Math.Max(1,ActualHeight-(hueOnly?10:6)));}
            static double Clamp(double x){return Math.Max(0,Math.Min(1,x));}
            void Sample(Point point){
                Rect a=Area();double x=Clamp((point.X-a.X)/a.Width);
                if(hueOnly)editor.hue=x;else{editor.saturation=x;editor.value=1-Clamp((point.Y-a.Y)/a.Height);}
                editor.current=Hsv(editor.hue,editor.saturation,editor.value);editor.UpdatePreview();
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){Focus();CaptureMouse();Sample(e.GetPosition(this));e.Handled=true;}
            protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed)Sample(e.GetPosition(this));}
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
                if(!IsMouseCaptured)return;Sample(e.GetPosition(this));ReleaseMouseCapture();e.Handled=true;
            }
            protected override void OnLostMouseCapture(MouseEventArgs e){base.OnLostMouseCapture(e);editor.apply(editor.current);}
            protected override void OnKeyDown(KeyEventArgs e){
                Rect a=Area();double x=hueOnly?editor.hue:editor.saturation,y=1-editor.value;
                if(e.Key==Key.Left)x-=.01;else if(e.Key==Key.Right)x+=.01;
                else if(!hueOnly && e.Key==Key.Up)y-=.01;else if(!hueOnly && e.Key==Key.Down)y+=.01;else return;
                Sample(new Point(a.X+a.Width*x,a.Y+a.Height*y));editor.apply(editor.current);e.Handled=true;
            }
            protected override void OnRender(DrawingContext dc){
                Rect a=Area();var clip=new RectangleGeometry(a,5,5);dc.PushClip(clip);
                dc.DrawRectangle(hueOnly?(Brush)spectrum:new SolidColorBrush(Hsv(editor.hue,1,1)),null,a);
                if(!hueOnly){dc.DrawRectangle(WhiteFade,null,a);dc.DrawRectangle(BlackFade,null,a);}
                dc.Pop();
                var center=new Point(a.X+a.Width*(hueOnly?editor.hue:editor.saturation),a.Y+a.Height*(hueOnly?.5:1-editor.value));
                dc.DrawEllipse(null,new Pen(Brushes.Black,3),center,4,4);
                dc.DrawEllipse(null,new Pen(Brushes.White,1.5),center,4,4);
                if(IsKeyboardFocused)dc.DrawGeometry(null,new Pen((Brush)FindResource("Focus"),1),clip);
            }
        }
    }
}
