using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

public partial class Tile {
    UIElement LanguageControl(){
        var row=new DockPanel{Margin=new Thickness(2,5,2,5)};
        row.Children.Add(new TextBlock{Text="语言 / Language",Width=110,VerticalAlignment=VerticalAlignment.Center});
        var choices=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(string language in new[]{"zh-CN","en"}){
            string selected=language;
            string caption=language=="en"?"English":"简体中文";
            var choice=new RadioButton{Content=new TextBlock{Text=caption},GroupName="Language",Width=88,Height=28,IsChecked=prefs.Language==language,HorizontalContentAlignment=HorizontalAlignment.Center};
            choice.SetResourceReference(StyleProperty,"ThemeSegment");
            AutomationProperties.SetAutomationId(choice,"language-"+language);AutomationProperties.SetName(choice,caption);
            choice.Click+=delegate{SetLanguage(selected);};choices.Children.Add(choice);
        }
        row.Children.Add(choices);return row;
    }
    static Dictionary<string,string> DraftLabels(Border frame){
        var result=new Dictionary<string,string>();
        var scroll=frame==null?null:frame.Child as ScrollViewer;var body=scroll==null?null:scroll.Content as StackPanel;
        if(body!=null)foreach(var row in body.Children.OfType<Grid>())foreach(var field in row.Children.OfType<TextBox>())if(field.Tag is string)result[(string)field.Tag]=field.Text;
        return result;
    }
    void SetLanguage(string language){
        language=language=="en"?"en":"zh-CN";
        if(prefs.Language==language)return;
        var drafts=DraftLabels(settingsFrame);
        double offset=settingsFrame!=null?((ScrollViewer)settingsFrame.Child).VerticalOffset:0;
        bool hadPicker=picker!=null,hadMenu=flyout!=null;
        if(hadPicker)picker.Close();if(hadMenu)flyout.Close();
        prefs.Language=language;english=language=="en";Save();
        Title=T("Codex 额度磁贴")+(demoMode?" · Demo":"");trayIcon.Text=T("Codex 额度磁贴");
        MarkMenuState();
        floatWindow.Title=T("Codex 额度浮窗")+(demoMode?" · Demo":"");
        returnArrow.ToolTip=T("展开浮窗");AutomationProperties.SetName(returnArrow,T("展开浮窗"));
        FinishFold();RenderTiles();
        if(settings!=null){
            settings.Title=T("额度磁贴设置");settings.Width=english?600:480;SettingsContent();
            var scroll=(ScrollViewer)settingsFrame.Child;
            foreach(var row in ((StackPanel)scroll.Content).Children.OfType<Grid>())foreach(var field in row.Children.OfType<TextBox>()){
                string draft;if(field.Tag is string&&drafts.TryGetValue((string)field.Tag,out draft))field.Text=draft;
            }
            scroll.ScrollToVerticalOffset(offset);
        }
        if(detail!=null){detail.Title=T("全部账号额度");detail.Width=english?470:410;BuildDetailBody();DetailContent();}
        if(hadPicker)ChooseAccent();if(hadMenu)OpenTileMenu();
        if(prefs.Floating)PositionFloat();PlacePanels();
    }
    bool ConfirmRemoval(Profile account){
        var dialog=GlassWindow(T("移除账号"),english?460:400);dialog.Owner=settings;dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var frame=Frame();dialog.Content=frame;
        var material=new GlassBackdrop(dialog,()=>new[]{frame},()=>PanelCorner,()=>prefs.WindowFrost??prefs.Frost);
        var body=new StackPanel{Margin=new Thickness(9)};Header(body,T("移除账号"),dialog);
        Line(body,T("从磁贴移除 {0} 并清除该磁贴的网页登录凭据？",account.Label),13);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
        var cancel=ButtonFor(T("取消"),()=>dialog.DialogResult=false);cancel.IsCancel=true;actions.Children.Add(cancel);
        actions.Children.Add(ButtonFor(T("移除"),()=>dialog.DialogResult=true));body.Children.Add(actions);frame.Child=body;
        bool confirmed=dialog.ShowDialog()==true;GC.KeepAlive(material);return confirmed;
    }
    static string FindNode(){
        string local=Path.Combine(Bin,"node.exe");if(File.Exists(local))return local;
        foreach(string folder in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)){
            string clean=folder.Trim().Trim('"');if(clean.Length==0)continue;
            try{string candidate=Path.Combine(clean,"node.exe");if(File.Exists(candidate))return candidate;}catch(ArgumentException){}
        }
        string standard=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
        return File.Exists(standard)?standard:null;
    }
    void PrepareDemo(){
        if(!File.Exists(SettingsPath)){prefs.Floating=true;prefs.FloatX=650;prefs.FloatY=350;prefs.Tint=78;prefs.Frost=65;prefs.DarkAccentHex="#478EB4";}
        prefs.Accounts=new List<Profile>{new Profile{Id="00000000-0000-4000-8000-000000000001",Label="Studio"},new Profile{Id="00000000-0000-4000-8000-000000000002",Label="Personal"}};
        LoadDemoSamples();
    }
    void LoadDemoSamples(){
        for(int i=0;i<prefs.Accounts.Count;i++){
            samples[prefs.Accounts[i].Id]=new Reading{ok=true,plan=i==0?"pro":"plus",count=i==0?3:0,expiryComplete=true,At=DateTime.UtcNow,
                earliestExpiry=i==0?(long?)DateTimeOffset.UtcNow.AddDays(6).ToUnixTimeSeconds():null,
                windows=new[]{new Bucket{name="5 小时",remaining=i==0?64:89,resetsAt=DateTimeOffset.UtcNow.AddMinutes(125+i*20).ToUnixTimeSeconds()},
                              new Bucket{name="7 天",remaining=i==0?38:72,resetsAt=DateTimeOffset.UtcNow.AddDays(3).ToUnixTimeSeconds()}}};
        }
    }
}
