param([string]$WorkDirectory=(Join-Path $env:TEMP 'SundaySecureFeatures'))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$testHome=Join-Path $WorkDirectory ('Home-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testHome -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Runtime') -Destination $testHome -Recurse
$exe=Join-Path $WorkDirectory 'SecureFeatureTests.exe'
$sources=@('SecureFiles.cs','SandboxRunner.cs','SafetyPolicy.cs','BackupService.cs','KnowledgeStore.cs','WorkService.cs','SecureTools.cs','Core.cs','AutoMemory.cs','ExperienceMemory.cs','LocalTools.cs','OperationHelp.cs','FileIndex.cs')|ForEach-Object{Join-Path $appDir ('Source\'+$_)}
& C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe /nologo /target:exe /platform:x64 /codepage:65001 "/out:$exe" /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll @sources (Join-Path $PSScriptRoot 'SecureFeatureTests.cs')
if($LASTEXITCODE -ne 0){throw 'Secure feature tests compilation failed'}
& $exe (Join-Path $appDir 'SecureFeatureTests.txt') $testHome
$result=$LASTEXITCODE
Get-Content -LiteralPath (Join-Path $appDir 'SecureFeatureTests.txt')
if($result -ne 0){throw 'Secure feature tests failed'}
