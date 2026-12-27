param([switch]$Live)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayScreenshotAuto-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ScreenshotAutoTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:ScreenshotAutoTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ScreenshotClassifierTests.cs') (Join-Path $PSScriptRoot 'ScreenshotAutoTests.cs')
if($LASTEXITCODE){throw 'Screenshot classification compile failed'}
if($Live){& $exe --live}else{& $exe}
if($LASTEXITCODE){throw 'Screenshot classification tests failed'}
