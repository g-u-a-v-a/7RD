param([string]$WorkDirectory=(Join-Path $env:TEMP 'SundaySandboxTests'))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$exe=Join-Path $WorkDirectory 'SandboxTests.exe'
$arguments=@('/nologo','/target:exe','/platform:x64','/codepage:65001',('/out:'+$exe),'/r:System.Web.Extensions.dll',(Join-Path $appDir 'Source\SecureFiles.cs'),(Join-Path $appDir 'Source\SandboxRunner.cs'),(Join-Path $PSScriptRoot 'SandboxTests.cs'))
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe @arguments
if($LASTEXITCODE -ne 0){throw 'Sandbox tests compilation failed'}
& $exe (Join-Path $appDir 'SandboxTests.txt') $appDir
Get-Content -LiteralPath (Join-Path $appDir 'SandboxTests.txt')
if($LASTEXITCODE -ne 0){throw 'Sandbox tests failed'}
