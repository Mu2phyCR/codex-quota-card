using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Forms=System.Windows.Forms;

public partial class Tile {
    string locatedScreen,monitorSignature;
    IntPtr locatedTaskbar;
    StackPanel monitorChoices;
    static string ResolveScreenId(string preferred,string primary,IEnumerable<string> available){
        return !String.IsNullOrEmpty(preferred)&&available.Contains(preferred)?preferred:primary;
    }
    Forms.Screen TileMonitor(){
        var screens=Forms.Screen.AllScreens;
        string id=ResolveScreenId(prefs.TaskbarScreen,Forms.Screen.PrimaryScreen.DeviceName,screens.Select(s=>s.DeviceName));
        return screens.First(s=>s.DeviceName==id);
    }
    IntPtr TaskbarForScreen(Forms.Screen screen){
        var primary=FindWindow("Shell_TrayWnd",null);
        if(primary!=IntPtr.Zero&&Forms.Screen.FromHandle(primary).DeviceName==screen.DeviceName)return primary;
        for(var other=FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Shell_SecondaryTrayWnd",null);other!=IntPtr.Zero;other=FindWindowEx(IntPtr.Zero,other,"Shell_SecondaryTrayWnd",null))
            if(Forms.Screen.FromHandle(other).DeviceName==screen.DeviceName)return other;
        return IntPtr.Zero;
    }
    void SetTaskbarScreen(string id){
        prefs.TaskbarScreen=String.IsNullOrEmpty(id)?null:id;Save();
        locatedScreen=null;Locate(true);UpdateLayout();Locate(false);RefreshMonitorChoices(true);
    }
    UIElement MonitorControl(){
        var row=new DockPanel{Margin=new Thickness(2,3,2,3)};
        row.Children.Add(new TextBlock{Text=T("显示器"),Width=english?110:66,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,5,0,0)});
        monitorChoices=new StackPanel();row.Children.Add(monitorChoices);RefreshMonitorChoices(true);return row;
    }
    void RefreshMonitorChoices(bool force=false){
        if(settings==null||monitorChoices==null)return;
        var screens=Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.DeviceName).ToArray();
        string signature=prefs.Language+"|"+prefs.TaskbarScreen+"|"+String.Join(";",screens.Select(s=>s.DeviceName+s.Bounds.ToString()+s.Primary));
        if(!force&&signature==monitorSignature)return;monitorSignature=signature;monitorChoices.Children.Clear();
        AddMonitorChoice(T("跟随主显示器"),null,true);
        foreach(var screen in screens){
            string name=screen.DeviceName.Replace(@"\\.\","")+" · "+screen.Bounds.Width+" × "+screen.Bounds.Height+(screen.Primary?" · "+T("主显示器"):"");
            AddMonitorChoice(name,screen.DeviceName,true);
        }
        if(!String.IsNullOrEmpty(prefs.TaskbarScreen)&&!screens.Any(s=>s.DeviceName==prefs.TaskbarScreen))AddMonitorChoice(T("已断开，暂用主显示器"),prefs.TaskbarScreen,false);
    }
    void AddMonitorChoice(string label,string id,bool enabled){
        string selected=id;
        var choice=new RadioButton{Content=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap},GroupName="TaskbarMonitor",MinHeight=28,HorizontalContentAlignment=HorizontalAlignment.Left,
            IsChecked=String.Equals(prefs.TaskbarScreen,id,StringComparison.Ordinal),IsEnabled=enabled,Tag=id??"",ToolTip=T("显示器断开时暂用主屏；未启用任务栏时显示在所选屏工作区底边。")};
        choice.SetResourceReference(StyleProperty,"ThemeSegment");AutomationProperties.SetName(choice,label);AutomationProperties.SetAutomationId(choice,"taskbar-monitor-"+(id??"primary"));
        choice.Click+=delegate{SetTaskbarScreen(selected);};monitorChoices.Children.Add(choice);
    }
}
