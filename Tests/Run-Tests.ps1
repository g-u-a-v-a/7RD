param([string]$WorkDirectory = (Join-Path $env:TEMP 'WhaleDeskTests'),[string[]]$TestNames=@('ProtocolTests','LocalToolsTests','MemoryTests','ExperienceTests'),[switch]$RequireComplete,[switch]$ReportInWorkDirectory)
$ErrorActionPreference='Stop'
$appDir = Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
$incomplete=@()
foreach($test in $TestNames) {
 $exe = Join-Path $WorkDirectory ($test+'.exe')
 & "$framework\csc.exe" /target:exe "/main:$test" "/out:$exe" @testArgs (Join-Path $PSScriptRoot ($test+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$test build failed"}
 $report=Join-Path $reportRoot ($test+'-stage2.txt')
 & $exe $report $WorkDirectory
 if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $report;throw "$test failed"}
 Get-Content -LiteralPath $report
 if($RequireComplete -and (Select-String -LiteralPath $report -Pattern '^SKIP:' -Quiet)){$incomplete+=$test}
}
if($incomplete.Count){throw ('Incomplete test suites: '+($incomplete -join ', '))}
