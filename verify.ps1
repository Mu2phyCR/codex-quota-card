$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,UIAutomationClient
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'CodexQuotaTile.exe'))
$tmpRoot=Join-Path $env:TEMP ('tile-ui-test-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($tmpRoot) | Out-Null
$tmpConfig=Join-Path $tmpRoot 'tiles.json'
[IO.File]::WriteAllText($tmpConfig,'{"Accounts":[],"Vertical":true,"Size":12,"AccentHex":"#C68401"}')
$asm.GetType('Tile').GetField('Config',[Reflection.BindingFlags]'Static,NonPublic').SetValue($null,$tmpConfig)
$tile=[Activator]::CreateInstance($asm.GetType('Tile'))
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Field($key){$tile.GetType().GetField($key,$flags).GetValue($tile)}
function Call($key,$argsList){$tile.GetType().GetMethod($key,$flags).Invoke($tile,$argsList)}
$tile.Show()
$tile.UpdateLayout()
Call Locate @($true)
$strip=Field strip
$preferences=Field prefs
if($preferences.DarkAccentHex -ne '#C68401' -or $preferences.LightAccentHex -or $preferences.AccentHex){throw 'Legacy accent migration'}
if($preferences.Accounts.Count){throw 'Run in an empty test profile only'}
$sample=[Activator]::CreateInstance($asm.GetType('Profile'))
$sample.Id=[guid]::NewGuid().ToString();$sample.Label='测试甲'
$preferences.Accounts.Add($sample)
$sampleB=[Activator]::CreateInstance($asm.GetType('Profile'))
$sampleB.Id=[guid]::NewGuid().ToString();$sampleB.Label='测试乙'
$preferences.Accounts.Add($sampleB)
$v=[Activator]::CreateInstance($asm.GetType('Reading'))
$v.ok=$true;$v.At=[datetime]::UtcNow;$v.count=0
$b=[Activator]::CreateInstance($asm.GetType('Bucket'));$b.name='5 小时';$b.remaining=64;$b.resetsAt=[DateTimeOffset]::UtcNow.AddHours(2).ToUnixTimeSeconds()
$v.windows=@($b);(Field samples).Add($sample.Id,$v)
Call RenderTiles @()
if($strip.Children.Count -ne 2 -or $strip.Children[0].Child.Text -notlike '*64%* 0' -or $strip.Children[1].Child.Text -notlike '*—*'){throw 'tile rendering'}
$tile.UpdateLayout()
$width=[int][math]::Ceiling($strip.ActualWidth);$height=[int][math]::Ceiling($strip.ActualHeight)
if($width -gt 0 -and $height -gt 0){
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($strip)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $file=[IO.File]::Create((Join-Path $PSScriptRoot '横排样例.png'))
    try{$encoder.Save($file)}finally{$file.Dispose()}
}
if($strip.Orientation -ne 'Horizontal'){throw 'legacy layout migration'}
Call Details @()
if((Field updatedLabel).Text -ne ("更新时间 "+$v.At.ToLocalTime().ToString("HH:mm:ss")) -or !(Field refreshButton).IsEnabled){throw 'Summary refresh header'}
$settingsEntry=(Field detailFrame).Child.Children | Where-Object {$_ -is [Windows.Controls.Button] -and [Windows.Automation.AutomationProperties]::GetName($_) -eq '设置'}
$settingsEntry.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if(!(Field settings).IsVisible -or !(Field detail).IsVisible){throw 'Summary settings shortcut'}
(Field settings).Close()
$lines=($(foreach($item in (Field detailScroll).Content.Children){if($item -is [Windows.Controls.Grid]){$item.Children.Text}else{$item.Text}}) -join ' ')
if($lines -notlike '*还有*' -or $lines -notlike '*64%*' -or $lines -notlike '*测试乙*' -or $lines -notlike '*无可用重置*'){throw 'detail'}
(Field detail).Close()
$actions=Field actions
$tray=Field trayIcon
if(($actions.MenuItems.Text -join ',') -ne '浮窗,标准,简洁,详细,隐藏,设置' -or !$tray.Visible -or !$tray.Icon -or $tray.ContextMenu -ne $null){throw 'Notification menu registration'}
Call OpenTileMenu @()
$layoutRow=(Field menuFrame).Child.Children[1]
(Field flyout).UpdateLayout()
if($layoutRow.Template.FindName('Divider',$layoutRow).Visibility -ne 'Visible'){throw 'Missing separator after floating toggle'}
(Field menuFrame).Child.Children[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
Call MarkMenuState @()
$floatWindow=Field floatWindow
if(!$actions.MenuItems[0].Checked -or $actions.MenuItems[2].Checked -or !$actions.MenuItems[1].Checked -or !$tile.IsVisible -or !$floatWindow.IsVisible -or $tile.Content -ne (Field viewport) -or $floatWindow.Content -ne (Field capsule)){throw 'Floating window must coexist with standard tiles'}
$tile.UpdateLayout()
$items=Field floatItems
if($items.Children.Count -ne 2 -or $items.Children[0].Width -ne 50 -or [Windows.Automation.AutomationProperties]::GetName($items.Children[0]) -notlike '*64%'){throw 'Floating account indicators'}
$styles=(Call FloatStyleControl @()).Children[1].Children
$styles[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if(!(Get-Content -Encoding UTF8 -Raw $tmpConfig | ConvertFrom-Json).RingStyle){throw 'Ring style persistence'}
$styles[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if($preferences.RingStyle){throw 'Liquid style selection'}
function Pump-Float($ms){
    $frame=[Windows.Threading.DispatcherFrame]::new()
    $timer=[Windows.Threading.DispatcherTimer]::new([Windows.Threading.DispatcherPriority]::Normal)
    $timer.Interval=[TimeSpan]::FromMilliseconds($ms)
    $timer.Add_Tick({$timer.Stop();$frame.Continue=$false})
    $timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)
}
$area=[Windows.Forms.Screen]::PrimaryScreen.Bounds
$center=[Drawing.Point]::new(($area.Left+$area.Width/2),($area.Top+$area.Height/2))
foreach($edge in 'top','bottom','left','right'){
    $side=$edge -in 'left','right'
    $x=$center.X;$y=$center.Y
    switch($edge){
        'left'{$x=$area.Left-150}
        'right'{$x=$area.Right+150}
        'top'{$y=$area.Top-150}
        'bottom'{$y=$area.Bottom+150}
    }
    Call MoveFreeFloat @($center,$center)
    Call StartDock @($center)
    if($preferences.DockEdge -or (Field dockCandidate)){throw "Docking without an arrow"}
    Call MoveFreeFloat @($center,[Drawing.Point]::new($x,$y))
    if((Field dockCandidate) -ne $edge -or (Field dockHint).Visibility -ne 'Visible'){throw "Missing $edge arrow"}
    $tl=$floatWindow.PointToScreen([Windows.Point]::new(0,0))
    $br=$floatWindow.PointToScreen([Windows.Point]::new($floatWindow.ActualWidth,$floatWindow.ActualHeight))
    if($tl.X -lt $area.Left-1 -or $tl.Y -lt $area.Top-1 -or $br.X -gt $area.Right+1 -or $br.Y -gt $area.Bottom+1){throw "Clamping $edge failed"}
    Call StartDock @($center);Pump-Float 50
    if(!(Field dockClock).IsRunning -or (Field oldFace).Opacity -ge 1 -or (Field oldFace).Opacity -le 0){throw "Missing animated fold $edge"}
    Pump-Float 550
    if((Field dockClock).IsRunning -or $preferences.DockEdge -ne $edge -or $items.Children.Count -ne 2){throw "Fold completion $edge"}
    $orientation=if($side){'Vertical'}else{'Horizontal'}
    if($items.Orientation -ne $orientation -or $items.Children[0].ShowRailPercent -or $items.Children[0].HorizontalRail -eq $side){throw "Rail layout $edge"}
    Call ExpandFloat @();Pump-Float 420
    $arrow=Field returnArrow
    if(!(Field hoverExpanded) -or !$items.Children[0].ShowRailPercent -or $arrow.Visibility -ne 'Visible' -or $preferences.DockEdge -ne $edge){throw "Hover must preview bars on $edge"}
    $savedFloat=Get-Content -Raw -Encoding UTF8 $tmpConfig | ConvertFrom-Json
    if(!$savedFloat.Floating -or $savedFloat.DockEdge -ne $edge){throw 'Dock persistence'}
    $arrow.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    Pump-Float 600
    if($preferences.DockEdge -or $items.Children[0].Width -ne 50 -or $arrow.Visibility -ne 'Collapsed'){throw "Return button $edge"}
    $tl=$floatWindow.PointToScreen([Windows.Point]::new(0,0))
    $br=$floatWindow.PointToScreen([Windows.Point]::new($floatWindow.ActualWidth,$floatWindow.ActualHeight))
    $distance=switch($edge){'left'{$tl.X-$area.Left};'top'{$tl.Y-$area.Top};'right'{$area.Right-$br.X};'bottom'{$area.Bottom-$br.Y}}
    if([math]::Abs($distance-(Call InsetPixels @($edge))) -gt 1){throw "Restored too close to $edge : $distance"}
}
Call OpenTileMenu @()
if(!(Field flyout).IsVisible -or (Field menuFrame).Child.Children.Count -ne 6){throw 'Glass menu absent'}
$first=(Field menuFrame).Child.Children[2]
$first.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
Call MarkMenuState @()
if(!$floatWindow.IsVisible -or !$actions.MenuItems[0].Checked -or !$actions.MenuItems[2].Checked -or $actions.MenuItems[1].Checked -or $strip.Children[0].Child.Text -ne '64%' -or $strip.Children[1].Child.Text -ne '—'){throw 'Independent compact layout'}
$actions.MenuItems[4].PerformClick()
if($tile.IsVisible -or !$tray.Visible -or !$floatWindow.IsVisible){throw 'Hide must keep float and tray'}
$actions.MenuItems[0].PerformClick()
if($tile.IsVisible -or $floatWindow.IsVisible -or !$preferences.Compact){throw 'Disabling float changed hidden tile'}
$actions.MenuItems[0].PerformClick()
if($tile.IsVisible -or !$floatWindow.IsVisible -or !$preferences.Compact){throw 'Enabling float changed hidden tile'}
$trayClick=$tray.GetType().GetMethod('OnMouseClick',$flags)
$trayClick.Invoke($tray,@([Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Left,1,0,0,0)))
if(!(Field settings).IsVisible -or $tile.IsVisible){throw 'Tray click while tile hidden'}
(Field settings).Close()
$right=[Windows.Forms.MouseEventArgs]::new([Windows.Forms.MouseButtons]::Right,1,0,0,0)
function Check-VisibilityAction($label,$selected){
    $trayClick.Invoke($tray,@($right))
    $buttons=(Field menuFrame).Child.Children
    if ([Windows.Automation.AutomationProperties]::GetName($buttons[4]) -ne $label -or $buttons[4].Content.Children.Count -ne 2){throw 'Visibility label or unexpected checkmark'}
    if ($buttons[$selected].Content.Children.Count -ne 3 -or $buttons[$(if($selected -eq 1){2}else{1})].Content.Children.Count -ne 2){throw 'Layout selection checkmark'}
    $buttons[4].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
Check-VisibilityAction '显示' 2
if(!$tile.IsVisible -or $strip.Children[0].Child.Text -ne '64%'){throw 'Restore compact from tray'}
$actions.MenuItems[1].PerformClick()
if(!$tile.IsVisible -or $strip.Children[0].Child.Text -notlike '*测试甲*64%* 0'){throw 'Restore full layout'}
Check-VisibilityAction '隐藏' 1
if($tile.IsVisible){throw 'Hide from tray'}
Check-VisibilityAction '显示' 1
if(!$tile.IsVisible -or !$tray.Visible -or $strip.Children[0].Child.Text -notlike '*测试甲*64%* 0'){throw 'Restore full from tray'}
$actions.MenuItems[0].PerformClick()
if(!$tile.IsVisible -or $floatWindow.IsVisible -or $preferences.Compact){throw 'Disabling float changed standard tile'}
$actions.MenuItems[5].PerformClick()
if(-not (Field settings).IsVisible){throw 'settings'}
Call Details @()
Call PlacePanels @()
function Get-PanelBox($window){
    $method=$tile.GetType().GetMethod('GetWindowRect',[Reflection.BindingFlags]'NonPublic,Static')
    $handle=([Windows.Interop.WindowInteropHelper]::new($window)).Handle
    $values=@($handle,[Activator]::CreateInstance($asm.GetType('Tile+Bounds')))
    if(!$method.Invoke($null,$values)){throw 'Cannot read native window bounds'}
    return $values[1]
}
$themeButton=Field sunButton
$moon=Field moonButton
$follow=Field followTheme
$click=[Windows.Controls.Primitives.ButtonBase]::ClickEvent
$themeButton.RaiseEvent([Windows.RoutedEventArgs]::new($click))
$headText=(Field detailScroll).Content.Children[0]
$settingsWindow=Field settings
$settingsBody=(Field settingsFrame).Child.Content
$settingsWindow.UpdateLayout()
$remarkRows=@($settingsBody.Children | Where-Object {$_ -is [Windows.Controls.Grid]})
if($remarkRows.Count -ne 3){throw 'Expected existing and new account rows'}
foreach($row in $remarkRows){
    $inputBox=$row.Children | Where-Object {$_ -is [Windows.Controls.TextBox]}
    $face=$inputBox.Template.FindName('Field',$inputBox)
    if($inputBox.ActualWidth -gt 133 -or $inputBox.ActualWidth -lt 80 -or $face.Background.Color.A -ne 0 -or $face.CornerRadius.TopLeft -lt $inputBox.ActualHeight/2){throw "Capsule size $($inputBox.ActualWidth)x$($inputBox.ActualHeight), alpha $($face.Background.Color.A), radius $($face.CornerRadius.TopLeft)"}
}
$newRow=$remarkRows[-1]
$label,$nameBox,$addActions=$newRow.Children
function Test-RemarkFocus($light){
    [void]$settingsWindow.Activate()
    if(!$nameBox.Focus()){throw 'Unable to focus the new account field'}
    $fieldFace=$nameBox.Template.FindName('Field',$nameBox)
    $fill=$settingsWindow.FindResource('FocusedFieldFill').Color.ToString()
    $ink=if($light){'#FFFFFFFF'}else{'#FF080B0E'}
    if($fieldFace.Background.Color.ToString() -ne $fill -or $nameBox.Foreground.Color.ToString() -ne $ink -or $nameBox.CaretBrush.Color.ToString() -ne $ink){throw 'Focused field palette'}
    [void]$addActions.Children[0].Focus()
    $idle=if($light){'#FF142D41'}else{'#FFFFFFFF'}
    if($fieldFace.Background.Color.A -ne 0 -or $nameBox.Foreground.Color.ToString() -ne $idle){throw 'Idle field palette'}
}
function Test-SwitchFaces{
    $borderSwitch=$settingsBody.Children | Where-Object {$_ -is [Windows.Controls.CheckBox]}
    foreach($switch in @($follow,$borderSwitch)){
        $saved=$switch.IsChecked
        try{
            $switch.IsChecked=$false
            $rail=$switch.Template.FindName('Rail',$switch)
            $knob=$switch.Template.FindName('Knob',$switch)
            foreach($color in $rail.Background.Color,$knob.Fill.Color){
                if($color.A -ne 255 -or $color.R -ne $color.G -or $color.G -ne $color.B){throw 'Off switch has a color cast'}
            }
            if($knob.HorizontalAlignment -ne 'Left' -or !$switch.IsEnabled){throw 'Off switch position or interaction'}
            $switch.IsChecked=$true
            if($rail.Background.Color -ne (Field accent) -or $knob.HorizontalAlignment -ne 'Right'){throw 'On switch accent or position'}
        }finally{$switch.IsChecked=$saved}
    }
}
Test-RemarkFocus $true
Test-SwitchFaces
if($label.Text -ne '新账号备注' -or [Windows.Automation.AutomationProperties]::GetName($addActions.Children[0]) -ne '添加账号并网页登录'){throw 'New account row contents'}
$x=0
foreach($part in $newRow.Children){
    $point=$part.TranslatePoint([Windows.Point]::new(0,0),$newRow)
    if($point.X -lt $x-1 -or [math]::Abs($point.Y+$part.ActualHeight/2-$newRow.ActualHeight/2) -gt 2){throw 'New account row alignment'}
    $x=$point.X+$part.ActualWidth
}
if($x -gt $newRow.ActualWidth+1){throw 'Add account row overflow'}
$styleRow=$settingsBody.Children | Where-Object {$_ -is [Windows.Controls.DockPanel] -and $_.Children[0].Text -eq '浮窗样式'}
$styleButtons=$styleRow.Children[1].Children
foreach($choice in 1,0){
    $styleButtons[$choice].RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if($styleRow.Children[2].Text -ne @('水位高度表示剩余额度','强调色表示剩余额度')[$choice]){throw 'Style hint did not follow selection'}
}
if($styleButtons[0].Content.Foreground.Color -ne $headText.Foreground.Color){throw 'Light style label contrast'}
if(-not (Field lightTheme) -or !$themeButton.IsChecked -or $moon.IsChecked -or $headText.Foreground.Color.ToString() -ne '#FF102B41' -or $strip.Children[0].Child.Foreground.Color.ToString() -ne '#FF102B41'){throw 'Open surfaces did not adopt light mode'}
$follow.IsChecked=$true;$follow.RaiseEvent([Windows.RoutedEventArgs]::new($click))
$systemLight=$asm.GetType('Tile').GetMethod('WindowsLightTheme',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@())
if($themeButton.IsEnabled -or (Field lightTheme) -ne $systemLight){throw 'System theme selection failed'}
$follow.IsChecked=$false;$follow.RaiseEvent([Windows.RoutedEventArgs]::new($click))
if(-not $themeButton.IsEnabled -or -not (Field lightTheme)){throw 'Manual preference was not restored'}
$savedTheme=Get-Content -Encoding UTF8 -Raw $tmpConfig | ConvertFrom-Json
if(!$savedTheme.ManualLight -or $savedTheme.FollowSystemTheme){throw 'Theme persistence failed'}
$moon.RaiseEvent([Windows.RoutedEventArgs]::new($click))
if($headText.Foreground.Color.ToString() -ne '#FFF6FAFF'){throw 'Open detail did not revert to dark'}
Test-RemarkFocus $false
Test-SwitchFaces
if($styleButtons[1].Content.Foreground.Color -ne $headText.Foreground.Color -or $styleRow.Children[2].Foreground.Color -ne $headText.Foreground.Color){throw 'Dark style label contrast'}
if(!$moon.IsChecked -or $themeButton.IsChecked){throw 'Moon segment was not selected'}
$before=(Field detailFrame).Background.GradientStops[0].Color
$selectedAccent=[Windows.Media.Color]::FromRgb(229,78,124)
Call SetAccent @($selectedAccent)
$themeButton.RaiseEvent([Windows.RoutedEventArgs]::new($click))
Test-RemarkFocus $true
if((Field colorCode).Text -ne '#006D73'){throw 'Light default accent'}
Call SetAccent @([Windows.Media.Color]::FromRgb(62,194,111))
Test-SwitchFaces
$tint=$settingsWindow.FindResource('FocusedFieldFill').Color
if($tint.G -ne 110 -or $tint.B -le $tint.R -or $tint.G -le $tint.B){throw 'Custom accent lost its hue in the focused field'}
$moon.RaiseEvent([Windows.RoutedEventArgs]::new($click))
$after=(Field detailFrame).Background.GradientStops[0].Color
if($after -eq $before -or (Field settingsFrame).Background.GradientStops[0].Color -ne $after){throw 'Open panels did not adopt accent'}
if((Field colorCode).Text -ne '#E54E7C' -or (Field swatch).Background.Color -ne $selectedAccent){throw 'Accent preview'}
if((Get-Content -Encoding UTF8 -Raw $tmpConfig | ConvertFrom-Json).DarkAccentHex -ne '#E54E7C'){throw 'Accent persistence'}
$accentRow=$settingsBody.Children | Where-Object {$_ -is [Windows.Controls.DockPanel] -and $_.Children[0].Text -eq '强调色'}
$openPicker,$resetAccent=$accentRow.Children[1..2]
$openPicker.RaiseEvent([Windows.RoutedEventArgs]::new($click))
$picker=Field picker
if(!$picker.IsVisible -or $picker.Owner -ne $settingsWindow){throw 'Color editor owner'}
Call PlacePanels @()
$pb=Get-PanelBox $picker;$sb=Get-PanelBox $settingsWindow
if($pb.R -gt $sb.L -and $sb.R -gt $pb.L -and $pb.B -gt $sb.T -and $sb.B -gt $pb.T){throw 'Picker overlaps settings'}
if([Windows.Forms.Screen]::PrimaryScreen.WorkingArea.Width -ge 1600 -and ([math]::Abs($pb.T-$sb.T) -gt 2 -or $sb.L-$pb.R -gt 22)){throw 'Picker is not edge aligned'}
$editor=Field colorEditor
function EditorField($key){$editor.GetType().GetField($key,$flags).GetValue($editor)}
$hex=EditorField code;$presets=EditorField presets
if($presets.Children[0].Tag.ToString() -ne '#FF254E78'){throw 'Dark default must lead palette even after customization'}
$presets.Children[3].RaiseEvent([Windows.RoutedEventArgs]::new($click))
if($hex.Text -ne '#32AC74' -or (Field colorCode).Text -ne $hex.Text){throw 'Preset selection'}
function EnterColorCode($text){
    [void]$picker.Activate();[void]$hex.Focus();$hex.Text=$text;[void]$presets.Children[0].Focus()
}
EnterColorCode '7e30de'
if($hex.Text -ne '#7E30DE' -or (Field colorCode).Text -ne $hex.Text){throw 'Hex entry'}
EnterColorCode '#wrong'
if($hex.Text -ne '#7E30DE'){throw 'Invalid hex changed current color'}
foreach($key in 'hueBar','plane'){
    $pad=EditorField $key;[void]$pad.Focus()
    $ke=[Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,[Windows.PresentationSource]::FromVisual($pad),[Environment]::TickCount,[Windows.Input.Key]::Right)
    $ke.RoutedEvent=[Windows.Input.Keyboard]::KeyDownEvent
    $old=$hex.Text;$pad.RaiseEvent($ke)
    if($hex.Text -eq $old -or $hex.Text -ne (Field colorCode).Text){throw "Color selection failed on $key"}
}
$resetAccent.RaiseEvent([Windows.RoutedEventArgs]::new($click))
if($hex.Text -ne '#254E78' -or (Field swatch).Background.Color.ToString() -ne '#FF254E78' -or (Get-Content -Raw -Encoding UTF8 $tmpConfig | ConvertFrom-Json).DarkAccentHex -ne '#254E78'){throw 'Accent reset did not synchronize'}
$themeButton.RaiseEvent([Windows.RoutedEventArgs]::new($click))
if($picker.FindResource('Ink').Color.ToString() -ne '#FF102B41' -or $hex.Text -ne '#3EC26F'){throw 'Picker theme or independent light accent'}
if($presets.Children[0].Tag.ToString() -ne '#FF006D73'){throw 'Light default must lead palette even after customization'}
$resetAccent.RaiseEvent([Windows.RoutedEventArgs]::new($click))
$savedColors=Get-Content -Raw -Encoding UTF8 $tmpConfig | ConvertFrom-Json
if($hex.Text -ne '#006D73' -or $savedColors.LightAccentHex -ne '#006D73' -or $savedColors.DarkAccentHex -ne '#254E78'){throw 'Independent light reset'}
$moon.RaiseEvent([Windows.RoutedEventArgs]::new($click))
$detailBox=Get-PanelBox (Field detail)
$settingBox=Get-PanelBox (Field settings)
$anchorBox=Get-PanelBox $tile
if($detailBox.L -lt $settingBox.R -and $settingBox.L -lt $detailBox.R -and $detailBox.T -lt $settingBox.B -and $settingBox.T -lt $detailBox.B){throw 'Panels overlap'}
if($anchorBox.T -gt 800 -and ([Math]::Max($detailBox.B,$settingBox.B) -gt $anchorBox.T)){throw 'Panel away from anchor'}
"Panel rectangles: details [$($detailBox.L),$($detailBox.T),$($detailBox.R),$($detailBox.B)] settings [$($settingBox.L),$($settingBox.T),$($settingBox.R),$($settingBox.B)] tile starts y=$($anchorBox.T)"
(Field detail).Close()
Call PlacePanels @()
$rows=(Field settingsFrame).Child.Content.Children | Where-Object {$_ -is [Windows.Controls.DockPanel]}
$sliders=@($rows.Children | Where-Object {$_ -is [Windows.Controls.Slider]})
if($sliders.Count -ne 12){throw 'Missing sliders'}
$names=@($sliders | ForEach-Object {[Windows.Automation.AutomationProperties]::GetName($_)})
if(($names -join ',') -ne '悬浮窗大小,悬浮窗字号,悬浮窗透明度,悬浮窗毛玻璃,悬浮窗圆角,任务栏磁贴字号,任务栏磁贴透明度,任务栏磁贴毛玻璃,任务栏磁贴圆角,任务栏磁贴块间距,窗口透明度,窗口毛玻璃'){throw 'Appearance order'}
$sliders[0].Value=150
$sliders[1].Value=18
$sliders[2].Value=35
$sliders[3].Value=62
$sliders[4].Value=23
$sliders[5].Value=17
$sliders[6].Value=29
$sliders[7].Value=73
$sliders[8].Value=7
$sliders[9].Value=11
$sliders[10].Value=47
$sliders[11].Value=84
$box=(Field settingsFrame).Child.Content.Children | Where-Object {$_ -is [Windows.Controls.CheckBox]}
$box.IsChecked=$false
$box.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if((Field settingsFrame).BorderThickness.Left -ne 0 -or $strip.Children[1].BorderThickness.Left -ne 0){throw 'border toggle'}
if($strip.Children[1].CornerRadius.TopLeft -ne 7 -or $strip.Children[1].Margin.Left -ne 11 -or $strip.Children[0].Margin.Left -ne 0){throw 'Slider preview failed'}
(Field settings).Close()
if($picker.IsVisible -or $null -ne (Field picker)){throw 'Orphaned color editor'}
$stored=Get-Content -Raw -Encoding UTF8 $tmpConfig | ConvertFrom-Json
if($stored.FloatScale -ne 150 -or $stored.FloatSize -ne 18 -or $stored.FloatTint -ne 65 -or $stored.FloatFrost -ne 62 -or $stored.FloatRadius -ne 23 -or $stored.WindowTint -ne 53 -or $stored.WindowFrost -ne 84){throw 'Independent appearance persistence'}
if($stored.Size -ne 17 -or $stored.Tint -ne 71 -or $stored.Frost -ne 73 -or $stored.Radius -ne 7 -or $stored.Gap -ne 11 -or $stored.PSObject.Properties.Name -contains 'Vertical'){throw 'Failed to save settings'}
$tile.UpdateLayout();Call Locate @($true)
$bar=Field bar
"OK two accounts, zero/unknown, layouts, countdown, settings. Taskbar physical bounds: "+($bar.L,$bar.T,$bar.R,$bar.B -join ',')+"; anchor x="+(Field arrowX)+"; tile opacity="+$tile.Opacity
Call Details @()
(Field refreshButton).RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$deadline=[datetime]::UtcNow.AddSeconds(15)
while((Field busy).Count -and [datetime]::UtcNow -lt $deadline){
    [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Windows.Threading.DispatcherPriority]::Background,[Action]{})
    Start-Sleep -Milliseconds 30
}
if(!(Field refreshButton).IsEnabled -or (Field samples).Count -ne 2 -or (Field samples)[$sample.Id].ok -or (Field samples)[$sampleB.Id].ok){throw ('Manual refresh did not query both isolated signed-out profiles: busy='+ (Field busy).Count+' samples='+((Field samples)|ConvertTo-Json -Depth 4))}
(Field detail).Close()
$tile.Close()









