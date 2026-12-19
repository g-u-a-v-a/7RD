param([string]$WorkDirectory=(Join-Path $env:TEMP 'SundaySandboxTests'),[switch]$RequireComplete,[switch]$ReportInWorkDirectory)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$exe=Join-Path $WorkDirectory 'SandboxTests.exe'
$arguments=@('/nologo','/target:exe','/platform:x64','/codepage:65001',('/out:'+$exe),'/r:System.Web.Extensions.dll',(Join-Path $appDir 'Source\SecureFiles.cs'),(Join-Path $appDir 'Source\SandboxRunner.cs'),(Join-Path $PSScriptRoot 'SandboxTests.cs'))
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe @arguments
if($LASTEXITCODE -ne 0){throw 'Sandbox tests compilation failed'}
$report=Join-Path $reportRoot 'SandboxTests.txt'
& $exe $report $appDir
$result=$LASTEXITCODE
Get-Content -LiteralPath $report
if($result -ne 0){throw 'Sandbox tests failed'}
if($RequireComplete -and (Select-String -LiteralPath $report -Pattern '^SKIP:' -Quiet)){throw 'Incomplete test suite: SandboxTests'}
