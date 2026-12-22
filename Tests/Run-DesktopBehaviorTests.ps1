param([string]$WorkDirectory = (Join-Path $(if($env:TEMP){$env:TEMP}else{[IO.Path]::GetTempPath()}) 'SundayDesktopTests'),[switch]$ReportInWorkDirectory,[switch]$DiagnosticsOnly,[switch]$RequireComplete)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$suite=if($DiagnosticsOnly){'DesktopDiagnosticsTests'}else{'DesktopBehaviorTests'}
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$report=Join-Path $reportRoot "$suite.txt"
. (Join-Path $PSScriptRoot 'ConnectionTestPrerequisites.ps1')
$reason=Get-ConnectionTestSkipReason $suite
if($reason){
 Set-Content -LiteralPath $report -Value $reason -Encoding UTF8
 Write-Output $reason
 if($RequireComplete){throw "Incomplete test suite: $suite"}
 return
}
if(-not $DiagnosticsOnly){
 New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
 Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source\Chat.xaml') -Force
}
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$exe=Join-Path $WorkDirectory "$suite.exe"
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
$target=@('/target:winexe')
if($DiagnosticsOnly){$target=@('/target:exe','/define:DIAGNOSTICS_ONLY')}
& "$framework\csc.exe" @target /main:DesktopBehaviorTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'DesktopBehaviorTests.cs')
if($LASTEXITCODE -ne 0){throw 'Desktop behavior test build failed'}
if($DiagnosticsOnly){
 & $exe $report
 $result=$LASTEXITCODE
 Get-Content -LiteralPath $report
 if($result -ne 0){throw 'Desktop diagnostics tests failed'}
 return
}
$test=Start-Process -FilePath $exe -ArgumentList ('"'+$report+'"') -WindowStyle Hidden -PassThru
if(-not $test.WaitForExit(30000)){$test.Kill();throw 'Desktop behavior tests timed out'}
Get-Content -LiteralPath $report
if($test.ExitCode -ne 0){throw 'Desktop behavior tests failed'}
