$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayTabs-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ToolboxNavigationTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:ToolboxNavigationTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ToolboxNavigationTests.cs')
if($LASTEXITCODE){throw 'Navigation compile failed'}
& $exe
if($LASTEXITCODE){throw 'Navigation tests failed'}
