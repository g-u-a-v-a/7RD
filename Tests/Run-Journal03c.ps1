[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Normal','Empty','Confirmed','Failure','Offline','ReadOnly','Minimum','RoomSummary')][string]$Scenario='Normal')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-Journal03c-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'Journal03c.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.Journal03c "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'Journal03c.cs')
if($LASTEXITCODE){throw '03c compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw '03c preview or STA smoke test failed'}
