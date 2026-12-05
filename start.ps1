param([switch]$Demo,[ValidateSet('en','zh-CN')][string]$Language)
$ErrorActionPreference='Stop'
$app=Join-Path $PSScriptRoot 'CodexQuotaTile.exe'
if(!(Test-Path -LiteralPath $app)){& (Join-Path $PSScriptRoot 'build.ps1')}
$options=@()
if($Demo){$options+='--demo'}
if($Language -eq 'en'){$options+='--english'}elseif($Language -eq 'zh-CN'){$options+='--chinese'}
if($options.Count){Start-Process -FilePath $app -WorkingDirectory $PSScriptRoot -ArgumentList $options -WindowStyle Hidden}
else{Start-Process -FilePath $app -WorkingDirectory $PSScriptRoot -WindowStyle Hidden}
