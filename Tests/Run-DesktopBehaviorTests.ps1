param([string]$WorkDirectory = (Join-Path $env:TEMP 'SundayDesktopTests'),[switch]$ReportInWorkDirectory)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source\Chat.xaml') -Force
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$exe=Join-Path $WorkDirectory 'DesktopBehaviorTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:winexe /main:DesktopBehaviorTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'DesktopBehaviorTests.cs')
if($LASTEXITCODE -ne 0){throw 'Desktop behavior test build failed'}
$report=Join-Path $reportRoot 'DesktopBehaviorTests.txt'
$test=Start-Process -FilePath $exe -ArgumentList ('"'+$report+'"') -WindowStyle Hidden -PassThru
if(-not $test.WaitForExit(30000)){$test.Kill();throw 'Desktop behavior tests timed out'}
Get-Content -LiteralPath $report
if($test.ExitCode -ne 0){throw 'Desktop behavior tests failed'}
