using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

public class Profile {
    public string Id {get;set;}
    public string Label {get;set;}
}
public class Preferences {
    public string Language {get;set;}
    public string TaskbarScreen {get;set;}
    public List<Profile> Accounts {get;set;}
    public int Size {get;set;}
    public int Tint {get;set;}
    public string AccentHex {get;set;}
    public string LightAccentHex {get;set;}
    public string DarkAccentHex {get;set;}
    public bool ManualLight {get;set;}
    public bool FollowSystemTheme {get;set;}
    public bool Compact {get;set;}
    public int? TileMode {get;set;}
    public bool Floating {get;set;}
    public bool RingStyle {get;set;}
    public int? FloatX {get;set;}
    public int? FloatY {get;set;}
    public string FloatScreen {get;set;}
    public string DockEdge {get;set;}
    public bool ShowBorder {get;set;}
    public int Frost {get;set;}
    public int? FloatTint {get;set;}
    public int? FloatFrost {get;set;}
    public int? FloatSize {get;set;}
    public int? FloatRadius {get;set;}
    public int? FloatScale {get;set;}
    public int? WindowTint {get;set;}
    public int? WindowFrost {get;set;}
    public int Radius {get;set;}
    public int Gap {get;set;}
    public Preferences(){ Accounts=new List<Profile>(); Size=12; Tint=55; ShowBorder=true; Frost=55; Radius=18; Gap=4; }
}
public class Bucket {
    public string name {get;set;}
    public double? remaining {get;set;}
    public long? resetsAt {get;set;}
}
public class Reading {
    public bool ok {get;set;}
    public string plan {get;set;}
    public Bucket[] windows {get;set;}
    public int? count {get;set;}
    public long? earliestExpiry {get;set;}
    public bool expiryComplete {get;set;}
    public string error {get;set;}
    public DateTime At;
}
public partial class Tile : Window {
    [StructLayout(LayoutKind.Sequential)] public struct Bounds { public int L,T,R,B; }
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string c,string t);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string c,string t);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Bounds b);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder buffer,int size);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    static readonly string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexTaskbarGlass");
    static readonly string Config=Path.Combine(Data,"tiles.json");
    static readonly string DemoConfig=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexTaskbarGlass-Demo","tiles.json");
    static readonly string Bin=AppDomain.CurrentDomain.BaseDirectory;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly Dictionary<string,Reading> samples=new Dictionary<string,Reading>();
    readonly SemaphoreSlim reads=new SemaphoreSlim(3);
    readonly HashSet<string> busy=new HashSet<string>();
    readonly HashSet<string> logging=new HashSet<string>();
    readonly StackPanel strip=new StackPanel();
    readonly Border stripSurface=new Border{HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,1,0,1)};
    readonly ScrollViewer viewport=new ScrollViewer();
    readonly System.Windows.Forms.ContextMenu actions=new System.Windows.Forms.ContextMenu();
    readonly System.Windows.Forms.NotifyIcon trayIcon=new System.Windows.Forms.NotifyIcon();
    System.Drawing.Icon quotaIcon;
    int trayIconSize;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index,uint dpi);
    void UpdateTrayIcon(IntPtr taskbar){
        uint dpi=taskbar==IntPtr.Zero?96:GetDpiForWindow(taskbar);
        int size=Math.Max(16,GetSystemMetricsForDpi(49,dpi==0?96:dpi));
        if(size==trayIconSize && quotaIcon!=null)return;
        using(var stream=typeof(Tile).Assembly.GetManifestResourceStream("QuotaTile.ico"))
        using(var exact=new System.Drawing.Icon(stream,size,size)){
            var previous=quotaIcon;
            quotaIcon=(System.Drawing.Icon)exact.Clone();
            trayIcon.Icon=quotaIcon;
            trayIconSize=size;
            if(previous!=null)previous.Dispose();
        }
    }
    Window flyout;
    Border settingsFrame,menuFrame;
    GlassBackdrop tileBlur,settingsBlur,menuBlur;
    bool menuOpen;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    Preferences prefs; Window settings,detail; Border detailFrame; GlassBackdrop detailBlur; ScrollViewer detailScroll;
    readonly bool demoMode;
    string SettingsPath {get{return demoMode?DemoConfig:Config;}}
    readonly DispatcherTimer saveAppearance = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
    int tick; double arrowX, lastButton; Bounds bar;
    static Brush Paint(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    public Tile():this(false){}
    public Tile(bool demo){
        demoMode=demo;
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
        prefs=File.Exists(SettingsPath)?json.Deserialize<Preferences>(File.ReadAllText(SettingsPath)):new Preferences();
        prefs.Language=prefs.Language=="en"?"en":"zh-CN";english=prefs.Language=="en";
        if(demoMode)PrepareDemo();
        lightTheme=prefs.FollowSystemTheme?WindowsLightTheme():prefs.ManualLight;
        if(!String.IsNullOrEmpty(prefs.AccentHex)){
            if(lightTheme && prefs.LightAccentHex==null)prefs.LightAccentHex=prefs.AccentHex;
            if(!lightTheme && prefs.DarkAccentHex==null)prefs.DarkAccentHex=prefs.AccentHex;
            prefs.AccentHex=null;Save();
        }
        accent=ThemeAccent();
        Title=T("Codex 额度磁贴")+(demoMode?" · Demo":""); WindowStyle=WindowStyle.None; AllowsTransparency=true;
        Background=Brushes.Transparent; ShowInTaskbar=false; Topmost=true; ShowActivated=false; SizeToContent=SizeToContent.WidthAndHeight;
        prefs.Radius=Math.Max(0,Math.Min(18,prefs.Radius));
        prefs.Gap=Math.Max(0,Math.Min(24,prefs.Gap));
        saveAppearance.Tick+=delegate { FlushAppearance(); };
        prefs.Frost=Math.Max(0,Math.Min(100,prefs.Frost));
        prefs.Size=Math.Max(9,Math.Min(24,prefs.Size));
        prefs.Tint=Math.Max(0,Math.Min(100,prefs.Tint));
        prefs.FloatTint=Math.Max(0,Math.Min(100,prefs.FloatTint??prefs.Tint));
        prefs.FloatFrost=Math.Max(0,Math.Min(100,prefs.FloatFrost??prefs.Frost));
        prefs.WindowTint=Math.Max(0,Math.Min(100,prefs.WindowTint??prefs.Tint));
        prefs.WindowFrost=Math.Max(0,Math.Min(100,prefs.WindowFrost??prefs.Frost));
        prefs.FloatSize=Math.Max(9,Math.Min(20,prefs.FloatSize??13));
        prefs.FloatRadius=Math.Max(0,Math.Min(40,prefs.FloatRadius??32));
        prefs.FloatScale=Math.Max(60,Math.Min(200,prefs.FloatScale??100));
        prefs.TileMode=Math.Max(0,Math.Min(2,prefs.TileMode??(prefs.Compact?1:0)));prefs.Compact=prefs.TileMode==1;
        InitializeFloat();
        tileBlur=new GlassBackdrop(this,()=>strip.Children.OfType<Border>(),()=>prefs.Radius,()=>prefs.Frost);
        ConfigureMenu();
        Closed+=delegate {
            StopOverlayWatch();
            StopOutsideClicks();
            trayIcon.Visible=false;
            trayIcon.Dispose();
            actions.Dispose();
            if(quotaIcon!=null)quotaIcon.Dispose();
            FlushAppearance();
        };
        MouseRightButtonUp+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
            e.Handled=true;
            panelsAtFloat=false;
            OpenTileMenu();
        };
        // A layered HWND passes alpha-zero pixels to the window beneath it.
        // Keep the inside of the rounded strip hittable, including gaps between accounts.
        stripSurface.Child=strip;
        stripSurface.Background=new SolidColorBrush(Color.FromArgb(1,0,0,0));
        stripSurface.MouseLeftButtonUp+=delegate{panelsAtFloat=false;if(prefs.Accounts.Count==0)Settings();else Details();};
        viewport.Content=stripSurface; Content=viewport; RenderTiles();
        Loaded+=delegate { StartOverlayWatch();if(prefs.Floating)ShowFloat();Locate(true); RefreshAll(); };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=delegate { tick++; if(prefs.FollowSystemTheme && tick%2==0)ApplyTheme(); Locate(tick%5==0);if(tick%5==0)RefreshMonitorChoices(); if(tick%90==0) RefreshAll(); if(tick%10==0){RenderTiles(); DetailContent();} }; timer.Start();
        DpiChanged+=delegate{Dispatcher.BeginInvoke(new Action(()=>{if(!closingTile)Locate(true);}));};
    }
    void Save(){
        var temp=SettingsPath+".tmp"; File.WriteAllText(temp,json.Serialize(prefs));
        if(File.Exists(SettingsPath)) File.Replace(temp,SettingsPath,null); else File.Move(temp,SettingsPath);
    }
    void Locate(bool scan){
        if(prefs.Floating)PositionFloat();
        if(!IsVisible){EnsureOverlayOrder();PlacePanels();return;}
        var targetScreen=TileMonitor();LocateOnMonitor(scan,targetScreen,TaskbarForScreen(targetScreen));
    }
    void LocateOnMonitor(bool scan,System.Windows.Forms.Screen targetScreen,IntPtr shell){
        var monitor=targetScreen.Bounds;Bounds r=new Bounds();
        bool hasTaskbar=shell!=IntPtr.Zero&&GetWindowRect(shell,out r);
        if(!hasTaskbar){var work=targetScreen.WorkingArea;r=new Bounds{L=work.Left,T=work.Bottom,R=work.Right,B=work.Bottom};}
        if(locatedScreen!=targetScreen.DeviceName||locatedTaskbar!=shell){scan=true;arrowX=0;lastButton=r.L;locatedScreen=targetScreen.DeviceName;locatedTaskbar=shell;}
        if(scan)UpdateTrayIcon(shell);
        if(scan || arrowX==0 || r.L!=bar.L || r.R!=bar.R){
            var tray=hasTaskbar?FindWindowEx(shell,IntPtr.Zero,"TrayNotifyWnd",null):IntPtr.Zero;
            Bounds bounds;
            arrowX=tray!=IntPtr.Zero && GetWindowRect(tray,out bounds)?bounds.L:r.R-(hasTaskbar?(targetScreen.Primary?240:140):8);
            if(hasTaskbar)try{
                var shellElement=AutomationElement.FromHandle(shell);
                double measuredLastButton=r.L;
                var buttons=shellElement.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ClassNameProperty,"Taskbar.TaskListButtonAutomationPeer"));
                foreach(AutomationElement button in buttons){
                    var buttonRect=button.Current.BoundingRectangle;
                    if(!buttonRect.IsEmpty && buttonRect.Right<=arrowX)measuredLastButton=Math.Max(measuredLastButton,buttonRect.Right);
                }
                if(buttons.Count>0)lastButton=measuredLastButton;
                var element=shellElement;
                var chevron=element.FindFirst(TreeScope.Descendants,new OrCondition(
                    new AndCondition(new PropertyCondition(AutomationElement.ClassNameProperty,"SystemTray.NormalButton"),new PropertyCondition(AutomationElement.NameProperty,"显示隐藏的图标")),
                    new PropertyCondition(AutomationElement.NameProperty,"显示隐藏的图标"),
                    new PropertyCondition(AutomationElement.NameProperty,"Show hidden icons")));
                if(chevron!=null){var box=chevron.Current.BoundingRectangle;if(!box.IsEmpty && box.Left>=arrowX && box.Left<r.R)arrowX=box.Left;}
                if(tray==IntPtr.Zero){var clock=shellElement.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ClassNameProperty,"SystemTray.DateTimeIcon"));if(clock!=null){var box=clock.Current.BoundingRectangle;if(!box.IsEmpty&&box.Left>r.L&&box.Left<r.R)arrowX=box.Left;}}
            }catch(ElementNotAvailableException){}catch(COMException){}catch(InvalidOperationException){}
        }
        bar=r;
        var source=PresentationSource.FromVisual(this); if(source==null)return;
        var scale=source.CompositionTarget.TransformToDevice;
        double screenH=monitor.Height;
        double gap=(arrowX-lastButton-8)/scale.M11;
        bool above=gap<135;
        viewport.MaxWidth=Math.Min((monitor.Width-8)/scale.M11,above?Math.Max(135,(arrowX-r.L-10)/scale.M11):gap);
        viewport.MaxHeight=Math.Max(48,screenH/scale.M22*.65);
        UpdateLayout();int w=(int)Math.Ceiling(ActualWidth*scale.M11), h=(int)Math.Ceiling(ActualHeight*scale.M22);
        bool top=r.T<monitor.Top+5;
        int y=h<=r.B-r.T?r.T+(r.B-r.T-h)/2:(top?r.T:r.B-h);
        if(above)y=top?r.B:r.T-h;
        Bounds fg; IntPtr active=GetForegroundWindow();
        var cls=new System.Text.StringBuilder(128);GetClassName(active,cls,128);
        bool fullscreen=cls.ToString()!="WorkerW" && active!=shell && active!=FindWindow("Progman",null) && GetWindowRect(active,out fg) && fg.L<=monitor.Left && fg.T<=monitor.Top && fg.R>=monitor.Right && fg.B>=monitor.Bottom;
        Opacity=((hasTaskbar&&(!IsWindowVisible(shell)||r.B<=monitor.Top+3||r.T>=monitor.Bottom-3))||fullscreen)?0:1;
        IsHitTestVisible=Opacity>0;
        var tileHandle=new WindowInteropHelper(this).Handle;Bounds before;int x=Math.Max(monitor.Left+4,Math.Min(monitor.Right-w-4,(int)arrowX-w-3));
        y=Math.Max(monitor.Top,Math.Min(monitor.Bottom-h,y));
        if(!GetWindowRect(tileHandle,out before)||before.L!=x||before.T!=y)SetWindowPos(tileHandle,IntPtr.Zero,x,y,0,0,0x15);
        EnsureOverlayOrder();
        tileBlur.Sync();PlacePanels();
    }
    Reading Current(Profile p){
        Reading v;
        if(samples.TryGetValue(p.Id,out v) && v.ok && DateTime.UtcNow-v.At<TimeSpan.FromSeconds(125)) return v;
        return null;
    }
    static string Percent(double? v){return v.HasValue?v.Value.ToString("0.#")+"%":"—";}
    void RenderTiles(){
        if(prefs.Floating)RenderFloat();
        stripSurface.CornerRadius=new CornerRadius(prefs.Radius);
        strip.Children.Clear();strip.Orientation=Orientation.Horizontal;
        viewport.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;
        viewport.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;
        if(prefs.Accounts.Count==0) Chip(T("＋  添加账号"),null);
        foreach(var p in prefs.Accounts){
            var v=Current(p);var b=v==null||v.windows==null?null:v.windows.FirstOrDefault();
            string percent=Percent(b==null?null:b.remaining);
            string count=v!=null&&v.count.HasValue?v.count.ToString():"—";
            string line=prefs.Compact?percent:p.Label+"   "+percent+"   \uE72C "+count;
            if(prefs.TileMode==2)line=p.Label+"   "+PlanLabel(v)+"   "+percent+"   \uE72C "+count+"   "+ResetCountdown(b);
            Chip(line,p);
        }
    }
    static string PlanLabel(Reading reading){
        if(reading==null||String.IsNullOrWhiteSpace(reading.plan))return "—";
        string plan=reading.plan.Trim();return Char.ToUpperInvariant(plan[0])+plan.Substring(1);
    }
    static string ResetCountdown(Bucket bucket){
        if(bucket==null||!bucket.resetsAt.HasValue||bucket.resetsAt<=0||bucket.resetsAt>=253402300799L)return "—";
        long minutes=(long)Math.Ceiling(Math.Max(0,(DateTimeOffset.FromUnixTimeSeconds(bucket.resetsAt.Value)-DateTimeOffset.UtcNow).TotalMinutes));
        return english?(minutes/60)+"h "+(minutes%60).ToString("00")+"m":(minutes/60)+"时"+(minutes%60).ToString("00")+"分";
    }
    Thickness ChipMargin(int index){
        double gap=index==0?0:prefs.Gap;
        return new Thickness(gap,0,0,0);
    }
    void Chip(string s,Profile p){
        var glass=Surface(false);
        var text=new TextBlock{Text=s,Foreground=lightTheme?Paint("#102B41"):Brushes.White,FontSize=prefs.Size,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=prefs.TileMode==2?Double.PositiveInfinity:270};
        int resetGlyph=s.LastIndexOf('\uE72C');
        if(resetGlyph>=0){
            text.Inlines.Clear();text.Inlines.Add(new Run(s.Substring(0,resetGlyph)));
            text.Inlines.Add(new Run("\uE72C"){FontFamily=new FontFamily("Segoe MDL2 Assets"),FontWeight=FontWeights.Normal});
            text.Inlines.Add(new Run(s.Substring(resetGlyph+1)));
        }
        text.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=lightTheme?Colors.White:Colors.Black,BlurRadius=3,ShadowDepth=1,Opacity=.9};
        var shape=new Border{Child=text,Background=glass,CornerRadius=new CornerRadius(prefs.Radius),BorderBrush=Paint("#78E8F6FF"),BorderThickness=new Thickness(prefs.ShowBorder?1:0),Padding=new Thickness(9,2,9,3),Margin=ChipMargin(strip.Children.Count),Cursor=System.Windows.Input.Cursors.Hand};
        shape.ToolTip=p==null?T("添加独立登录的账号"):p.Label+T(" · 剩余额度 · 可用重置次数");

        strip.Children.Add(shape);
    }
    void ConfigureMenu(){
        actions.MenuItems.Add(T("浮窗"),delegate{SetFloating(!prefs.Floating);});
        actions.MenuItems.Add(T("标准"),delegate{SetTileMode(0);});
        actions.MenuItems.Add(T("简洁"),delegate{SetTileMode(1);});
        actions.MenuItems.Add(T("详细"),delegate{SetTileMode(2);});
        actions.MenuItems.Add(T("隐藏"),delegate{
            if(IsVisible)Hide();
            else{Show();UpdateLayout();Locate(true);}
        });
        actions.MenuItems.Add(T("设置"),delegate{Settings();});

        UpdateTrayIcon(FindWindow("Shell_TrayWnd",null));
        trayIcon.Text=T("Codex 额度磁贴");

        trayIcon.MouseClick+=delegate(object sender,System.Windows.Forms.MouseEventArgs e){
            panelsAtFloat=false;
            if(e.Button==System.Windows.Forms.MouseButtons.Left)Settings();
            else if(e.Button==System.Windows.Forms.MouseButtons.Right)OpenTileMenu();
        };
        trayIcon.Visible=true;
    }
    void MarkMenuState(){
        string[] names={T("浮窗"),T("标准"),T("简洁"),T("详细"),IsVisible?T("隐藏"):T("显示"),T("设置")};
        for(int i=0;i<names.Length;i++)actions.MenuItems[i].Text=names[i];
        actions.MenuItems[0].Checked=prefs.Floating;
        for(int i=0;i<3;i++)actions.MenuItems[i+1].Checked=prefs.TileMode==i;
        actions.MenuItems[4].Text=IsVisible?T("隐藏"):T("显示");
    }
    void SetCompact(bool compact){SetTileMode(compact?1:0);}
    void SetTileMode(int mode){
        prefs.TileMode=mode;prefs.Compact=mode==1;
        Save();
        RenderTiles();
        if(!IsVisible)Show();
        UpdateLayout();
        Locate(true);
    }
    UIElement TileStyleControl(){
        var row=new DockPanel{Margin=new Thickness(2,3,2,3)};
        row.Children.Add(new TextBlock{Text=T("磁贴样式"),Width=english?110:66,VerticalAlignment=VerticalAlignment.Center});
        var choices=new StackPanel{Orientation=Orientation.Horizontal};string[] names={T("标准"),T("简洁"),T("详细")};
        for(int i=0;i<names.Length;i++){
            int mode=i;var choice=new RadioButton{Content=new TextBlock{Text=names[i]},GroupName="TileStyle",Width=64,Height=25,
                HorizontalContentAlignment=HorizontalAlignment.Center,IsChecked=prefs.TileMode==i};
            choice.SetResourceReference(StyleProperty,"ThemeSegment");AutomationProperties.SetName(choice,T("磁贴")+names[i]);
            choice.Click+=delegate{SetTileMode(mode);};choices.Children.Add(choice);
        }
        row.Children.Add(choices);return row;
    }
    Brush Surface(bool panel){
        // Alpha 1/255 keeps blank glass pixels in the native mouse hit region.
        byte a=(byte)Math.Max(1,Math.Round(255.0*(panel?(prefs.WindowTint??prefs.Tint):prefs.Tint)/100));
        Color baseColor=lightTheme?Color.FromRgb(250,253,255):Color.FromRgb(12,21,36);
        Color top=Mix(baseColor,accent,lightTheme?.10:(panel?.32:.52));
        Color bottom=Mix(baseColor,accent,lightTheme?.34:.09);
        top.A=a;bottom.A=a;
        return new LinearGradientBrush(top,bottom,65);
    }
    static Color Mix(Color a,Color b,double weight){
        return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*weight),(byte)Math.Round(a.G+(b.G-a.G)*weight),(byte)Math.Round(a.B+(b.B-a.B)*weight));
    }
    Color DefaultAccent {get{return lightTheme?Color.FromRgb(0,109,115):Color.FromRgb(37,78,120);}}
    Color accent;
    Color ThemeAccent(){
        string code=lightTheme?prefs.LightAccentHex:prefs.DarkAccentHex;
        if(code==null || !System.Text.RegularExpressions.Regex.IsMatch(code,"^#[0-9A-Fa-f]{6}$"))return DefaultAccent;
        return (Color)ColorConverter.ConvertFromString(code);
    }
    RadioButton sunButton,moonButton;
    Border swatch;
    TextBlock colorCode;
    void SetAccent(Color chosen){
        accent=chosen;
        if(lightTheme)prefs.LightAccentHex=AccentCode();else prefs.DarkAccentHex=AccentCode();
        UpdateAccentControls();RefreshGlass();Save();
    }
    void UpdateAccentControls(){
        foreach(var win in new[]{detail,settings,flyout,picker,floatWindow})if(win!=null)ColorWindow(win);
        if(swatch!=null)swatch.Background=new SolidColorBrush(accent);
        if(colorCode!=null)colorCode.Text=AccentCode();
        if(colorEditor!=null){colorEditor.PutDefaultFirst(DefaultAccent);colorEditor.Display(accent);}
    }
    string AccentCode(){return String.Format("#{0:X2}{1:X2}{2:X2}",accent.R,accent.G,accent.B);}
    UIElement AccentControl(){
        var row=new DockPanel{LastChildFill=false,Margin=new Thickness(2,5,2,5)};
        row.Children.Add(new TextBlock{Text=T("强调色"),Width=english?110:66,VerticalAlignment=VerticalAlignment.Center});
        var button=ButtonFor("",ChooseAccent);
        button.ToolTip=T("选择自定义强调色");System.Windows.Automation.AutomationProperties.SetName(button,T("选择自定义强调色"));
        var face=new StackPanel{Orientation=Orientation.Horizontal};
        swatch=new Border{Width=18,Height=18,CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),BorderBrush=Brushes.Gray,Background=new SolidColorBrush(accent)};
        face.Children.Add(swatch);
        colorCode=new TextBlock{Text=AccentCode(),Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        face.Children.Add(colorCode);button.Content=face;button.HorizontalAlignment=HorizontalAlignment.Left;row.Children.Add(button);
        var reset=ButtonFor(T("重置"),()=>SetAccent(DefaultAccent));reset.ToolTip=T("恢复当前主题的默认强调色");
        AutomationProperties.SetName(reset,T("重置强调色"));row.Children.Add(reset);return row;
    }
    const int PanelCorner=8;
    Border Frame(){
        var frame=new Border{CornerRadius=new CornerRadius(PanelCorner),Padding=new Thickness(4),UseLayoutRounding=true};
        StyleFrame(frame);return frame;
    }
    void StyleFrame(Border frame){
        frame.Background=Surface(true);
        frame.BorderThickness=new Thickness(prefs.ShowBorder?1:0);
        frame.SetResourceReference(Border.BorderBrushProperty,"ControlEdge");
    }
    void RefreshGlass(){
        stripSurface.CornerRadius=new CornerRadius(prefs.Radius);
        foreach(var win in new[]{detail,settings,flyout,picker})if(win!=null)UpdateTextHalo(win);
        foreach(var frame in new[]{settingsFrame,menuFrame,detailFrame,pickerFrame})if(frame!=null)StyleFrame(frame);
        if(prefs.Floating)RenderFloat();
        int i=0;
        foreach(Border chip in strip.Children){
            chip.CornerRadius=new CornerRadius(prefs.Radius);chip.Margin=ChipMargin(i++);
            chip.Background=Surface(false);chip.BorderThickness=new Thickness(prefs.ShowBorder?1:0);
            ((TextBlock)chip.Child).FontSize=prefs.Size;
        }
        UpdateLayout();Locate(false);
        foreach(var blur in new[]{tileBlur,settingsBlur,menuBlur,detailBlur,pickerBlur})if(blur!=null)blur.Sync();
    }
    bool lightTheme;

    CheckBox followTheme;
    static bool WindowsLightTheme(){
        const string path=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        object setting=Microsoft.Win32.Registry.GetValue(path,"AppsUseLightTheme",1);
        return !Object.Equals(setting,0);
    }
    static ResourceDictionary ThemeResource(string name){
        using(var stream=typeof(Tile).Assembly.GetManifestResourceStream(name))
            return (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
    }
    void UpdateTextHalo(Window win){
        const string key="TransparentTextHalo";
        int tint=win==floatWindow?(prefs.FloatTint??prefs.Tint):(prefs.WindowTint??prefs.Tint);
        if(lightTheme && tint<40){
            if(!win.Resources.Contains(key))win.Resources[key]=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.White,ShadowDepth=0,BlurRadius=3,Opacity=1};
        }else if(win.Resources.Contains(key))win.Resources.Remove(key);
    }
    void ColorWindow(Window win){
        var resources=win.Resources.MergedDictionaries;
        var colors=ThemeResource(lightTheme?"GlassLight.xaml":"GlassDark.xaml");
        // Cap the brightest channel for white text while preserving the selected hue.
        int peak=Math.Max(accent.R,Math.Max(accent.G,accent.B));
        Color field=lightTheme?Mix(accent,Colors.Black,peak>110?1-110.0/peak:0):Mix(accent,Colors.White,.92);
        field.A=lightTheme?(byte)245:(byte)242;
        colors["FocusedFieldFill"]=new SolidColorBrush(field);
        Color highlight=Mix(accent,lightTheme?Colors.Black:Colors.White,lightTheme?.27:.36);
        foreach(string key in new[]{"TrackFill","FieldFocus","Focus"})colors[key]=new SolidColorBrush(highlight);
        colors["RailOn"]=new SolidColorBrush(accent);
        colors["KnobOn"]=.299*accent.R+.587*accent.G+.114*accent.B>145?Brushes.Black:Brushes.White;
        colors["Selection"]=new SolidColorBrush(Mix(accent,Colors.Black,.28));
        colors["SegmentFill"]=new SolidColorBrush(Mix(accent,lightTheme?Colors.White:Colors.Black,lightTheme?.68:.52));
        if(resources.Count<2)resources.Add(colors);else resources[1]=colors;
        win.Foreground=(Brush)colors["Ink"];
        UpdateTextHalo(win);
    }
    void ApplyTheme(){
        bool next=prefs.FollowSystemTheme?WindowsLightTheme():prefs.ManualLight;
        if(next!=lightTheme){
            lightTheme=next;accent=ThemeAccent();UpdateAccentControls();
            RenderTiles();RefreshGlass();
        }
        UpdateThemeTools();
    }
    void UpdateThemeTools(){
        if(sunButton==null)return;
        sunButton.IsChecked=lightTheme;moonButton.IsChecked=!lightTheme;
        sunButton.IsEnabled=moonButton.IsEnabled=!prefs.FollowSystemTheme;
        followTheme.IsChecked=prefs.FollowSystemTheme;
    }
    RadioButton ThemeSegment(bool sun){
        string label=sun?T("浅色"):T("深色");
        var button=new RadioButton{ToolTip=label,GroupName="TileColorMode",Width=34,Height=25};
        button.SetResourceReference(FrameworkElement.StyleProperty,"ThemeSegment");
        System.Windows.Automation.AutomationProperties.SetName(button,label);
        string data=sun?"M12 7 A5 5 0 1 1 11.999 7 M12 1 L12 3 M12 21 L12 23 M1 12 L3 12 M21 12 L23 12 M4.2 4.2 L5.7 5.7 M18.3 18.3 L19.8 19.8 M4.2 19.8 L5.7 18.3 M18.3 5.7 L19.8 4.2"
                       :"M19.9 15.1 A8.7 8.7 0 0 1 8.9 4.1 A9.2 9.2 0 1 0 19.9 15.1 Z";
        var icon=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stretch=Stretch.Uniform,Width=16,Height=16,StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Ink");button.Content=icon;
        button.Click+=delegate{if(!prefs.FollowSystemTheme){prefs.ManualLight=sun;ApplyTheme();Save();}};
        return button;
    }
    UIElement ThemeTools(){
        var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        sunButton=ThemeSegment(true);moonButton=ThemeSegment(false);
        var halves=new StackPanel{Orientation=Orientation.Horizontal};
        halves.Children.Add(sunButton);halves.Children.Add(moonButton);
        var capsule=new Border{Child=halves,CornerRadius=new CornerRadius(16),BorderThickness=new Thickness(1),Padding=new Thickness(2)};
        capsule.SetResourceReference(Border.BackgroundProperty,"ControlGlass");
        capsule.SetResourceReference(Border.BorderBrushProperty,"ControlEdge");tools.Children.Add(capsule);
        followTheme=new CheckBox{Content=T("跟随系统"),Margin=new Thickness(8,0,7,0),VerticalAlignment=VerticalAlignment.Center};
        followTheme.ToolTip=T("使用 Windows 的应用颜色模式");
        followTheme.Click+=delegate{prefs.FollowSystemTheme=followTheme.IsChecked==true;ApplyTheme();Save();};
        tools.Children.Add(followTheme);
        UpdateThemeTools();
        return tools;
    }
    Window GlassWindow(string title,int width){
        var win=Panel(title,width);win.WindowStyle=WindowStyle.None;win.AllowsTransparency=true;
        win.Resources.MergedDictionaries.Add(ThemeResource("PanelTheme.xaml"));
        ColorWindow(win);
        win.Background=Brushes.Transparent;win.ShowInTaskbar=false;win.ResizeMode=ResizeMode.NoResize;
        win.PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
            if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;win.Close();}
        };
        return win;
    }
    TextBlock updatedLabel;
    Button refreshButton;
    void Header(StackPanel view,string title,Window win,UIElement controls=null){
        var head=new DockPanel{Margin=new Thickness(0,0,0,7)};
        var close=ButtonFor("",win.Close);close.Content=MenuGlyph("\uE8BB");close.ToolTip=T("关闭");AutomationProperties.SetName(close,T("关闭"));DockPanel.SetDock(close,Dock.Right);
        head.Children.Add(close);
        if(controls!=null){DockPanel.SetDock(controls,Dock.Right);head.Children.Add(controls);}
        var label=new TextBlock{Text=title,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(3,0,0,0),VerticalAlignment=VerticalAlignment.Center};

        if(win==settings || win==detail){
            var grip=new Border{Child=label,Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.SizeAll,ToolTip=T("拖动窗口")};
            grip.MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
                if(e.LeftButton!=System.Windows.Input.MouseButtonState.Pressed)return;
                e.Handled=true;
                var hwnd=new WindowInteropHelper(win).Handle;Bounds before,after;
                if(!GetWindowRect(hwnd,out before))return;
                bool wasDetached=detached.Contains(win);detached.Add(win);
                try{win.DragMove();}
                finally{
                    if(!wasDetached && GetWindowRect(hwnd,out after) && after.L==before.L && after.T==before.T)detached.Remove(win);
                    QueuePanelLayout();
                }
            };
            head.Children.Add(grip);
        }else head.Children.Add(label);
        view.Children.Add(head);view.Children.Add(Divider());
    }
    readonly HashSet<Window> detached=new HashSet<Window>();
    bool positioning,positionQueued;
    void QueuePanelLayout(){
        if(positioning || positionQueued)return;
        positionQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
            positionQueued=false;PlacePanels();
        }));
    }
    void AnchorPanel(Window panel){
        panel.WindowStartupLocation=WindowStartupLocation.Manual;
        panel.SourceInitialized+=delegate{PlacePanels();QueuePanelLayout();};
        panel.Loaded+=delegate{PlacePanels();};
        panel.SizeChanged+=delegate{QueuePanelLayout();};
        panel.LocationChanged+=delegate{if(panel==settings && detached.Contains(panel) && picker!=null)PlacePanels();};
        panel.Closed+=delegate{detached.Remove(panel);QueuePanelLayout();};
    }
    void PlacePanels(){
        if(positioning || (detail==null && settings==null))return;
        bool followDraggedSettings=settings!=null && detached.Contains(settings);
        var panels=new[]{detail,settings,followDraggedSettings?null:picker}.Where(p=>p!=null && new WindowInteropHelper(p).Handle!=IntPtr.Zero).ToArray();
        if(panels.Length==0)return;
        Bounds anchor;
        var tileHandle=new WindowInteropHelper(panelsAtFloat && floatWindow.IsVisible?floatWindow:this).Handle;
        if(tileHandle==IntPtr.Zero || !GetWindowRect(tileHandle,out anchor))return;
        positioning=true;
        try{
            var screen=System.Windows.Forms.Screen.FromHandle(tileHandle);
            var area=screen.WorkingArea;
            var src=HwndSource.FromHwnd(tileHandle);
            double dx=src.CompositionTarget.TransformToDevice.M11,dy=src.CompositionTarget.TransformToDevice.M22;
            int gap=(int)Math.Ceiling(8*dx),margin=gap;
            int left=area.Left+margin,right=area.Right-margin,top=area.Top+margin,bottom=area.Bottom-margin;
            bool above=anchor.T>screen.Bounds.Top+screen.Bounds.Height/2;
            int edge=above?Math.Min(bottom,anchor.T-gap):Math.Max(top,anchor.B+gap);
            int room=Math.Max(1,above?edge-top:bottom-edge);
            int width=right-left;
            var columns=new List<List<Window>>();
            Func<Window,int> preferred=p=>p==detail?(english?470:410):p==settings?(english?600:480):(english?310:276);
            int span=0;
            foreach(var panel in panels){
                int pixels=Math.Min(width,(int)Math.Ceiling(preferred(panel)*dx));
                if(columns.Count==0 || span+gap+pixels<=width){
                    span+=pixels+(columns.Count==0?0:gap);columns.Add(new List<Window>());
                }else{
                    int prior=Math.Min(width,(int)Math.Ceiling(columns.Last().Max(preferred)*dx));
                    span+=Math.Max(0,pixels-prior);
                }
                columns.Last().Add(panel);
            }
            int end=Math.Min(right,Math.Max(left+span,anchor.R));
            int settingsTop=edge;
            foreach(var column in columns){
                int cursor=edge, limit=Math.Max(1,(room-gap*(column.Count-1))/column.Count);
                int columnWidth=0;
                foreach(var panel in column){
                    panel.Width=Math.Min(preferred(panel),Math.Max(1,width/dx));
                    panel.MaxHeight=limit/dy;
                    panel.UpdateLayout();panel.Measure(new Size(panel.Width,panel.MaxHeight));
                    int w=(int)Math.Ceiling(panel.Width*dx),h=Math.Min(limit,(int)Math.Ceiling(panel.DesiredSize.Height*dy));
                    columnWidth=Math.Max(columnWidth,w);
                    int x=end-w,y=above?cursor-h:cursor;
                    if(panel==picker && column.Count==1)y=Math.Max(top,Math.Min(settingsTop,(above?edge:bottom)-h));
                    if(panel==settings)settingsTop=y;
                    var hwnd=new WindowInteropHelper(panel).Handle;Bounds existing;
                    if(!detached.Contains(panel) && GetWindowRect(hwnd,out existing) && (existing.L!=x || existing.T!=y))
                        SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x15);
                    cursor+=above?-(h+gap):h+gap;
                }
                end-=columnWidth+gap;
            }
            if(followDraggedSettings && picker!=null)PlacePickerAtSettings();
        }finally{positioning=false;}
    }
    static TextBlock MenuGlyph(string glyph){
        return new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),
            FontSize=15,Effect=null,VerticalAlignment=VerticalAlignment.Center};
    }
    static FrameworkElement VisibilityGlyph(bool hide){
        var outline=new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M2,12 Q6,5.5 12,5.5 Q18,5.5 22,12 Q18,18.5 12,18.5 Q6,18.5 2,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12 Z"+(hide?" M3,3 L21,21":"")),
            StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        outline.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Ink");
        var canvas=new Canvas{Width=24,Height=24};canvas.Children.Add(outline);
        return new Viewbox{Child=canvas,Width=17,Height=17,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
    }
    void OpenTileMenu(){
        if(flyout!=null){flyout.Close();}
        MarkMenuState();
        var menu=GlassWindow(T("磁贴菜单"),192);flyout=menu; menuOpen=true;
        menu.WindowStartupLocation=WindowStartupLocation.Manual;
        var frame=Frame();menuFrame=frame;menu.Content=frame;
        var list=new StackPanel{Focusable=true,FocusVisualStyle=null};frame.Child=list;
        var material=new GlassBackdrop(menu,()=>new[]{frame},()=>PanelCorner,()=>prefs.WindowFrost??prefs.Frost);menuBlur=material;
        string[] glyphs={"\uE8A7","\uE922","\uE921","\uE8A5",null,"\uE713"};
        for(int i=0;i<actions.MenuItems.Count;i++){
            var entry=actions.MenuItems[i];
            var button=new Button();
            button.SetResourceReference(StyleProperty,"FlyoutRow");
            if(i==1 || i==5)button.Tag="GroupStart";
            var row=new DockPanel();
            var icon=new Border{Width=28,Child=i==4?VisibilityGlyph(IsVisible):MenuGlyph(glyphs[i])};
            DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
            if(entry.Checked){
                var check=MenuGlyph("\uE73E");check.FontSize=12;
                DockPanel.SetDock(check,Dock.Right);row.Children.Add(check);
            }
            row.Children.Add(new TextBlock{Text=entry.Text,FontSize=13,Effect=null,VerticalAlignment=VerticalAlignment.Center});
            AutomationProperties.SetName(button,entry.Text);
            button.Content=row;
            button.Click+=delegate{menu.Close();entry.PerformClick();};
            list.Children.Add(button);
        }
        menu.PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
            var key=e.Key;
            int count=list.Children.Count;
            int index=list.Children.IndexOf(System.Windows.Input.Keyboard.FocusedElement as UIElement);
            if(key==System.Windows.Input.Key.Down)index=(index+1)%count;
            else if(key==System.Windows.Input.Key.Up)index=index<=0?count-1:index-1;
            else if(key==System.Windows.Input.Key.Home)index=0;
            else if(key==System.Windows.Input.Key.End)index=count-1;
            else return;
            e.Handled=true;list.Children[index].Focus();
        };
        var pt=System.Windows.Forms.Cursor.Position;
        var area=System.Windows.Forms.Screen.FromPoint(pt).WorkingArea;
        menu.SourceInitialized+=delegate{
            var src=(HwndSource)PresentationSource.FromVisual(menu);var scale=src.CompositionTarget.TransformFromDevice;
            menu.Measure(new Size(menu.Width,double.PositiveInfinity));
            menu.Left=Math.Max(area.Left*scale.M11,Math.Min(pt.X*scale.M11,area.Right*scale.M11-menu.Width));
            menu.Top=Math.Max(area.Top*scale.M22,Math.Min(pt.Y*scale.M22,area.Bottom*scale.M22-menu.DesiredSize.Height));
        };
        menu.Closed+=delegate{flyout=null;menuFrame=null;menuBlur=null;menuOpen=false;UpdateOutsideClicks();};
        menu.Deactivated+=delegate{if(menu.IsVisible)menu.Dispatcher.BeginInvoke(new Action(()=>{if(menu.IsVisible&&!menu.IsActive)menu.Close();}));};
        menu.Show();SetForegroundWindow(new WindowInteropHelper(menu).Handle);menu.Activate();
        UpdateOutsideClicks();
        list.Focus();
    }
    static Button ButtonFor(string label,Action act){
        var b=new Button{Content=label,Padding=new Thickness(8,4,8,4),MinHeight=28,Margin=new Thickness(1)};
        b.Click+=delegate{act();};return b;
    }
    static Border Divider(){
        var line=new Border{Height=1,Margin=new Thickness(2,3,2,3),Opacity=.5};
        line.SetResourceReference(Border.BackgroundProperty,"ControlEdge");return line;
    }
    static Button ActionRow(string label,string glyph,Action act){
        var button=ButtonFor(label,act);button.SetResourceReference(StyleProperty,"FlyoutRow");
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        var icon=MenuGlyph(glyph);icon.Width=28;row.Children.Add(icon);
        row.Children.Add(new TextBlock{Text=label,FontSize=13,VerticalAlignment=VerticalAlignment.Center});
        AutomationProperties.SetName(button,label);button.Content=row;return button;
    }
    static Window Panel(string title,int width){return new Window{Title=title,Width=width,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.85,Background=Paint("#F2F6FA"),WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true};}
    UIElement DetailHeaderTools(){
        var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var pin=new System.Windows.Controls.Primitives.ToggleButton{Width=28,Height=28,IsChecked=detail.Topmost,ToolTip=T("置顶详情，点击其他地方时保持打开")};
        pin.SetResourceReference(StyleProperty,"DetailPin");
        AutomationProperties.SetName(pin,T("置顶详情"));
        pin.Checked+=delegate{detail.Topmost=true;pin.ToolTip=T("取消置顶，恢复点外关闭");UpdateOutsideClicks();};
        pin.Unchecked+=delegate{detail.Topmost=false;pin.ToolTip=T("置顶详情，点击其他地方时保持打开");UpdateOutsideClicks();};
        tools.Children.Add(pin);
        updatedLabel=new TextBlock{FontSize=12,Margin=new Thickness(4,0,5,0),
            VerticalAlignment=VerticalAlignment.Center,ToolTip=T("当前账号中最近一次成功读取额度的本地时间")};
        tools.Children.Add(updatedLabel);
        refreshButton=ButtonFor("",RefreshAll);
        refreshButton.Content=new TextBlock{Text="\uE72C",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=15};
        refreshButton.ToolTip=T("刷新全部账号");
        System.Windows.Automation.AutomationProperties.SetName(refreshButton,T("刷新全部账号"));
        tools.Children.Add(refreshButton);
        return tools;
    }
    void UpdateRefreshHeader(){
        if(updatedLabel==null)return;
        var latest=samples.Values.Where(v=>v.ok).Select(v=>(DateTime?)v.At).Max();
        bool refreshing=busy.Count>0;
        string time=latest.HasValue?latest.Value.ToLocalTime().ToString("HH:mm:ss"):"—";
        updatedLabel.Text=(refreshing?T("刷新中 "):T("更新时间 "))+time;
        refreshButton.IsEnabled=!refreshing && prefs.Accounts.Any(p=>!logging.Contains(p.Id));
        refreshButton.Opacity=refreshButton.IsEnabled?1:.55;
    }
    void Details(){
        if(detail==null){
            detail=GlassWindow(T("全部账号额度"),english?470:410);detail.Topmost=false;AnchorPanel(detail);detailFrame=Frame();detail.Content=detailFrame;
            detailBlur=new GlassBackdrop(detail,()=>new[]{detailFrame},()=>PanelCorner,()=>prefs.WindowFrost??prefs.Frost);
            BuildDetailBody();
            detail.Closed+=delegate{detail=null;detailFrame=null;detailBlur=null;detailScroll=null;updatedLabel=null;refreshButton=null;UpdateOutsideClicks();};
        }
        DetailContent();detail.Show();PlacePanels();detail.Activate();UpdateOutsideClicks();
    }
    void BuildDetailBody(){
            var body=new DockPanel{Margin=new Thickness(7)};
            var head=new StackPanel();Header(head,T("全部账号额度"),detail,DetailHeaderTools());DockPanel.SetDock(head,Dock.Top);body.Children.Add(head);
            var settingsEntry=ActionRow(T("设置"),"\uE713",Settings);settingsEntry.Tag="GroupStart";DockPanel.SetDock(settingsEntry,Dock.Bottom);body.Children.Add(settingsEntry);
            detailScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};body.Children.Add(detailScroll);detailFrame.Child=body;
    }
    static void Line(StackPanel s,string msg,double size){s.Children.Add(new TextBlock{Text=msg,FontSize=size,FontWeight=size>=15?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,3,4,3)});}
    static void DetailRow(StackPanel view,string label,string value){
        var row=new Grid{Margin=new Thickness(4,3,4,3)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        row.Children.Add(new TextBlock{Text=label,FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,10,0)});
        var result=new TextBlock{Text=value,FontSize=13,FontWeight=FontWeights.SemiBold};
        Grid.SetColumn(result,1);row.Children.Add(result);view.Children.Add(row);
    }
    void DetailContent(){
        if(detailScroll==null)return;
        UpdateRefreshHeader();
        var offset=detailScroll.VerticalOffset;var view=new StackPanel();
        if(prefs.Accounts.Count==0)Line(view,T("暂无账号，可在设置中添加。"),13);
        foreach(var p in prefs.Accounts){
        if(view.Children.Count>0)view.Children.Add(Divider());
        Line(view,p.Label,15);var v=Current(p);
        if(v==null){Reading raw; Line(view,samples.TryGetValue(p.Id,out raw)&&!raw.ok?T(raw.error??"读取失败"):T("等待最新额度"),13);}
        else{
            DetailRow(view,T("可用重置次数"),v.count.HasValue?v.count.ToString():T("未知"));
            string expiry=T("未知");
            if(v.count==0)expiry=T("无可用重置");
            else if(v.earliestExpiry.HasValue && v.earliestExpiry.Value>0 && v.earliestExpiry.Value<253402300799L)
                expiry=DateTimeOffset.FromUnixTimeSeconds(v.earliestExpiry.Value).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
            else if(v.expiryComplete)expiry=T("无到期时间");
            DetailRow(view,v.earliestExpiry.HasValue&&!v.expiryComplete?T("已知最早到期"):T("重置次数最早到期"),expiry);
            foreach(var b in v.windows??new Bucket[0]){
                DetailRow(view,BucketName(b.name),T("剩余 ")+Percent(b.remaining));
                if(b.resetsAt.HasValue && b.resetsAt>0 && b.resetsAt<253402300799L){
                    var when=DateTimeOffset.FromUnixTimeSeconds(b.resetsAt.Value);var left=when-DateTimeOffset.UtcNow;
                    Line(view,when.LocalDateTime.ToString("MM-dd HH:mm")+T(" 重置 · ")+(left.TotalSeconds<=0?T("等待更新"):String.Format(T("还有 {0}小时{1}分"),(int)left.TotalHours,left.Minutes)),12);
                }
            }

        }
        }
        detailScroll.Content=view;detailScroll.ScrollToVerticalOffset(offset);
    }
    void Settings(){
        if(settings!=null){settings.Activate();return;} settings=GlassWindow(T("额度磁贴设置"),english?600:480);AnchorPanel(settings);
        settingsFrame=Frame(); settings.Content=settingsFrame;
        settingsBlur=new GlassBackdrop(settings,()=>new[]{settingsFrame},()=>PanelCorner,()=>prefs.WindowFrost??prefs.Frost);
        settings.Closed+=delegate{FlushAppearance();settings=null;settingsFrame=null;settingsBlur=null;sunButton=null;moonButton=null;followTheme=null;swatch=null;colorCode=null;UpdateOutsideClicks();}; SettingsContent();settings.Show();PlacePanels();settings.Activate();UpdateOutsideClicks();
    }
    string status="";object[] statusArgs=new object[0];
    void SetStatus(string key,params object[] args){status=key;statusArgs=args;}
    static TextBox RemarkRow(StackPanel view,string label,string value,UIElement commands){
        var row=new Grid{Margin=new Thickness(2,2,0,2)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MaxWidth=132});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        if(label!=null)row.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center});
        var note=new TextBox{Text=value,MaxLength=36,MinHeight=26,VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(note,label??T("账号备注"));
        Grid.SetColumn(note,1);row.Children.Add(note);
        Grid.SetColumn(commands,2);row.Children.Add(commands);
        view.Children.Add(row);return note;
    }
    void SettingsContent(){
        if(settings==null)return;var view=new StackPanel{Margin=new Thickness(7)};Header(view,T("额度卡片设置"),settings,ThemeTools());
        view.Children.Add(AccentControl());
        view.Children.Add(LanguageControl());
        if(demoMode)Line(view,T("示例数据 · 不连接账号或服务"),12);
        view.Children.Add(Divider());Line(view,T("悬浮窗"),15);
        view.Children.Add(FloatStyleControl());
        AddSlider(view,T("大小"),prefs.FloatScale.Value,60,200,value=>prefs.FloatScale=value,"%",T("悬浮窗大小"));
        AddSlider(view,T("字号"),prefs.FloatSize.Value,9,20,value=>prefs.FloatSize=value,"",T("悬浮窗字号"));
        AddSlider(view,T("透明度"),100-prefs.FloatTint.Value,0,100,value=>prefs.FloatTint=100-value,"%",T("悬浮窗透明度"));
        AddSlider(view,T("毛玻璃"),prefs.FloatFrost.Value,0,100,value=>prefs.FloatFrost=value,"%",T("悬浮窗毛玻璃"));
        AddSlider(view,T("圆角"),prefs.FloatRadius.Value,0,40,value=>prefs.FloatRadius=value,"",T("悬浮窗圆角"));
        view.Children.Add(Divider());Line(view,T("任务栏磁贴"),15);
        view.Children.Add(MonitorControl());
        view.Children.Add(TileStyleControl());
        AddSlider(view,T("字号"),prefs.Size,9,24,value=>prefs.Size=value,"",T("任务栏磁贴字号"));
        AddSlider(view,T("透明度"),100-prefs.Tint,0,100,value=>prefs.Tint=100-value,"%",T("任务栏磁贴透明度"));
        AddSlider(view,T("毛玻璃"),prefs.Frost,0,100,value=>prefs.Frost=value,"%",T("任务栏磁贴毛玻璃"));
        AddSlider(view,T("圆角"),prefs.Radius,0,18,value=>prefs.Radius=value,"",T("任务栏磁贴圆角"));
        AddSlider(view,T("块间距"),prefs.Gap,0,24,value=>prefs.Gap=value,"",T("任务栏磁贴块间距"));
        view.Children.Add(Divider());Line(view,T("窗口"),15);
        AddSlider(view,T("透明度"),100-prefs.WindowTint.Value,0,100,value=>prefs.WindowTint=100-value,"%",T("窗口透明度"));
        AddSlider(view,T("毛玻璃"),prefs.WindowFrost.Value,0,100,value=>prefs.WindowFrost=value,"%",T("窗口毛玻璃"));
        var borders=new CheckBox{Content=T("显示边框"),IsChecked=prefs.ShowBorder,Margin=new Thickness(2,8,2,10)};
        borders.Click+=delegate{prefs.ShowBorder=borders.IsChecked==true;RefreshGlass();Save();};
        view.Children.Add(borders);
        view.Children.Add(Divider());Line(view,T("账号"),15);
        foreach(var item in prefs.Accounts.ToArray()){
            var p=item;
            var commands=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(5,0,0,0)};
            var note=RemarkRow(view,null,p.Label,commands);note.Tag=p.Id;
            commands.Children.Add(ButtonFor(T("保存"),()=>{if(note.Text.Trim().Length>0){p.Label=note.Text.Trim();Changed();}}));
            commands.Children.Add(ButtonFor("↑",()=>{int i=prefs.Accounts.IndexOf(p);if(i>0){prefs.Accounts.RemoveAt(i);prefs.Accounts.Insert(i-1,p);Changed();}}));
            commands.Children.Add(ButtonFor(T("登录"),()=>Login(p)));
            commands.Children.Add(ButtonFor(T("移除"),()=>{if(logging.Contains(p.Id)||busy.Contains(p.Id)){SetStatus("请在当前操作结束后移除");SettingsContent();return;}if(!ConfirmRemoval(p))return;
                var auth=Path.Combine(Data,"profiles",Guid.Parse(p.Id).ToString(),"auth.json");try{if(!demoMode)File.Delete(auth);}catch(DirectoryNotFoundException){}catch(IOException){SetStatus("凭据正在使用，请稍后移除");SettingsContent();return;}catch(UnauthorizedAccessException){SetStatus("无法清除该磁贴账号的凭据");SettingsContent();return;}
                prefs.Accounts.Remove(p);samples.Remove(p.Id);DetailContent();Changed();}));
        }
        var addActions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(5,0,0,0)};
        var name=RemarkRow(view,T("新账号备注"),"",addActions);name.Tag="new-account";
        addActions.Children.Add(ActionRow(T("添加账号并网页登录"),"\uE710",()=>{var label=name.Text.Trim();if(label.Length==0){SetStatus("请填写新账号备注");SettingsContent();return;}
            var p=new Profile{Id=Guid.NewGuid().ToString(),Label=label};prefs.Accounts.Add(p);Changed();Login(p);}));
        if(status.Length>0)Line(view,T(status,statusArgs),13);
        var exit=ActionRow(T("退出磁贴"),"\uE7E8",()=>Application.Current.Shutdown());exit.Tag="GroupStart";view.Children.Add(exit);
        settingsFrame.Child=new ScrollViewer{Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
    void FlushAppearance(){
        if(!saveAppearance.IsEnabled)return;
        saveAppearance.Stop();
        Save();
    }
    void AddSlider(StackPanel view,string title,int value,int minimum,int maximum,Action<int> change,string unit="",string automationName=null){
        var row=new DockPanel{Margin=new Thickness(2,7,2,3)};
        var label=new TextBlock{Text=title,Width=english?110:66,VerticalAlignment=VerticalAlignment.Center};
        var number=new TextBlock{Text=value+unit,Width=44,TextAlignment=TextAlignment.Right};
        DockPanel.SetDock(number,Dock.Right);
        row.Children.Add(label);
        row.Children.Add(number);
        var slider=new Slider{Minimum=minimum,Maximum=maximum,Value=value,TickFrequency=1,
            SmallChange=1,LargeChange=4,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true};
        System.Windows.Automation.AutomationProperties.SetName(slider,automationName??title);
        slider.ValueChanged+=delegate{
            int next=(int)Math.Round(slider.Value);
            change(next);
            number.Text=next+unit;
            RefreshGlass();
            saveAppearance.Stop();
            saveAppearance.Start();
        };
        row.Children.Add(slider);
        view.Children.Add(row);
    }
    void Changed(){Save();RenderTiles();SettingsContent();Locate(true);}
    async Task<Reading> Invoke(string command,Profile p){
        return await Task.Run(()=>{try{
            string node=FindNode();if(node==null)return new Reading{error="未找到 Node.js，请安装 Node.js 18 或更高版本。"};
            if(!File.Exists(Path.Combine(Bin,"backend.cjs")))return new Reading{error="未找到 backend.cjs，请保留完整程序目录。"};
            var start=new ProcessStartInfo(node,"\""+Path.Combine(Bin,"backend.cjs")+"\" "+command+" "+Guid.Parse(p.Id).ToString()){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=System.Text.Encoding.UTF8,WorkingDirectory=Bin};
                        start.EnvironmentVariables["LOCALAPPDATA"]=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string cliHint=Path.Combine(Bin,"codex-path.txt");
            if(File.Exists(cliHint)){
                string cli=File.ReadAllText(cliHint).Trim();
                if(File.Exists(cli))start.EnvironmentVariables["CODEX_CLI"]=cli;
            }
            using(var proc=Process.Start(start)){
                var output=proc.StandardOutput.ReadToEndAsync();
                if(!proc.WaitForExit(command=="login"?360000:45000)){proc.Kill();return new Reading{error="操作超时，请重试"};}
                return new JavaScriptSerializer().Deserialize<Reading>(output.Result.TrimStart((char)0xFEFF))??new Reading{error="没有返回数据"};
            }
        }catch{return new Reading{error="无法连接额度服务，请重试"};}});
    }
    async void Login(Profile p){
        if(demoMode){SetStatus("演示模式不会打开网页登录");SettingsContent();return;}
        if(busy.Contains(p.Id)){SetStatus("正在刷新此账号，请稍后登录");SettingsContent();return;}
        if(logging.Count>0){SetStatus("请先完成已打开的网页登录");SettingsContent();return;}
        logging.Add(p.Id);samples.Remove(p.Id);RenderTiles();SetStatus("正在为 {0} 打开独立网页登录",p.Label);SettingsContent();
        var v=await Invoke("login",p);logging.Remove(p.Id);if(v.ok)SetStatus("已登录 {0}",p.Label);else SetStatus(v.error??"登录失败");SettingsContent();Read(p);
    }
    async void Read(Profile p){
        if(demoMode){RefreshAll();return;}
        if(logging.Contains(p.Id)||!busy.Add(p.Id))return;
        UpdateRefreshHeader();
        await reads.WaitAsync(); Reading v;
        try { v=await Invoke("read",p); } finally { reads.Release();busy.Remove(p.Id); }
        if(!prefs.Accounts.Contains(p)||logging.Contains(p.Id))return;
        v.At=DateTime.UtcNow;samples[p.Id]=v;RenderTiles();DetailContent();
    }
    void RefreshAll(){if(demoMode){LoadDemoSamples();RenderTiles();DetailContent();return;}foreach(var p in prefs.Accounts.ToArray())Read(p);}
    [STAThread] public static void Main(string[] args){
        bool demo=args.Contains("--demo");
        bool first;using(var mutex=new Mutex(true,@"Local\CodexTaskbarGlass-v1"+(demo?"-demo":""),out first)){
            if(!first)return;var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};var tile=new Tile(demo);
            if(args.Contains("--english"))tile.SetLanguage("en");else if(args.Contains("--chinese"))tile.SetLanguage("zh-CN");
            app.Run(tile);GC.KeepAlive(mutex);
        }
    }
}














