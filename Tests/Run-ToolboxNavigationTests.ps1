[CmdletBinding()]
param([switch]$Preview,[ValidateSet('Wide','Minimum','Unavailable','Files')][string]$Scenario='Wide')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday04a-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ToolboxNavigationTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:ToolboxNavigationTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ToolboxNavigationTests.cs')
if($LASTEXITCODE){throw 'Navigation compile failed'}
if($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw 'Navigation tests failed'}
