[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Normal','Dirty','Invalid','SaveFailure','Ready','Offline','Unloaded','Checking','Failed','Minimum')][string]$Scenario='Normal')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-Settings03b-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'Settings03b.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.Settings03b "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'Settings03b.cs')
if($LASTEXITCODE){throw '03b compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw '03b preview or STA smoke test failed'}
