param([string]$Label='after',[switch]$Full,[switch]$MorphOnly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,System.Drawing,System.Windows.Forms
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class CompositeNative {
 [DllImport("dwmapi")] public static extern int DwmFlush();
 [DllImport("user32")] public static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
}
'@
$base=Split-Path $PSScriptRoot
$out=Join-Path $PSScriptRoot 'composited-mask-20261205'
[IO.Directory]::CreateDirectory($out)|Out-Null
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $base 'CodexQuotaTile.exe'))
$type=$asm.GetType('Tile');$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$config=Join-Path $env:TEMP ('quota-composite-'+[guid]::NewGuid()+'.json')
[IO.File]::WriteAllText($config,'{"Accounts":[],"Floating":true,"Tint":50,"Frost":80,"FloatX":500,"FloatY":350}')
$type.GetField('Config','Static,NonPublic').SetValue($null,$config)
$background=[Windows.Forms.Form]::new();$background.FormBorderStyle='None';$background.StartPosition='Manual';$background.Bounds=[Drawing.Rectangle]::new(350,200,800,700);$background.BackColor=[Drawing.Color]::White;$background.TopMost=$true;$background.ShowInTaskbar=$false
$tile=[Activator]::CreateInstance($type)
function Field($n){$type.GetField($n,$flags).GetValue($tile)}
function Call($n,$a=@()){$type.GetMethod($n,$flags).Invoke($tile,$a)}
function Pump($ms){
 $frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new()
 $timer.Interval=[TimeSpan]::FromMilliseconds($ms);$timer.Add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start()
 [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Capture($name,$window,$shape){
 $point=$window.PointToScreen([Windows.Point]::new(0,0));$dpi=[Windows.Media.VisualTreeHelper]::GetDpi($window)
 [void][CompositeNative]::DwmFlush()
 $margin=8
 $bitmap=[Drawing.Bitmap]::new([int][math]::Ceiling($window.ActualWidth*$dpi.DpiScaleX)+2*$margin,[int][math]::Ceiling($window.ActualHeight*$dpi.DpiScaleY)+2*$margin)
 try{
  $g=[Drawing.Graphics]::FromImage($bitmap);try{$g.CopyFromScreen([int]$point.X-$margin,[int]$point.Y-$margin,0,0,$bitmap.Size)}finally{$g.Dispose()}
  $bitmap.Save((Join-Path $out ($Label+'-'+$name+'-desktop.png')))
  $bad=0;$checked=0;$edge=[Windows.Media.Pen]::new([Windows.Media.Brushes]::Black,3)
  for($y=0;$y -lt $bitmap.Height;$y+=2){for($x=0;$x -lt $bitmap.Width;$x+=2){
   $logical=[Windows.Point]::new(($x-$margin)/$dpi.DpiScaleX,($y-$margin)/$dpi.DpiScaleY)
   if($shape.FillContains($logical) -or $shape.StrokeContains($edge,$logical)){continue}
   $checked++;$pixel=$bitmap.GetPixel($x,$y);$expected=$background.BackColor
   if([math]::Abs($pixel.R-$expected.R) -gt 3 -or [math]::Abs($pixel.G-$expected.G) -gt 3 -or [math]::Abs($pixel.B-$expected.B) -gt 3){$bad++;if($bad -le 4){"changed $name at $x,$y $pixel"}}
  }}
  "$name composited exterior: $bad changed pixels / $checked checked"
  if($bad){throw "$name actual desktop background is not transparent outside the silhouette"}
 }finally{$bitmap.Dispose()}
}
function CaptureFloat($name){
 Call PositionFloat;Pump 80;(Field foldTimer).Stop()
 # Keep the rendered edge state, but sample it away from OS edge indicators and unrelated overlays.
 [void][CompositeNative]::SetWindowPos(([Windows.Interop.WindowInteropHelper]::new($fw)).Handle,[IntPtr]::Zero,500,350,0,0,0x15)
 (Field floatBlur).Sync();Capture $name $fw (Call FloatBlurOutline)
}
function CapturePanel($name,$windowKey,$frameKey){
 $w=Field $windowKey;$w.Topmost=$true;$w.UpdateLayout();Pump 80
 $x=if($windowKey -eq 'picker'){1150}else{500}
 [void][CompositeNative]::SetWindowPos(([Windows.Interop.WindowInteropHelper]::new($w)).Handle,[IntPtr]::Zero,$x,250,0,0,0x15)
 $blurKey=if($windowKey -eq 'flyout'){'menuBlur'}else{$windowKey+'Blur'}
 (Field $blurKey).Sync()
 $frame=Field $frameKey;$origin=$frame.TranslatePoint([Windows.Point]::new(0,0),$w)
 $shape=[Windows.Media.RectangleGeometry]::new([Windows.Rect]::new($origin.X,$origin.Y,$frame.ActualWidth,$frame.ActualHeight),$frame.CornerRadius.TopLeft,$frame.CornerRadius.TopLeft)
 Capture $name $w $shape
}
try{
 $background.Show();$tile.Show();$prefs=Field prefs;$fw=Field floatWindow
 foreach($n in 1,89){$p=[Activator]::CreateInstance($asm.GetType('Profile'));$p.Id=[guid]::NewGuid().ToString();$p.Label="Sample $n";$prefs.Accounts.Add($p)}
 Call RenderFloat;Call PositionFloat;Pump 150
 if($MorphOnly){
  $background.Bounds=[Windows.Forms.Screen]::PrimaryScreen.Bounds
  $renderEvent=[Windows.Media.CompositionTarget].GetEvent('Rendering')
  $frameHandler=[Delegate]::CreateDelegate([EventHandler],$tile,$type.GetMethod('FoldFrame',$flags))
  foreach($edge in 'right','bottom'){
   $prefs.DockEdge=$null;Call RenderFloat;Call PositionFloat
   Call SetDockHint @($edge);Pump 260;Call StartDock @([Drawing.Point]::new(500,350))
   $renderEvent.RemoveEventHandler($null,$frameHandler);Call DrawFoldProgress @([double]0.5);CaptureFloat "$edge-dock-morph";Call FinishFold;Call PositionFloat
   Call ExpandFloat;$renderEvent.RemoveEventHandler($null,$frameHandler);Call DrawFoldProgress @([double]0.5);CaptureFloat "$edge-hover-morph";Call FinishFold;Call PositionFloat
   Call UndockFloat;$renderEvent.RemoveEventHandler($null,$frameHandler);Call DrawFoldProgress @([double]0.5);CaptureFloat "$edge-return-morph";Call FinishFold;Call PositionFloat
  }
  'PASS actual desktop transparency during vertical/horizontal dock, hover and return morphs'
  return
 }
 if($Full){
  $background.Bounds=[Windows.Forms.Screen]::PrimaryScreen.Bounds
  foreach($light in $false,$true){
   $prefs.ManualLight=$light;Call ApplyTheme
   $tone=if($light){'light'}else{'dark'}
   $background.BackColor=if($light){[Drawing.Color]::FromArgb(20,20,20)}else{[Drawing.Color]::White}
   $background.Refresh();Pump 100
   $prefs.DockEdge=$null;Call RenderFloat;CaptureFloat "$tone-capsule"
   foreach($edge in 'left','right','top','bottom'){
    Call SetDockHint @($edge);Pump 260;CaptureFloat "$tone-hint-$edge";Call ClearDockHint;Call RenderFloat
   }
   foreach($edge in 'left','right','top','bottom'){
    $prefs.DockEdge=$edge;$type.GetField('hoverExpanded',$flags).SetValue($tile,$false);Call RenderFloat;CaptureFloat "$tone-$edge-hidden"
    Call ExpandFloat;Pump 130;(Field foldTimer).Stop();Pump 130;(Field foldTimer).Stop();Pump 150;(Field foldTimer).Stop();CaptureFloat "$tone-$edge-preview"
    Call CollapseFloat;Pump 400
   }
   $fw.Hide()
   Call Settings;CapturePanel "$tone-settings" settings settingsFrame
   Call ChooseAccent;CapturePanel "$tone-picker" picker pickerFrame;(Field picker).Close();(Field settings).Close()
   Call Details;CapturePanel "$tone-details" detail detailFrame;(Field detail).Close()
   Call OpenTileMenu;CapturePanel "$tone-menu" flyout menuFrame;(Field flyout).Close()
   $fw.Show()
  }
  foreach($size in 60,150,200){
   $prefs.FloatScale=$size;$prefs.DockEdge=$null;Call RenderFloat;Call SetDockHint @('right');Pump 260;CaptureFloat "scale-$size-separated-circle";Call ClearDockHint
  }
  'PASS actual desktop transparency: both themes, four edges, detached circles, panels and scaling'
  return
 }
 $capsule=Field capsule;$shape=Call FloatBlurOutline
 $point=$fw.PointToScreen([Windows.Point]::new(0,0));$dpi=[Windows.Media.VisualTreeHelper]::GetDpi($fw)
 [void][CompositeNative]::DwmFlush()
 $bitmap=[Drawing.Bitmap]::new([int][math]::Ceiling($fw.ActualWidth*$dpi.DpiScaleX),[int][math]::Ceiling($fw.ActualHeight*$dpi.DpiScaleY))
 try{
  $g=[Drawing.Graphics]::FromImage($bitmap);try{$g.CopyFromScreen([int]$point.X,[int]$point.Y,0,0,$bitmap.Size)}finally{$g.Dispose()}
  $bitmap.Save((Join-Path $out ($Label+'-capsule-desktop.png')))
  $bad=0;$checked=0
  for($y=0;$y -lt $bitmap.Height;$y++){for($x=0;$x -lt $bitmap.Width;$x++){
   $logical=[Windows.Point]::new($x/$dpi.DpiScaleX,$y/$dpi.DpiScaleY)
   if($shape.FillContains($logical) -or $shape.StrokeContains([Windows.Media.Pen]::new([Windows.Media.Brushes]::Black,4),$logical)){continue}
   $checked++;$pixel=$bitmap.GetPixel($x,$y);if($pixel.R -lt 252 -or $pixel.G -lt 252 -or $pixel.B -lt 252){$bad++}
  }}
  "Composited exterior: $bad changed pixels / $checked checked"
  if($bad){throw 'Actual desktop background is not transparent outside the silhouette'}
 }finally{$bitmap.Dispose()}
}finally{$tile.Close();$background.Close();$background.Dispose()}
