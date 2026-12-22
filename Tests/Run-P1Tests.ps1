param([string]$WorkDirectory=(Join-Path $PSScriptRoot ('..\artifacts\P-'+[guid]::NewGuid().ToString('N').Substring(0,12))))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$assembly=Join-Path $WorkDirectory 'Sunday-P1-Tests-Build.exe'
& (Join-Path $appDir 'Build.ps1') -OutputPath $assembly
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$exe=Join-Path $WorkDirectory 'P1Tests.exe'
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:exe /platform:x64 /codepage:65001 "/out:$exe" "/r:$assembly" (Join-Path $PSScriptRoot 'P1Tests.cs')
if($LASTEXITCODE -ne 0){throw 'Tests build failed'}
& $exe (Join-Path $appDir 'P1Tests.txt') (Join-Path $WorkDirectory ([Guid]::NewGuid().ToString('N')))
if($LASTEXITCODE -ne 0){throw 'P1 tests failed'}
