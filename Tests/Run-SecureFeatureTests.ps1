param([string]$WorkDirectory=(Join-Path $env:TEMP 'SundaySecureFeatures'),[switch]$RequireComplete,[switch]$ReportInWorkDirectory)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$testHome=Join-Path $WorkDirectory ('Home-'+[Guid]::NewGuid().ToString('N'))
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $testHome -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Runtime') -Destination $testHome -Recurse
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
$exe=Join-Path $WorkDirectory 'SecureFeatureTests.exe'
& "$framework\csc.exe" /target:exe /main:SecureFeatureTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'SecureFeatureTests.cs')
if($LASTEXITCODE -ne 0){throw 'Secure feature tests compilation failed'}
$report=Join-Path $reportRoot 'SecureFeatureTests.txt'
& $exe $report $testHome
$result=$LASTEXITCODE
Get-Content -LiteralPath $report
if($result -ne 0){throw 'Secure feature tests failed'}
if($RequireComplete -and (Select-String -LiteralPath $report -Pattern '^SKIP:' -Quiet)){throw 'Incomplete test suite: SecureFeatureTests'}
