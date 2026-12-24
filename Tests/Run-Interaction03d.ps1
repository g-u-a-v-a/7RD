[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Offline','Connected','Invalidated','Empty','Draft','Failed','Unknown','Cooldown','Quiet','Idle','Busy','ProbeFailure','Minimum','ReadOnly','Desktop')][string]$Scenario='Minimum')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-Interaction03d-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'Interaction03d.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.Interaction03d "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'Interaction03d.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs')
if($LASTEXITCODE){throw '03d compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw '03d preview or STA smoke test failed'}
