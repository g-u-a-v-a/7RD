param([string]$WorkDirectory = (Join-Path $env:TEMP 'WhaleDeskTests'),[string[]]$TestNames=@('ProtocolTests','LocalToolsTests','MemoryTests','ExperienceTests'))
$ErrorActionPreference='Stop'
$appDir = Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$secureSources=@('SecureFiles.cs','SandboxRunner.cs','SafetyPolicy.cs','BackupService.cs','KnowledgeStore.cs','WorkService.cs','SecureTools.cs')|ForEach-Object{Join-Path $appDir ('Source\'+$_)}
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
foreach($test in $TestNames) {
 $exe = Join-Path $WorkDirectory ($test+'.exe')
 & "$fw\csc.exe" /nologo /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /target:exe /codepage:65001 "/out:$exe" /r:System.Net.Http.dll /r:System.Web.Extensions.dll (Join-Path $appDir 'Source\AutoMemory.cs') (Join-Path $appDir 'Source\Core.cs') (Join-Path $appDir 'Source\ExperienceMemory.cs') (Join-Path $appDir 'Source\WindowsStartup.cs') (Join-Path $appDir 'Source\LocalTools.cs') (Join-Path $appDir 'Source\OperationHelp.cs') (Join-Path $appDir 'Source\FileIndex.cs') (Join-Path $PSScriptRoot ($test+'.cs')) @secureSources
 if($LASTEXITCODE -ne 0){throw "$test build failed"}
 $report=Join-Path $appDir ($test+'-stage2.txt')
 & $exe $report $WorkDirectory
 if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $report;throw "$test failed"}
 Get-Content -LiteralPath $report
}
