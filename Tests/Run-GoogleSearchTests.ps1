param([string]$WorkDirectory=(Join-Path $env:TEMP 'SundayGoogleSearchTests'),[switch]$ReportInWorkDirectory)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$assembly=Join-Path $WorkDirectory 'GoogleTestBuild.exe'
& (Join-Path $appDir 'Build.ps1') -OutputPath $assembly
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$exe=Join-Path $WorkDirectory 'GoogleSearchTests.exe'
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:exe /platform:x64 /codepage:65001 "/out:$exe" "/r:$assembly" (Join-Path $PSScriptRoot 'GoogleSearchTests.cs')
if($LASTEXITCODE -ne 0){throw 'Test build failed'}
$reportRoot=if($ReportInWorkDirectory){$WorkDirectory}else{$appDir}
& $exe (Join-Path $reportRoot 'GoogleSearchTests.txt') (Join-Path $WorkDirectory ([Guid]::NewGuid().ToString('N')))
if($LASTEXITCODE -ne 0){throw 'Google tests failed'}
