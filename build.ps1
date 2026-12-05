$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $refs = 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes' | ForEach-Object { '/r:' + (Join-Path $framework "WPF\$_.dll") }
    $refs += 'System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Numerics','System.Numerics.Vectors' | ForEach-Object { '/r:' + (Join-Path $framework "$_.dll") }
    $refs += 'Windows.Foundation','Windows.UI' | ForEach-Object { '/r:' + (Join-Path $env:WINDIR "System32\WinMetadata\$_.winmd") }
    & "$framework\csc.exe" /nologo /utf8output /optimize+ /target:winexe /win32icon:QuotaTile.ico /resource:QuotaTile.ico,QuotaTile.ico /resource:PanelTheme.xaml,PanelTheme.xaml /resource:GlassLight.xaml,GlassLight.xaml /resource:GlassDark.xaml,GlassDark.xaml /r:System.Drawing.dll /out:CodexQuotaTile.exe /win32manifest:app.manifest /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll @refs Tile.cs Floating.cs AccentPicker.cs PanelDismissal.cs GlassBackdrop.cs Translations.cs Language.cs Monitors.cs
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
} finally { Pop-Location }



