param([string]$WorkDirectory=(Join-Path $(if($env:TEMP){$env:TEMP}else{[IO.Path]::GetTempPath()}) 'SundayCodexTests'),[switch]$ReportInWorkDirectory,[switch]$RequireComplete)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
if($ReportInWorkDirectory){$WorkDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
. (Join-Path $PSScriptRoot 'ConnectionTestPrerequisites.ps1')
$reason=Get-ConnectionTestSkipReason CodexTests
if($reason){
 Set-Content -LiteralPath (Join-Path $reportRoot 'CodexTests.txt') -Value $reason -Encoding UTF8
 Write-Output $reason
 if($RequireComplete){throw 'Incomplete test suite: CodexTests'}
 return
}
$assembly=Join-Path $WorkDirectory 'Sunday-Codex-Tests-Build.exe'
& (Join-Path $appDir 'Build.ps1') -OutputPath $assembly
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$exe=Join-Path $WorkDirectory 'CodexTests.exe'
$framework=Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319'
& "$framework\csc.exe" /nologo /target:exe /platform:x64 /codepage:65001 "/out:$exe" "/r:$assembly" (Join-Path $PSScriptRoot 'CodexTests.cs')
if($LASTEXITCODE -ne 0){throw 'Tests build failed'}
& $exe (Join-Path $reportRoot 'CodexTests.txt')
if($LASTEXITCODE -ne 0){throw 'Codex tests failed'}
