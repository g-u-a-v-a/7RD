param([string]$WorkDirectory = (Join-Path $env:TEMP 'SundayStartupTests'))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$secureSources=@('SecureFiles.cs','SandboxRunner.cs','SafetyPolicy.cs','BackupService.cs','KnowledgeStore.cs','WorkService.cs','SecureTools.cs')|ForEach-Object{Join-Path $appDir ('Source\'+$_)}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$exe=Join-Path $WorkDirectory 'StartupTests.exe'
& "$fw\csc.exe" /nologo /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /target:exe /codepage:65001 "/out:$exe" /r:System.Net.Http.dll /r:System.Web.Extensions.dll (Join-Path $appDir 'Source\Core.cs') (Join-Path $appDir 'Source\ExperienceMemory.cs') (Join-Path $appDir 'Source\AutoMemory.cs') (Join-Path $appDir 'Source\LocalTools.cs') (Join-Path $appDir 'Source\OperationHelp.cs') (Join-Path $appDir 'Source\FileIndex.cs') (Join-Path $appDir 'Source\ModelStartup.cs') (Join-Path $PSScriptRoot 'StartupTests.cs') @secureSources
if($LASTEXITCODE -ne 0){throw 'Startup tests build failed'}
& $exe (Join-Path $appDir 'StartupTests.txt')
if($LASTEXITCODE -ne 0){throw 'Startup tests failed'}
