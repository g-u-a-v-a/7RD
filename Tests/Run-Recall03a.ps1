[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Side','Main','Empty','ReadOnly')][string]$Scenario='Side')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-Recall03a-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'Recall03a.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.Recall03a "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'Recall03a.cs')
if($LASTEXITCODE){throw '03a compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw '03a preview or STA smoke test failed'}
