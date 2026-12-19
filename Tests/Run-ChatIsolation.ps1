param()
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayIsolation-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ChatIsolation.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:ChatIsolation ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ChatIsolation.cs')
if($LASTEXITCODE){throw 'Isolation test compile failed'}
& $exe
if($LASTEXITCODE){throw 'Isolation checks failed'}
