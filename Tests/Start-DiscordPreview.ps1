$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$out=Join-Path $root 'artifacts\discord-preview'
if(Get-Process DiscordPreview -ErrorAction SilentlyContinue){throw '請先關閉原本的 Discord 連線測試視窗。'}
New-Item -Path $out -ItemType Directory -Force | Out-Null
& (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $out 'WhaleDesk.exe')
$f="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$f\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 "/out:$out\DiscordPreview.exe" "/r:$out\WhaleDesk.exe" "/r:$f\WPF\PresentationFramework.dll" "/r:$f\WPF\PresentationCore.dll" "/r:$f\WPF\WindowsBase.dll" /r:System.Xaml.dll "$PSScriptRoot\DiscordPreview.cs"
if($LASTEXITCODE){throw 'Preview compile failed'}
$desktop=Get-Process WhaleDesk -ErrorAction SilentlyContinue | Select-Object -First 1
$policyRoot=if($desktop){Split-Path $desktop.Path}else{$root}
Start-Process -FilePath "$out\DiscordPreview.exe" -ArgumentList ('"'+$policyRoot+'"')
