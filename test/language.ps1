param([string]$RestartConfig)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,System.Windows.Forms,System.Drawing
$base=Split-Path $PSScriptRoot
$out=Join-Path $PSScriptRoot 'bilingual-20261205'
[IO.Directory]::CreateDirectory($out)|Out-Null
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $base 'CodexQuotaTile.exe'))
$type=$asm.GetType('Tile');$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$config=if($RestartConfig){$RestartConfig}else{Join-Path $env:TEMP ('quota-language-'+[guid]::NewGuid()+'.json')}
if(!$RestartConfig){[IO.File]::WriteAllText($config,'{"Accounts":[],"Floating":true,"FloatX":600,"FloatY":300,"Tint":85,"Frost":45}')}
$type.GetField('Config','Static,NonPublic').SetValue($null,$config)
$tile=[Activator]::CreateInstance($type)
function Field($key){$type.GetField($key,$flags).GetValue($tile)}
function Call($key,$a=@()){$type.GetMethod($key,$flags).Invoke($tile,$a)}
function Check($ok,$message){if(!$ok){throw $message}}
function Walk($node){
 if(!$node){return};$node
 for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node);$i++){Walk ([Windows.Media.VisualTreeHelper]::GetChild($node,$i))}
}
function Pump($ms=100){
 $frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds($ms)
 $timer.Add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Shot($key,$window){
 $window.UpdateLayout()
 $w=[int][math]::Ceiling($window.ActualWidth);$h=[int][math]::Ceiling($window.ActualHeight)
 $visual=[Windows.Media.DrawingVisual]::new();$dc=$visual.RenderOpen()
 $dc.DrawRectangle([Windows.Media.BrushConverter]::new().ConvertFromString('#152131'),$null,[Windows.Rect]::new(0,0,$w+24,$h+24))
 $dc.DrawRectangle([Windows.Media.VisualBrush]::new($window.Content),$null,[Windows.Rect]::new(12,12,$w,$h));$dc.Close()
 $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new(($w+24)*2,($h+24)*2,192,192,[Windows.Media.PixelFormats]::Pbgra32);$bmp.Render($visual)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
 $f=[IO.File]::Create((Join-Path $out ($key+'.png')));try{$encoder.Save($f)}finally{$f.Dispose()}
}
function EnglishOnly($window){
 $window.UpdateLayout();$bad=[Collections.Generic.List[string]]::new()
 foreach($node in @(Walk $window)){
  $strings=@()
  if($node -is [Windows.Controls.TextBlock]){$strings+=$node.Text}
  if($node -is [Windows.Controls.ContentControl] -and $node.Content -is [string]){$strings+=$node.Content}
  if($node -is [Windows.FrameworkElement] -and $node.ToolTip -is [string]){$strings+=$node.ToolTip}
  $strings+=[Windows.Automation.AutomationProperties]::GetName($node)
  foreach($s in $strings){if($s -and $s -match '[\u4e00-\u9fff]' -and $s -notin '简体中文','语言 / Language'){$bad.Add($s)}}
 }
 Check ($bad.Count -eq 0) ('Untranslated surface '+$window.Title+': '+($bad -join ' | '))
}
try{
 if($RestartConfig){
  Check ((Field prefs).Language -eq 'en' -and $tile.Title -eq 'Codex Quota Card') 'Language did not survive a fresh process'
  Check ((Field floatWindow).Title -eq 'Codex Quota Card — Floating') 'Floating title did not use persisted language'
  Check ((Field returnArrow).ToolTip -eq 'Restore floating window') 'Arrow tooltip did not use persisted language'
  'PASS fresh-process language persistence';return
 }
 $tile.Show();Call PrepareDemo;Call RenderTiles;Call PositionFloat;Call Settings;Call Details;Call ChooseAccent
 $prefs=Field prefs;$prefs.DockEdge=$null
 $notes=@((Field settingsFrame).Child.Content.Children | Where-Object {$_ -is [Windows.Controls.Grid]} | ForEach-Object {$_.Children | Where-Object {$_ -is [Windows.Controls.TextBox]}})
 $notes[0].Text='Unsaved studio label';$notes[-1].Text='New draft'
 $detail=Field detail;$detail.Topmost=$true
 $language=@(Walk (Field settings) | Where-Object {[Windows.Automation.AutomationProperties]::GetAutomationId($_) -eq 'language-en'})[0]
 $language.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent));Pump 150
 Check ($prefs.Language -eq 'en' -and $detail -eq (Field detail) -and $detail.Topmost) 'Live language switch / pinned detail'
 $notes=@((Field settingsFrame).Child.Content.Children | Where-Object {$_ -is [Windows.Controls.Grid]} | ForEach-Object {$_.Children | Where-Object {$_ -is [Windows.Controls.TextBox]}})
 Check ($notes[0].Text -eq 'Unsaved studio label' -and $notes[-1].Text -eq 'New draft') ('Language switch discarded drafts: '+($notes.Text -join ', '))
 foreach($key in 'settings','detail','picker','floatWindow'){EnglishOnly (Field $key);Shot ('en-'+$key) (Field $key)}
 Call OpenTileMenu;EnglishOnly (Field flyout);Shot en-menu (Field flyout);(Field flyout).Close()
 Check (((Field actions).MenuItems.Text -join ',') -eq 'Floating,Standard,Simple,Detailed,Hide,Settings') 'English tray menu'
 Call SetTileMode @([int]2)
 Check ((Field strip).Children[0].Child.Text -match 'Studio\s+Pro\s+64%.*2h 05m') 'English detailed tile/countdown'
 $v=(Field samples)[$prefs.Accounts[1].Id];$v.ok=$false;$v.error='该账号尚未登录，请先登录。';Call DetailContent
 EnglishOnly (Field detail)
 Check (((Field detailScroll).Content.Children.Text -join ' ') -like '*This account is not signed in*') 'Backend error translation'
 Call SetStatus @('请填写新账号备注',[object[]]@());Call SettingsContent;EnglishOnly (Field settings)
 Call SetLanguage @('zh-CN');Pump
 Check ((Field settings).Title -eq '额度磁贴设置' -and $prefs.Language -eq 'zh-CN') 'Switch back to Chinese'
 Check (((Field settingsFrame).Child.Content.Children.Text -join ' ') -like '*请填写新账号备注*') 'Status did not switch back'
 $v.ok=$true;Call SetStatus @('',[object[]]@());Call SettingsContent;Call DetailContent
 foreach($key in 'settings','detail','picker','floatWindow'){Shot ('zh-'+$key) (Field $key)}
 Call SetLanguage @('en')
 $saved=Get-Content -LiteralPath $config -Raw -Encoding UTF8 | ConvertFrom-Json
 Check ($saved.Language -eq 'en' -and $saved.Accounts[0].Label -eq 'Studio') 'Language persistence changed account labels'
 & powershell -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -RestartConfig $config
 if($LASTEXITCODE -ne 0){throw 'Restart child failed'}
 'PASS language controls, live surfaces, pinned window, draft labels, backend error, countdown, switch-back and persistence'
}finally{$tile.Close()}
