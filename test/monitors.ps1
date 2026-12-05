param([string]$RestartConfig,[string]$ExpectedScreen)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,System.Windows.Forms,System.Drawing
$asm=[Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $PSScriptRoot) 'CodexQuotaTile.exe'))
$type=$asm.GetType('Tile');$flags=[Reflection.BindingFlags]'Instance,NonPublic'
[IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'bilingual-20261205'))|Out-Null
$config=if($RestartConfig){$RestartConfig}else{Join-Path $env:TEMP ('quota-monitor-'+[guid]::NewGuid()+'.json')}
if(!$RestartConfig){[IO.File]::WriteAllText($config,'{"Accounts":[],"Floating":true,"FloatX":600,"FloatY":300,"Language":"en"}')}
$type.GetField('Config','Static,NonPublic').SetValue($null,$config)
$tile=[Activator]::CreateInstance($type)
function Field($n){$type.GetField($n,$flags).GetValue($tile)}
function Call($n,$a=@()){$type.GetMethod($n,$flags).Invoke($tile,$a)}
function Check($ok,$message){if(!$ok){throw $message}}
function Pump($ms){$frame=[Windows.Threading.DispatcherFrame]::new();$timer=[Windows.Threading.DispatcherTimer]::new();$timer.Interval=[TimeSpan]::FromMilliseconds($ms);$timer.Add_Tick({$timer.Stop();$frame.Continue=$false});$timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)}
function Box($window){
 $args=@(([Windows.Interop.WindowInteropHelper]::new($window)).Handle,[Activator]::CreateInstance($asm.GetType('Tile+Bounds')))
 [void]$type.GetMethod('GetWindowRect',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$args);return $args[1]
}
try{
 $tile.Show();Call Locate @($true);Pump 120
 if($RestartConfig){
  Check ((Field prefs).TaskbarScreen -eq $ExpectedScreen -and (Call TileMonitor).DeviceName -eq $ExpectedScreen) 'Monitor choice did not persist after restart'
  'PASS new-process monitor persistence';return
 }
 Call PrepareDemo;Call RenderTiles;Call Settings;Pump 150
 $fw=Field floatWindow;$floatBefore=Box $fw;$screens=[Windows.Forms.Screen]::AllScreens
 $results=@()
 foreach($screen in $screens){
  $choice=@((Field monitorChoices).Children | Where-Object {$_.Tag -eq $screen.DeviceName})[0]
  Check ($null -ne $choice) 'Monitor selection missing'
  $choice.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
  Pump 200;Call Locate @($true);Pump 100
  $box=Box $tile;$bounds=$screen.Bounds
  Check ($box.L -ge $bounds.Left -and $box.R -le $bounds.Right -and $box.T -ge $bounds.Top -and $box.B -le $bounds.Bottom) "Tile outside selected screen $($screen.DeviceName): $($box.L),$($box.T),$($box.R),$($box.B)"
  Check ((Call TileMonitor).DeviceName -eq $screen.DeviceName) 'Selection not applied'
  $f=Box $fw;Check ($f.L -eq $floatBefore.L -and $f.T -eq $floatBefore.T) 'Taskbar selection moved floating window'
  $results+=[pscustomobject]@{screen=$screen.DeviceName;taskbar=(Call TaskbarForScreen @($screen)).ToInt64();left=$box.L;top=$box.T;right=$box.R;bottom=$box.B;dpi=[Windows.Media.VisualTreeHelper]::GetDpi($tile).DpiScaleX}
 }
 $selected=$screens[-1].DeviceName
 Call LocateOnMonitor @($true,$screens[-1],[IntPtr]::Zero)
 $fallback=Box $tile
 Check ($fallback.B -eq $screens[-1].WorkingArea.Bottom -and $fallback.L -ge $screens[-1].WorkingArea.Left) 'No-taskbar work-area fallback'
 Call Locate @($true)
 if(Field settings){(Field settings).Close()}
 & powershell -NoProfile -ExecutionPolicy Bypass -STA -File $PSCommandPath -RestartConfig $config -ExpectedScreen $selected
 if($LASTEXITCODE -ne 0){throw 'Restart failed'}
 $resolve=$type.GetMethod('ResolveScreenId',[Reflection.BindingFlags]'Static,NonPublic')
 Check ($resolve.Invoke($null,@('secondary','primary',[string[]]@('primary'))) -eq 'primary') 'Disconnect fallback'
 Check ($resolve.Invoke($null,@('secondary','primary',[string[]]@('primary','secondary'))) -eq 'secondary') 'Reconnect selection'
 Call SetTaskbarScreen @('missing-test-display');Pump 100
 Check ((Call TileMonitor).Primary -and (Field prefs).TaskbarScreen -eq 'missing-test-display') 'Fallback must retain requested display'
 Call Settings;Check (@((Field monitorChoices).Children | Where-Object {!$_.IsEnabled -and $_.IsChecked}).Count -eq 1) 'Disconnected preference not shown'
 $results|ConvertTo-Json|Set-Content (Join-Path $PSScriptRoot 'bilingual-20261205\monitors.json') -Encoding UTF8
 $results|Format-Table
 'PASS actual monitor switching, screen bounds, floating independence, restart and disconnect/reconnect policy'
}finally{$tile.Close()}
