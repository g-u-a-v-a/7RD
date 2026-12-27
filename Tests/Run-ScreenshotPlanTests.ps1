$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayScreenshot-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ScreenshotPlanTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
$testArgs+='/reference:'+(Join-Path $framework 'WPF\UIAutomationProvider.dll')
& "$framework\csc.exe" /target:exe /main:ScreenshotPlanTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ScreenshotPlanTests.cs')
if($LASTEXITCODE){throw 'Screenshot plan compile failed'}
$fixture=New-Item -ItemType Directory -Path (Join-Path $work 'Fixture')
$outside=New-Item -ItemType Directory -Path (Join-Path $work 'Outside')
New-Item -ItemType Junction -Path (Join-Path $fixture.FullName '整理後') -Target $outside.FullName | Out-Null
& $exe $fixture.FullName $outside.FullName
if($LASTEXITCODE){throw 'Screenshot plan tests failed'}
