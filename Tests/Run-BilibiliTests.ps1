param([string]$WorkDirectory = (Join-Path $env:TEMP ('SundayBilibiliTests-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$WorkDirectory=[IO.Path]::GetFullPath($WorkDirectory)
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$exe=Join-Path $WorkDirectory 'BilibiliTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) /r:System.Web.Extensions.dll ('/out:'+$exe) (Join-Path $PSScriptRoot 'BilibiliTests.cs')
if($LASTEXITCODE -ne 0){throw 'Bilibili test build failed'}
$report=Join-Path $appDir 'BilibiliTests.txt'
& $exe $report (Join-Path $WorkDirectory ('Fixture-'+[guid]::NewGuid().ToString('N')))
$testExit=$LASTEXITCODE
Get-Content -LiteralPath $report
if($testExit -ne 0){throw 'Bilibili tests failed'}
