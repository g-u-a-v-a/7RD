param([string]$WorkDirectory = (Join-Path $env:TEMP 'SundayStartupTests'),[switch]$ReportInWorkDirectory)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$exe=Join-Path $WorkDirectory 'StartupTests.exe'
# Reuse the application source list (including DiscordCompletion and ChatTaskOptions).
# Only the StartupTests entry point runs, using FakeStartup for LM Studio.
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:StartupTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'StartupTests.cs')
if($LASTEXITCODE -ne 0){throw 'Startup tests build failed'}
& $exe (Join-Path $reportRoot 'StartupTests.txt')
if($LASTEXITCODE -ne 0){throw 'Startup tests failed'}
