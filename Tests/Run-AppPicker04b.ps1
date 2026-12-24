[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Wide','Minimum','Empty','Search','Denied')][string]$Scenario='Wide')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday04b-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'AppPicker04b.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:AppPicker04b ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'AppPicker04b.cs')
if($LASTEXITCODE){throw 'App picker compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw 'App picker tests failed'}
