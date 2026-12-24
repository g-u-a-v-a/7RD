[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Wide','Minimum','Empty','Compact')][string]$Scenario='Wide')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday04c-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ToolPages04c.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:ToolPages04c ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ToolPages04c.cs')
if($LASTEXITCODE){throw 'Tool pages compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw 'Tool pages tests failed'}
