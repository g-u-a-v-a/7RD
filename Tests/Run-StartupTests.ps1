param([string]$WorkDirectory = (Join-Path $(if($env:TEMP){$env:TEMP}else{[IO.Path]::GetTempPath()}) 'SundayStartupTests'),[switch]$ReportInWorkDirectory,[switch]$RequireComplete)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
. (Join-Path $PSScriptRoot 'ConnectionTestPrerequisites.ps1')
$reason=Get-ConnectionTestSkipReason StartupTests
if($reason){
 Set-Content -LiteralPath (Join-Path $reportRoot 'StartupTests.txt') -Value $reason -Encoding UTF8
 Write-Output $reason
 if($RequireComplete){throw 'Incomplete test suite: StartupTests'}
 return
}
$exe=Join-Path $WorkDirectory 'StartupTests.exe'
# Reuse the application source list (including DiscordCompletion and ChatTaskOptions).
# Only the StartupTests entry point runs, using FakeStartup for LM Studio.
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:StartupTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'StartupTests.cs')
if($LASTEXITCODE -ne 0){throw 'Startup tests build failed'}
& $exe (Join-Path $reportRoot 'StartupTests.txt')
if($LASTEXITCODE -ne 0){throw 'Startup tests failed'}
