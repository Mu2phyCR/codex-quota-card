$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,System.Windows.Forms,System.Drawing
$base=Split-Path $PSScriptRoot
$out=Join-Path $base 'docs\assets'
[IO.Directory]::CreateDirectory($out)|Out-Null
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $base 'CodexQuotaTile.exe'))
$type=$asm.GetType('Tile');$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$config=Join-Path $env:TEMP ('quota-showcase-'+[guid]::NewGuid()+'.json')
[IO.File]::WriteAllText($config,'{"Accounts":[],"Floating":true,"FloatX":650,"FloatY":350,"FollowSystemTheme":false,"ManualLight":false,"Tint":85,"Frost":65,"DarkAccentHex":"#478EB4"}')
$type.GetField('DemoConfig','Static,NonPublic').SetValue($null,$config)
$tile=[Activator]::CreateInstance($type,[object[]]@($true))
function Field($n){$type.GetField($n,$flags).GetValue($tile)}
function Call($n,$a=@()){$type.GetMethod($n,$flags).Invoke($tile,$a)}
function Pump($ms=100){$frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds($ms);$timer.Add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)}
function Shot($name,$window){
 $window.UpdateLayout();$w=[int][math]::Ceiling($window.ActualWidth);$h=[int][math]::Ceiling($window.ActualHeight)
 $visual=[Windows.Media.DrawingVisual]::new();$dc=$visual.RenderOpen()
 $dc.DrawRectangle([Windows.Media.BrushConverter]::new().ConvertFromString('#152131'),$null,[Windows.Rect]::new(0,0,$w+24,$h+24))
 $dc.DrawRectangle([Windows.Media.VisualBrush]::new($window.Content),$null,[Windows.Rect]::new(12,12,$w,$h));$dc.Close()
 $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new(($w+24)*2,($h+24)*2,192,192,[Windows.Media.PixelFormats]::Pbgra32);$bmp.Render($visual)
 $enc=[Windows.Media.Imaging.PngBitmapEncoder]::new();$enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
 $file=[IO.File]::Create((Join-Path $out ($name+'.png')));try{$enc.Save($file)}finally{$file.Dispose()}
}
function Walk($n){if(!$n){return};$n;for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($n);$i++){Walk ([Windows.Media.VisualTreeHelper]::GetChild($n,$i))}}
try{
 $tile.Show();Pump;Call Settings;Call StopOutsideClicks
 foreach($lang in 'en','zh-CN'){
  Call SetLanguage @($lang);Call StopOutsideClicks;Call Settings;Call StopOutsideClicks;Call Details;Call StopOutsideClicks
  (Field detail).Topmost=$true;Pump
  Shot ($lang+'-settings') (Field settings);Shot ($lang+'-detail') (Field detail)
  $script:promptSeen=$false;$script:promptFailure=$null
  $timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds(100)
  $timer.Add_Tick({
   $timer.Stop()
   try{
    $dialog=@((Field settings).OwnedWindows)[0]
    $texts=@(Walk $dialog | Where-Object {$_ -is [Windows.Controls.TextBlock]}).Text -join ' '
    if(($lang -eq 'en' -and $texts -notlike '*Remove Studio*') -or ($lang -eq 'zh-CN' -and $texts -notlike '*Studio*')){throw 'Removal prompt localization'}
    Shot ($lang+'-remove') $dialog;$script:promptSeen=$true
    $cancel=@(Walk $dialog | Where-Object {$_ -is [Windows.Controls.Button] -and $_.IsCancel})[0]
    $cancel.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
   }catch{$script:promptFailure=$_;if($dialog){$dialog.Close()}}
  });$timer.Start()
  $removed=Call ConfirmRemoval @((Field prefs).Accounts[0])
  if($removed -or !$script:promptSeen -or $script:promptFailure){throw ('Removal cancel check failed: '+$script:promptFailure)}
  (Field detail).Close()
 }
 Call SetLanguage @('en');Call StopOutsideClicks
 if(Field settings){(Field settings).Close()}
 foreach($mode in 0,1,2){Call SetTileMode @([int]$mode);Pump;Shot ('tile-'+$mode) $tile}
 $p=Field prefs;$p.DockEdge=$null
 foreach($style in 'liquid','ring'){$p.RingStyle=$style -eq 'ring';Call RenderFloat;Call PositionFloat;Pump;Shot ('float-'+$style) (Field floatWindow)}
 foreach($edge in 'right','bottom'){
  $p.DockEdge=$edge
  foreach($expanded in $false,$true){$type.GetField('hoverExpanded',$flags).SetValue($tile,$expanded);Call RenderFloat;Call PositionFloat;Pump;Shot ($edge+'-'+$expanded.ToString().ToLower()) (Field floatWindow)}
 }
 'PASS synthetic demo surfaces and bilingual removal cancel prompts'
}finally{$tile.Close()}
