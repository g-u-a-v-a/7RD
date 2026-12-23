[CmdletBinding()]
param([switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-ChatShell02a-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ChatShell02a.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.ChatShell02a "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'ChatShell02a.cs')
if($LASTEXITCODE){throw '02a compile failed'}
Copy-Item -LiteralPath (Join-Path $root 'Source\Chat.xaml') -Destination (Join-Path $work 'Chat.xaml')
if($Preview){ & $exe --preview }else{ & $exe }
if($LASTEXITCODE){throw '02a preview or STA smoke test failed'}
