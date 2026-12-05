using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Diagnostics;
using System.Windows.Automation;
using Forms=System.Windows.Forms;
using PixelPoint=System.Drawing.Point;

public partial class Tile {
    readonly Border capsule=new Border();
    readonly WrapPanel floatItems=new WrapPanel();
    readonly ScrollViewer floatScroll=new ScrollViewer();
    readonly Grid floatStage=new Grid{ClipToBounds=true};
    readonly DockPanel railLayout=new DockPanel();
    readonly Border dockHint=new Border{IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    readonly Button returnArrow=new Button{Visibility=Visibility.Collapsed,Cursor=Cursors.Hand,Padding=new Thickness(1),ToolTip=T("展开浮窗")};
    readonly Border oldFace=new Border{Visibility=Visibility.Collapsed,IsHitTestVisible=false};
    readonly Canvas transitionLayer=new Canvas{IsHitTestVisible=false};
    readonly System.Windows.Shapes.Path floatSkin=new System.Windows.Shapes.Path{IsHitTestVisible=false};
    readonly System.Windows.Shapes.Path bubbleSkin=new System.Windows.Shapes.Path{IsHitTestVisible=false};
    readonly Canvas skinLayer=new Canvas{IsHitTestVisible=false};
    readonly Stopwatch hintClock=new Stopwatch();
    double hintAmount,hintFrom,hintTo;
    string hintEdge;
    readonly Stopwatch dockClock=new Stopwatch();
    bool openingPreview,floatRenderPending,floatLabelsHidden;
    Size foldFrom,foldTo;
    double foldRadiusFrom,foldRadiusTo,foldDuration;
    double foldMix;
    struct FloatBubble { public string Edge;public double Amount,Space,Inset; }
    FloatBubble foldBubbleFrom,foldBubbleTo;
    PixelPoint foldPositionFrom,foldPositionTo;
    Point oldContentOrigin;
    Size oldContentSize;
    readonly DropShadowEffect arrowGlow=new DropShadowEffect{ShadowDepth=0,BlurRadius=12,Opacity=0};
    string dockCandidate;
    const int ReleaseInset=12;
    Window floatWindow;
    GlassBackdrop floatBlur;
    bool panelsAtFloat,closingTile;
    readonly DispatcherTimer foldTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};
    PixelPoint pressPoint,dragOrigin,lastPointer,trackedDragPointer;
    bool pressing,dragging,hoverExpanded,suppressHover;
    bool Folded {get{return !String.IsNullOrEmpty(prefs.DockEdge);}}
    static bool SideEdge(string edge){return edge=="left"||edge=="right";}

    void InitializeFloat(){
        floatWindow=new Window{Title=T("Codex 额度浮窗"),WindowStyle=WindowStyle.None,AllowsTransparency=true,
            Background=Brushes.Transparent,ShowInTaskbar=false,Topmost=true,ShowActivated=false,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.Manual,FontFamily=FontFamily,SizeToContent=SizeToContent.WidthAndHeight,Content=capsule};
        floatBlur=new GlassBackdrop(floatWindow,()=>new[]{capsule},()=>capsule.CornerRadius.TopLeft,()=>prefs.FloatFrost??prefs.Frost,FloatBlurOutline);
        floatWindow.Resources.MergedDictionaries.Add(ThemeResource("PanelTheme.xaml"));ColorWindow(floatWindow);
        floatWindow.SourceInitialized+=delegate{WatchOverlayWindow(floatWindow);};
        floatWindow.UseLayoutRounding=true;floatWindow.SnapsToDevicePixels=true;
        capsule.Child=floatStage;floatStage.Children.Add(skinLayer);skinLayer.Children.Add(floatSkin);skinLayer.Children.Add(bubbleSkin);floatStage.Children.Add(railLayout);floatStage.Children.Add(dockHint);floatStage.Children.Add(transitionLayer);
        transitionLayer.Children.Add(oldFace);
        railLayout.Children.Add(returnArrow);railLayout.Children.Add(floatScroll);floatScroll.Content=floatItems;
        // This control keeps button semantics, but deliberately has no button face or pressed style.
        var arrowFace=new FrameworkElementFactory(typeof(Border));
        arrowFace.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        var arrowContent=new FrameworkElementFactory(typeof(ContentPresenter));
        arrowContent.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        arrowContent.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        arrowFace.AppendChild(arrowContent);
        returnArrow.Template=new ControlTemplate(typeof(Button)){VisualTree=arrowFace};
        returnArrow.FocusVisualStyle=null;returnArrow.BorderThickness=new Thickness(0);
        returnArrow.MouseEnter+=delegate{foldTimer.Stop();GlowArrow(true);};
        returnArrow.MouseLeave+=delegate{GlowArrow(false);};
        returnArrow.GotKeyboardFocus+=delegate{GlowArrow(true);};
        returnArrow.LostKeyboardFocus+=delegate{GlowArrow(returnArrow.IsMouseOver);};
        AutomationProperties.SetName(returnArrow,T("展开浮窗"));
        returnArrow.ToolTip=T("展开浮窗");
        returnArrow.Click+=delegate{if(!dockClock.IsRunning){UndockFloat();Save();}};
        floatScroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        floatScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        floatWindow.PreviewMouseLeftButtonDown+=FloatPress;
        floatWindow.PreviewMouseLeftButtonUp+=FloatRelease;
        floatWindow.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;panelsAtFloat=true;OpenTileMenu();};
        floatWindow.MouseMove+=FloatMove;
        floatWindow.MouseEnter+=delegate{if(prefs.Floating&&!pressing&&Folded&&(!suppressHover||Forms.Cursor.Position!=lastPointer))ExpandFloat();};
        floatWindow.MouseLeave+=delegate{if(Forms.Cursor.Position!=lastPointer)suppressHover=false;if(prefs.Floating&&hoverExpanded&&!pressing)foldTimer.Start();};
        foldTimer.Tick+=delegate{
            foldTimer.Stop();
            if(menuOpen&&prefs.Floating&&hoverExpanded){foldTimer.Start();return;}
            if(!pressing&&!floatWindow.IsMouseOver&&prefs.Floating&&hoverExpanded){
                CollapseFloat();
            }
        };
        floatWindow.LostMouseCapture+=delegate{if(pressing){pressing=false;SetDockHint(null);if(dragging){dragging=false;Save();}}};
        floatWindow.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(closingTile)return;
            e.Cancel=true;Dispatcher.BeginInvoke(new Action(()=>{if(!closingTile)SetFloating(false);}));
        };
        Closed+=delegate{closingTile=true;foldTimer.Stop();ClearDockHint();FinishFold();floatWindow.Close();};
    }
    void SetFloating(bool enabled){
        prefs.Floating=enabled;Save();
        if(enabled)ShowFloat();
        else{
            foldTimer.Stop();FinishFold();ClearDockHint();hoverExpanded=false;panelsAtFloat=false;
            if(floatWindow.IsMouseCaptured)floatWindow.ReleaseMouseCapture();
            floatWindow.Hide();PlacePanels();
        }
    }
    void ShowFloat(){
        RenderFloat();
        if(!floatWindow.IsVisible)floatWindow.Show();
        PositionFloat();
    }

    UIElement FloatStyleControl(){
        var row=new DockPanel{Margin=new Thickness(2,3,2,3)};
        row.Children.Add(new TextBlock{Text=T("浮窗样式"),Width=english?110:66,VerticalAlignment=VerticalAlignment.Center});
        var choices=new StackPanel{Orientation=Orientation.Horizontal};
        string liquidHint=T("水位高度表示剩余额度"),ringHint=T("强调色表示剩余额度");
        var hint=new TextBlock{Text=prefs.RingStyle?ringHint:liquidHint,Margin=new Thickness(8,0,0,0),
            FontSize=12,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        foreach(bool ring in new[]{false,true}){
            var button=new RadioButton{Content=new TextBlock{Text=ring?T("简洁"):T("液体")},GroupName="FloatStyle",Width=56,Height=25,
                HorizontalContentAlignment=HorizontalAlignment.Center,IsChecked=prefs.RingStyle==ring};
            AutomationProperties.SetName(button,ring?T("简洁"):T("液体"));
            button.SetResourceReference(StyleProperty,"ThemeSegment");
            button.Click+=delegate{prefs.RingStyle=ring;hint.Text=ring?ringHint:liquidHint;if(prefs.Floating)RenderFloat();Save();};
            choices.Children.Add(button);
        }
        row.Children.Add(choices);row.Children.Add(hint);return row;
    }

    Forms.Screen FloatMonitor(){
        return Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==prefs.FloatScreen)??Forms.Screen.PrimaryScreen;
    }
    void RenderFloat(){
        if(dockClock.IsRunning){floatRenderPending=true;return;}
        bool folded=Folded;
        bool side=SideEdge(prefs.DockEdge),preview=folded&&hoverExpanded;
        capsule.LayoutTransform=new ScaleTransform(FloatScale,FloatScale);
        var glass=lightTheme?Color.FromRgb(245,250,255):Color.FromRgb(18,27,40);
        var top=Mix(glass,accent,lightTheme?.035:.09);var bottom=Mix(glass,accent,lightTheme?.08:.045);
        top.A=bottom.A=(byte)Math.Max(1,Math.Round(255*(prefs.FloatTint??prefs.Tint)/100.0));
        capsule.Background=null;floatSkin.Fill=new LinearGradientBrush(top,bottom,90);
        var rim=lightTheme?Color.FromArgb(100,105,125,144):Color.FromArgb(78,210,230,246);
        floatSkin.Stroke=new LinearGradientBrush(lightTheme?Color.FromArgb(200,255,255,255):Color.FromArgb(120,221,238,255),rim,90);
        floatSkin.StrokeThickness=prefs.ShowBorder?.75:0;capsule.BorderThickness=new Thickness(0);
        bubbleSkin.Fill=floatSkin.Fill;bubbleSkin.Stroke=floatSkin.Stroke;bubbleSkin.StrokeThickness=floatSkin.StrokeThickness;
        capsule.Padding=new Thickness(0);
        capsule.CornerRadius=new CornerRadius(FloatCorner());
        railLayout.Margin=folded?new Thickness(3):FreeFloatMargin();
        floatItems.Orientation=folded&&side?Orientation.Vertical:Orientation.Horizontal;
        floatScroll.Margin=new Thickness(0);
        returnArrow.Visibility=preview?Visibility.Visible:Visibility.Collapsed;
        if(preview){
            DockPanel.SetDock(returnArrow,prefs.DockEdge=="left"?Dock.Right:prefs.DockEdge=="right"?Dock.Left:prefs.DockEdge=="top"?Dock.Bottom:Dock.Top);
            returnArrow.Width=24;returnArrow.Height=24;
            returnArrow.Margin=prefs.DockEdge=="left"?new Thickness(9,0,0,0):prefs.DockEdge=="right"?new Thickness(0,0,9,0):
                prefs.DockEdge=="top"?new Thickness(0,9,0,0):new Thickness(0,0,0,9);
            returnArrow.HorizontalAlignment=HorizontalAlignment.Center;returnArrow.VerticalAlignment=VerticalAlignment.Center;
            var glyph=EdgeChevron(prefs.DockEdge,true);glyph.Effect=arrowGlow;returnArrow.Content=glyph;
            arrowGlow.Color=Mix(accent,lightTheme?Colors.Black:Colors.White,lightTheme?.22:.42);GlowArrow(returnArrow.IsMouseOver||returnArrow.IsKeyboardFocused);
        }
        var matrix=PresentationSource.FromVisual(floatWindow);
        var scale=matrix==null?Matrix.Identity:matrix.CompositionTarget.TransformToDevice;
        var area=FloatMonitor().Bounds;
        floatScroll.MaxWidth=Math.Max(64,area.Width/scale.M11/FloatScale-36);
        floatScroll.MaxHeight=Math.Max(60,area.Height/scale.M22/FloatScale-36);
        floatItems.Children.Clear();
        double font=prefs.FloatSize??13,ballSize=50;
        double previewWidth=FloatMeter.PreviewWidth(!side,VisualTreeHelper.GetDpi(floatWindow).PixelsPerDip,font);
        int barHeight=(int)Math.Max(12,Math.Min(36,floatScroll.MaxHeight/Math.Max(1,prefs.Accounts.Count)-6));
        double barWidth=Math.Max(24,Math.Min(preview?previewWidth:44,floatScroll.MaxWidth/Math.Max(1,prefs.Accounts.Count)-8));
        foreach(var account in prefs.Accounts){
            var current=Current(account);
            var bucket=current==null||current.windows==null?null:current.windows.FirstOrDefault();
            var value=bucket==null?null:bucket.remaining;
            var meter=new FloatMeter(value,accent,lightTheme,prefs.RingStyle,folded){
                Width=folded?(side?(preview?previewWidth:3.5):barWidth):ballSize,Height=folded?(side?barHeight:(preview?Math.Max(26,font+13):3.5)):ballSize,
                HorizontalRail=folded&&!side,ShowRailPercent=preview,HideLabel=floatLabelsHidden,LabelFontSize=font,
                Margin=folded?(side?new Thickness(1,3,1,3):new Thickness(preview?2:4,1,preview?2:4,1)):new Thickness(3,0,3,0),
                ToolTip=folded?null:account.Label+" · "+Percent(value)};
            AutomationProperties.SetName(meter,account.Label+" "+Percent(value));
            floatItems.Children.Add(meter);
        }
        if(prefs.Accounts.Count==0){
            var empty=new TextBlock{Text="+",FontSize=folded?14:24,Width=folded?10:40,TextAlignment=TextAlignment.Center,
                Foreground=new SolidColorBrush(lightTheme?Colors.Black:Colors.White),Opacity=floatLabelsHidden?0:1,ToolTip=T("添加账号")};
            floatItems.Children.Add(empty);
        }
        UpdateFloatClip();
    }
    void GlowArrow(bool on){
        arrowGlow.BeginAnimation(DropShadowEffect.OpacityProperty,new DoubleAnimation(on?.85:0,TimeSpan.FromMilliseconds(on?130:190)));
    }
    double FloatCorner(){return Math.Min(prefs.FloatRadius??32,Folded?(hoverExpanded?12:6):40);}
    double FloatScale {get{return (prefs.FloatScale??100)/100.0;}}
    Geometry FloatBlurOutline(){
        if(capsule.Clip==null)return null;
        var outline=capsule.Clip.Clone();outline.Transform=new ScaleTransform(FloatScale,FloatScale);return outline;
    }
    void HideFloatLabels(bool hide){
        floatLabelsHidden=hide;
        foreach(UIElement item in floatItems.Children){
            var meter=item as FloatMeter;if(meter!=null)meter.HideLabel=hide;
            var text=item as TextBlock;if(text!=null)text.Opacity=hide?0:1;
        }
    }
    Thickness FreeFloatMargin(){
        double extra=35*hintAmount;
        return new Thickness(7+(hintEdge=="left"?extra:0),5+(hintEdge=="top"?extra:0),7+(hintEdge=="right"?extra:0),5+(hintEdge=="bottom"?extra:0));
    }
    FloatBubble CurrentFloatBubble(){
        if(Folded&&hoverExpanded)return new FloatBubble{Edge=prefs.DockEdge=="left"?"right":prefs.DockEdge=="right"?"left":prefs.DockEdge=="top"?"bottom":"top",Amount=1,Space=33,Inset=3};
        if(!Folded&&hintAmount>0)return new FloatBubble{Edge=hintEdge,Amount=hintAmount,Space=35,Inset=5};
        return new FloatBubble();
    }
    void UpdateFloatClip(){
        double w=capsule.ActualWidth,h=capsule.ActualHeight;
        if(w<=1||h<=1)return;
        var bubble=CurrentFloatBubble();
        string bubbleEdge=bubble.Edge;double amount=bubble.Amount,extension=bubble.Space*amount,inset=bubble.Inset*amount;
        if(dockClock.IsRunning){
            bubbleEdge=foldBubbleTo.Edge??foldBubbleFrom.Edge;
            amount=foldBubbleFrom.Amount+(foldBubbleTo.Amount-foldBubbleFrom.Amount)*foldMix;
            extension=foldBubbleFrom.Space*foldBubbleFrom.Amount*(1-foldMix)+foldBubbleTo.Space*foldBubbleTo.Amount*foldMix;
            inset=foldBubbleFrom.Inset*foldBubbleFrom.Amount*(1-foldMix)+foldBubbleTo.Inset*foldBubbleTo.Amount*foldMix;
        }
        double diameter=24*amount;
        // While folding, the skin follows the shell rather than exposing a rectangular host.
        var body=new Rect(.5,.5,w-1,h-1);
        if(bubbleEdge=="left"){body.X+=extension;body.Width=Math.Max(1,body.Width-extension);}
        if(bubbleEdge=="right")body.Width=Math.Max(1,body.Width-extension);
        if(bubbleEdge=="top"){body.Y+=extension;body.Height=Math.Max(1,body.Height-extension);}
        if(bubbleEdge=="bottom")body.Height=Math.Max(1,body.Height-extension);
        double radius=Math.Min(capsule.CornerRadius.TopLeft,Math.Min(body.Width,body.Height)/2);
        Geometry skin=new RectangleGeometry(body,radius,radius);
        floatSkin.Data=skin;bubbleSkin.Data=null;bubbleSkin.Opacity=amount;
        if(bubbleEdge!=null&&amount>.001){
            double r=diameter/2;
            double cx=bubbleEdge=="left"?r+inset:bubbleEdge=="right"?w-r-inset:w/2;
            double cy=bubbleEdge=="top"?r+inset:bubbleEdge=="bottom"?h-r-inset:h/2;
            // A separate circular control, with a six-DIP clear gap from the unchanged body.
            bubbleSkin.Data=new EllipseGeometry(new Point(cx,cy),r,r);
            var outlines=new GeometryGroup{FillRule=FillRule.Nonzero};outlines.Children.Add(skin);outlines.Children.Add(bubbleSkin.Data);skin=outlines;
        }
        capsule.Clip=skin;
    }
    PixelPoint FloatTargetPosition(Size size){
        var area=FloatMonitor().Bounds;var scale=VisualTreeHelper.GetDpi(floatWindow);
        int w=(int)Math.Ceiling(size.Width*scale.DpiScaleX),h=(int)Math.Ceiling(size.Height*scale.DpiScaleY);
        int x=prefs.FloatX??area.Right-w-64,y=prefs.FloatY??area.Bottom-h-72;
        if(prefs.DockEdge=="left")x=area.Left;if(prefs.DockEdge=="right")x=area.Right-w;
        if(prefs.DockEdge=="top")y=area.Top;if(prefs.DockEdge=="bottom")y=area.Bottom-h;
        return new PixelPoint(Math.Max(area.Left,Math.Min(area.Right-w,x)),Math.Max(area.Top,Math.Min(area.Bottom-h,y)));
    }
    void PositionFloat(){
        if(!floatWindow.IsVisible)return;
        var handle=new WindowInteropHelper(floatWindow).Handle;
        if(handle==IntPtr.Zero)return;
        var source=PresentationSource.FromVisual(floatWindow);if(source==null)return;
        capsule.UpdateLayout();capsule.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        UpdateFloatClip();
        var position=FloatTargetPosition(capsule.DesiredSize);int x=position.X,y=position.Y;
        if(dockClock.IsRunning){x=(int)Math.Round(foldPositionFrom.X+(foldPositionTo.X-foldPositionFrom.X)*foldMix);y=(int)Math.Round(foldPositionFrom.Y+(foldPositionTo.Y-foldPositionFrom.Y)*foldMix);}
        Bounds before;
        if(!GetWindowRect(handle,out before)||before.L!=x||before.T!=y)SetWindowPos(handle,IntPtr.Zero,x,y,0,0,0x15);
        floatBlur.Sync();if(panelsAtFloat)PlacePanels();
    }
    void ExpandFloat(){
        if(!Folded||hoverExpanded||dockClock.IsRunning||!floatWindow.IsVisible)return;
        var before=CaptureFloat();
        suppressHover=false;hoverExpanded=true;foldTimer.Stop();RenderFloat();
        BeginTransition(before,true,.36);
    }
    void CollapseFloat(){
        if(!Folded||!hoverExpanded||pressing)return;
        if(dockClock.IsRunning){foldTimer.Start();return;}
        foldTimer.Stop();var before=CaptureFloat();hoverExpanded=false;RenderFloat();BeginTransition(before,false,.36);
    }
    void FloatPress(object sender,MouseButtonEventArgs e){
        if(!prefs.Floating||returnArrow.IsMouseOver)return;
        if(dockClock.IsRunning){if(!openingPreview)return;FinishFold();PositionFloat();}
        Bounds rect;if(!GetWindowRect(new WindowInteropHelper(floatWindow).Handle,out rect))return;
        pressPoint=Forms.Cursor.Position;trackedDragPointer=pressPoint;dragOrigin=new PixelPoint(rect.L,rect.T);
        pressing=true;dragging=false;floatWindow.CaptureMouse();e.Handled=true;
    }
    void FloatMove(object sender,MouseEventArgs e){
        if(!prefs.Floating||dockClock.IsRunning)return;
        var pointer=Forms.Cursor.Position;
        if(!pressing){
            if(Folded&&(!suppressHover||pointer!=lastPointer))ExpandFloat();
            else if(hoverExpanded)foldTimer.Stop();
            return;
        }
        int dx=pointer.X-pressPoint.X,dy=pointer.Y-pressPoint.Y;
        var threshold=Forms.SystemInformation.DragSize;
        if(!dragging&&Math.Abs(dx)<threshold.Width/2&&Math.Abs(dy)<threshold.Height/2)return;
        dragging=true;
        trackedDragPointer=pointer;
        if(Folded){
            string edge=prefs.DockEdge;
            int inward=edge=="left"?dx:edge=="right"?-dx:edge=="top"?dy:-dy;
            if(inward>=InsetPixels(edge)){
                UndockFloat();pressPoint=pointer;dragOrigin=new PixelPoint(prefs.FloatX.Value,prefs.FloatY.Value);
            }else{
                if(SideEdge(edge))prefs.FloatY=dragOrigin.Y+dy;else prefs.FloatX=dragOrigin.X+dx;
                PositionFloat();
            }
        }else MoveFreeFloat(pointer,new PixelPoint(dragOrigin.X+dx,dragOrigin.Y+dy));
    }
    int InsetPixels(string edge){
        var scale=VisualTreeHelper.GetDpi(floatWindow);
        return (int)Math.Ceiling(ReleaseInset*(SideEdge(edge)?scale.DpiScaleX:scale.DpiScaleY));
    }
    void MoveFreeFloat(PixelPoint pointer,PixelPoint proposed){
        var screen=Forms.Screen.FromPoint(pointer);var area=screen.Bounds;
        var hwnd=new WindowInteropHelper(floatWindow).Handle;Bounds box;
        if(!GetWindowRect(hwnd,out box))return;
        int maxX=Math.Max(area.Left,area.Right-(box.R-box.L)),maxY=Math.Max(area.Top,area.Bottom-(box.B-box.T));
        int x=Math.Max(area.Left,Math.Min(maxX,proposed.X)),y=Math.Max(area.Top,Math.Min(maxY,proposed.Y));
        prefs.FloatScreen=screen.DeviceName;prefs.FloatX=x;prefs.FloatY=y;
        SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x15);
        string horizontal=x==area.Left?"left":x==maxX?"right":null;
        string vertical=y==area.Top?"top":y==maxY?"bottom":null;
        SetDockHint(vertical!=null&&vertical==dockCandidate?vertical:horizontal??vertical);
    }
    FrameworkElement EdgeChevron(string edge,bool inward){
        double angle=edge=="right"?0:edge=="bottom"?90:edge=="left"?180:270;
        var path=new System.Windows.Shapes.Path{Data=Geometry.Parse("M2,1 L7,6 L2,11"),Stroke=new SolidColorBrush(lightTheme?Color.FromRgb(26,45,62):Color.FromRgb(239,248,255)),
            StrokeThickness=2.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            LayoutTransform=new RotateTransform(angle+(inward?180:0))};
        return path;
    }
    void SetDockHint(string edge){
        if(edge==dockCandidate)return;
        HideFloatLabels(true);
        dockCandidate=edge;hintFrom=hintAmount;hintTo=edge==null?0:1;
        if(edge!=null){
            hintEdge=edge;dockHint.Child=EdgeChevron(edge,false);dockHint.Width=24;dockHint.Height=24;
            dockHint.Background=null;dockHint.Padding=new Thickness(0);dockHint.Margin=new Thickness(5);
            dockHint.Child.Effect=new DropShadowEffect{Color=accent,BlurRadius=8,ShadowDepth=0,Opacity=.55};
            dockHint.HorizontalAlignment=edge=="left"?HorizontalAlignment.Left:edge=="right"?HorizontalAlignment.Right:HorizontalAlignment.Center;
            dockHint.VerticalAlignment=edge=="top"?VerticalAlignment.Top:edge=="bottom"?VerticalAlignment.Bottom:VerticalAlignment.Center;
        }
        dockHint.Visibility=edge==null?Visibility.Collapsed:Visibility.Visible;
        dockHint.Opacity=Math.Max(0,(hintAmount-.45)/.55);
        CompositionTarget.Rendering-=HintFrame;hintClock.Restart();CompositionTarget.Rendering+=HintFrame;
    }
    void HintFrame(object sender,EventArgs e){
        // HWND resizing can coalesce a native mouse-move. Follow the held pointer during the morph too.
        if(pressing&&dragging&&Forms.Cursor.Position!=trackedDragPointer)FloatMove(null,null);
        double t=Math.Min(1,hintClock.Elapsed.TotalSeconds/.20),ease=1-Math.Pow(1-t,3);
        hintAmount=hintFrom+(hintTo-hintFrom)*ease;
        dockHint.Opacity=Math.Max(0,(hintAmount-.45)/.55);
        railLayout.Margin=FreeFloatMargin();PositionFloat();
        if(t>=1){CompositionTarget.Rendering-=HintFrame;hintClock.Reset();if(hintAmount==0)hintEdge=null;if(!dockClock.IsRunning)HideFloatLabels(false);}
    }
    void ClearDockHint(){
        CompositionTarget.Rendering-=HintFrame;hintClock.Reset();hintAmount=hintFrom=hintTo=0;hintEdge=dockCandidate=null;
        dockHint.Visibility=Visibility.Collapsed;
        if(!dockClock.IsRunning)HideFloatLabels(false);
    }
    void StartDock(PixelPoint pointer){
        if(dockCandidate==null||dockHint.Visibility!=Visibility.Visible)return;
        string edge=dockCandidate;ClearDockHint();railLayout.Margin=FreeFloatMargin();
        var before=CaptureFloat();
        lastPointer=pointer;suppressHover=true;hoverExpanded=false;prefs.DockEdge=edge;Save();RenderFloat();
        BeginTransition(before,false,.52);
    }
    BitmapSource CaptureFloat(){
        // Capture the complete old content; it fades out before the shell begins to move.
        HideFloatLabels(false);
        floatWindow.UpdateLayout();foldFrom=capsule.RenderSize;foldRadiusFrom=capsule.CornerRadius.TopLeft;foldBubbleFrom=CurrentFloatBubble();
        Bounds bounds;if(!GetWindowRect(new WindowInteropHelper(floatWindow).Handle,out bounds))return null;
        foldPositionFrom=new PixelPoint(bounds.L,bounds.T);
        if(foldFrom.Width<=0||foldFrom.Height<=0)return null;
        oldContentSize=railLayout.RenderSize;oldContentOrigin=railLayout.TranslatePoint(new Point(),capsule);
        var scale=VisualTreeHelper.GetDpi(floatWindow);
        var image=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(oldContentSize.Width*scale.DpiScaleX)),Math.Max(1,(int)Math.Ceiling(oldContentSize.Height*scale.DpiScaleY)),
            96*scale.DpiScaleX,96*scale.DpiScaleY,PixelFormats.Pbgra32);
        image.Render(railLayout);image.Freeze();return image;
    }
    void BeginTransition(BitmapSource image,bool preview,double duration){
        if(image==null){HideFloatLabels(false);PositionFloat();return;}
        openingPreview=preview;foldDuration=duration;foldRadiusTo=capsule.CornerRadius.TopLeft;foldBubbleTo=CurrentFloatBubble();foldMix=0;
        returnArrow.Opacity=1;returnArrow.IsHitTestVisible=false;
        floatWindow.UpdateLayout();
        capsule.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        foldPositionTo=FloatTargetPosition(capsule.DesiredSize);
        foldTo=new Size(capsule.DesiredSize.Width/FloatScale,capsule.DesiredSize.Height/FloatScale);
        // Freeze the final layout while the shell changes size. Neither face is ever squeezed.
        railLayout.Width=railLayout.ActualWidth;railLayout.Height=railLayout.ActualHeight;
        railLayout.HorizontalAlignment=HorizontalAlignment.Left;railLayout.VerticalAlignment=VerticalAlignment.Top;
        oldFace.Width=oldContentSize.Width;oldFace.Height=oldContentSize.Height;
        Canvas.SetLeft(oldFace,oldContentOrigin.X);Canvas.SetTop(oldFace,oldContentOrigin.Y);
        oldFace.Background=new ImageBrush(image){Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top};oldFace.Visibility=Visibility.Visible;
        oldFace.Opacity=1;railLayout.Opacity=0;capsule.Width=foldFrom.Width;capsule.Height=foldFrom.Height;
        capsule.CornerRadius=new CornerRadius(foldRadiusFrom);
        dockClock.Restart();CompositionTarget.Rendering+=FoldFrame;PositionFloat();
    }
    void FoldFrame(object sender,EventArgs e){
        double t=Math.Min(1,dockClock.Elapsed.TotalSeconds/foldDuration);
        if(t>=1){
            FinishFold();PositionFloat();
            if(hoverExpanded&&!floatWindow.IsMouseOver)foldTimer.Start();
            else if(!hoverExpanded&&Folded&&floatWindow.IsMouseOver&&!suppressHover)Dispatcher.BeginInvoke(new Action(ExpandFloat));
            return;
        }
        DrawFoldProgress(t);
    }
    static double SmoothPhase(double value){value=Math.Max(0,Math.Min(1,value));return value*value*(3-2*value);}
    void DrawFoldProgress(double t){
        // Three non-overlapping phases: content out, empty shell morph, content in.
        oldFace.Opacity=1-SmoothPhase(t/.22);
        foldMix=SmoothPhase((t-.22)/.56);
        railLayout.Opacity=SmoothPhase((t-.78)/.22);
        capsule.Width=foldFrom.Width+(foldTo.Width-foldFrom.Width)*foldMix;capsule.Height=foldFrom.Height+(foldTo.Height-foldFrom.Height)*foldMix;
        capsule.CornerRadius=new CornerRadius(foldRadiusFrom+(foldRadiusTo-foldRadiusFrom)*foldMix);
        PositionFloat();
    }
    void FinishFold(){
        if(!dockClock.IsRunning)return;
        CompositionTarget.Rendering-=FoldFrame;dockClock.Reset();
        oldFace.Visibility=Visibility.Collapsed;oldFace.Background=null;railLayout.Opacity=1;
        railLayout.Width=Double.NaN;railLayout.Height=Double.NaN;railLayout.RenderTransform=Transform.Identity;
        railLayout.HorizontalAlignment=HorizontalAlignment.Stretch;railLayout.VerticalAlignment=VerticalAlignment.Stretch;
        returnArrow.Opacity=1;returnArrow.IsHitTestVisible=true;openingPreview=false;
        capsule.Width=Double.NaN;capsule.Height=Double.NaN;capsule.CornerRadius=new CornerRadius(FloatCorner());
        if(!hintClock.IsRunning)HideFloatLabels(false);
        if(floatRenderPending){floatRenderPending=false;RenderFloat();}
    }
    void UndockFloat(){
        if(!Folded)return;
        string edge=prefs.DockEdge;var area=FloatMonitor().Bounds;
        Bounds box;if(!GetWindowRect(new WindowInteropHelper(floatWindow).Handle,out box))return;
        var before=pressing?null:CaptureFloat();
        int inset=InsetPixels(edge);
        FinishFold();foldTimer.Stop();prefs.DockEdge=null;hoverExpanded=false;SetDockHint(null);RenderFloat();floatWindow.UpdateLayout();
        capsule.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var scale=VisualTreeHelper.GetDpi(floatWindow);
        int w=(int)Math.Ceiling(capsule.DesiredSize.Width*scale.DpiScaleX),h=(int)Math.Ceiling(capsule.DesiredSize.Height*scale.DpiScaleY);
        int x=edge=="left"?area.Left+inset:edge=="right"?area.Right-w-inset:(box.L+box.R-w)/2;
        int y=edge=="top"?area.Top+inset:edge=="bottom"?area.Bottom-h-inset:(box.T+box.B-h)/2;
        int mx=Math.Min(InsetPixels("left"),Math.Max(0,(area.Width-w)/2)),my=Math.Min(InsetPixels("top"),Math.Max(0,(area.Height-h)/2));
        prefs.FloatX=Math.Max(area.Left+mx,Math.Min(area.Right-w-mx,x));prefs.FloatY=Math.Max(area.Top+my,Math.Min(area.Bottom-h-my,y));
        if(before!=null)BeginTransition(before,false,.52);else PositionFloat();
    }
    void FloatRelease(object sender,MouseButtonEventArgs e){
        if(!prefs.Floating||!pressing)return;
        if(dragging&&Forms.Cursor.Position!=trackedDragPointer)FloatMove(null,null);
        bool moved=dragging;pressing=false;dragging=false;floatWindow.ReleaseMouseCapture();e.Handled=true;
        if(moved){
            if(dockCandidate!=null)StartDock(Forms.Cursor.Position);else Save();
        }else{panelsAtFloat=true;if(prefs.Accounts.Count==0)Settings();else Details();}
    }

    sealed class FloatMeter : FrameworkElement {
        readonly double? value;
        readonly Color accent;
        readonly bool light,ring,rail;
        public bool HorizontalRail {get;set;}
        public bool ShowRailPercent {get;set;}
        public double LabelFontSize {get;set;}
        bool hideLabel;
        public bool HideLabel {get{return hideLabel;}set{if(hideLabel!=value){hideLabel=value;InvalidateVisual();}}}
        static FormattedText Label(double? value,double dpi,double font=13){
            var label=new FormattedText(Percent(value),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),font,Brushes.White,dpi);
            if(value.HasValue)label.SetFontSize(font*7/13,label.Text.Length-1,1);
            return label;
        }
        public static double PreviewWidth(bool horizontal,double dpi,double font=13){
            double words=Label(100,dpi,font).BuildGeometry(new Point()).Bounds.Width;
            return Math.Ceiling(words+(horizontal?4:14));
        }
        const double WavePeriod=40;
        readonly TranslateTransform waveShift=new TranslateTransform();
        public FloatMeter(double? percent,Color color,bool lightTheme,bool ringStyle,bool collapsed){
            value=percent;accent=color;light=lightTheme;ring=ringStyle;rail=collapsed;LabelFontSize=13;
            if(!ring && !rail && percent>0 && percent<100){
                IsVisibleChanged+=delegate{
                    var animation=IsVisible?new System.Windows.Media.Animation.DoubleAnimation(0,-WavePeriod,TimeSpan.FromSeconds(2.8)){
                        RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever}:null;
                    if(animation!=null)System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(animation,24);
                    waveShift.BeginAnimation(TranslateTransform.XProperty,animation);
                };
            }
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            var baseTone=light?Colors.White:Color.FromRgb(15,23,35);
            double luma=(.2126*accent.R+.7152*accent.G+.0722*accent.B)/255;
            if(light&&luma>.78)baseTone=Color.FromRgb(53,64,76);
            if(!light&&luma<.22)baseTone=Color.FromRgb(200,210,220);
            var track=new SolidColorBrush(Mix(baseTone,accent,light?.24:.30));
            var ink=new SolidColorBrush(accent);
            double remaining=value.HasValue?Math.Max(0,Math.Min(1,value.Value/100)):0;
            double fill=remaining;
            if(rail){
                // A seven-DIP track and a two-DIP visible gap beside a left-aligned label.
                Rect slot=ShowRailPercent?(HorizontalRail?new Rect(2,ActualHeight-9,Math.Max(1,ActualWidth-4),7):new Rect(2,2,7,Math.Max(1,ActualHeight-4))):new Rect(RenderSize);
                var railTone=light?Color.FromArgb(45,30,50,70):Color.FromArgb(46,205,224,245);
                var lineColor=Mix(accent,light?Color.FromRgb(18,53,71):Color.FromRgb(169,220,246),light?.24:.38);
                dc.DrawRoundedRectangle(new SolidColorBrush(railTone),null,slot,2,2);
                if(fill>0){
                    var level=HorizontalRail?new Rect(slot.X,slot.Y,slot.Width*fill,slot.Height):new Rect(slot.X,slot.Y+slot.Height*(1-fill),slot.Width,slot.Height*fill);
                    dc.PushClip(new RectangleGeometry(slot,2,2));
                    dc.DrawRoundedRectangle(new LinearGradientBrush(Mix(lineColor,Colors.White,.15),lineColor,HorizontalRail?0:90),null,level,1.5,1.5);
                    dc.Pop();
                }
                if(!value.HasValue)dc.DrawLine(new Pen(new SolidColorBrush(lineColor),1),new Point(slot.X,slot.Y+slot.Height/2),new Point(slot.Right,slot.Y+slot.Height/2));
                if(ShowRailPercent&&!hideLabel){
                    var words=Label(value,VisualTreeHelper.GetDpi(this).PixelsPerDip,LabelFontSize).BuildGeometry(new Point());var bounds=words.Bounds;
                    double x=HorizontalRail?slot.X+(slot.Width-bounds.Width)/2:slot.Right+3;
                    double y=HorizontalRail?slot.Top-3-bounds.Height:ActualHeight/2-bounds.Height/2;
                    words.Transform=new TranslateTransform(x-bounds.X,y-bounds.Y);
                    PaintWords(dc,words);
                }
                return;
            }
            double bodyScale=ActualWidth/50;dc.PushTransform(new ScaleTransform(bodyScale,bodyScale));
            const double r=22;var center=new Point(25,25);
            var bowl=light?Color.FromArgb(140,245,250,255):Color.FromArgb(118,14,24,38);
            var bowlEdge=light?Color.FromArgb(60,50,76,97):Color.FromArgb(65,192,215,235);
            dc.DrawEllipse(new SolidColorBrush(bowl),ring?null:new Pen(new SolidColorBrush(bowlEdge),1),center,r,r);
            const double ringRadius=19.5,ringThickness=7;
            if(ring)dc.DrawEllipse(null,new Pen(new SolidColorBrush(light?Color.FromArgb(48,30,50,70):Color.FromArgb(70,205,224,245)),ringThickness),center,ringRadius,ringRadius);
            if(fill>0&&ring){
                if(fill==1)dc.DrawEllipse(null,new Pen(ink,ringThickness),center,ringRadius,ringRadius);
                else{
                    double angle=2*Math.PI*fill;
                    var arc=new StreamGeometry();
                    using(var g=arc.Open()){
                        g.BeginFigure(new Point(25,25-ringRadius),false,false);
                        g.ArcTo(new Point(25+ringRadius*Math.Sin(angle),25-ringRadius*Math.Cos(angle)),new Size(ringRadius,ringRadius),0,fill>.5,SweepDirection.Clockwise,true,false);
                    }
                    dc.DrawGeometry(null,new Pen(ink,ringThickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},arc);
                }
            }else if(fill>0){
                var liquid=new LinearGradientBrush(Mix(accent,Colors.White,.24),Mix(accent,baseTone,.27),90);
                if(value>=100)dc.DrawEllipse(liquid,null,center,r,r);
                else{
                    // Keep the existing 2–98% scale; interpolate the two ends separately.
                    double percent=value.Value;
                    double level=.17+.66*(percent-1)/97;
                    if(percent<2)level=.085+Math.Max(0,percent-1)*(.17+.66/97-.085);
                    if(percent>98)level=.83+(percent-98)*.085;
                    double y=25+r-2*r*level;
                    double wave=Math.Min(3.2,2*r*Math.Min(level,1-level)*.68);
                    var water=new StreamGeometry();
                    using(var g=water.Open()){
                        g.BeginFigure(new Point(2,y),true,true);
                        for(int i=0;i<3;i++){
                            double x=2+i*WavePeriod;
                            g.BezierTo(new Point(x+7,y-wave),new Point(x+13,y-wave),new Point(x+20,y),true,false);
                            g.BezierTo(new Point(x+27,y+wave),new Point(x+33,y+wave),new Point(x+40,y),true,false);
                        }
                        g.LineTo(new Point(2+3*WavePeriod,48),true,false);g.LineTo(new Point(2,48),true,false);
                    }
                    dc.PushClip(new EllipseGeometry(center,r,r));dc.PushTransform(waveShift);
                    dc.DrawGeometry(liquid,null,water);dc.Pop();dc.Pop();
                }
            }
            DrawPercent(dc,25,25);
            dc.Pop();
        }
        void DrawPercent(DrawingContext dc,double x,double y){
            if(hideLabel)return;
            var label=Label(value,VisualTreeHelper.GetDpi(this).PixelsPerDip,LabelFontSize/(ActualWidth/50));
            var words=label.BuildGeometry(new Point(x-label.Width/2,y-label.Height/2));
            PaintWords(dc,words);
        }
        static void PaintWords(DrawingContext dc,Geometry words){
            var outline=new Pen(Brushes.Black,2){LineJoin=PenLineJoin.Round};
            dc.DrawGeometry(null,outline,words);dc.DrawGeometry(Brushes.White,null,words);
        }
    }
}
