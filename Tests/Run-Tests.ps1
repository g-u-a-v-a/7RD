param([string]$WorkDirectory = (Join-Path $env:TEMP 'WhaleDeskTests'),[string[]]$TestNames=@('ProtocolTests','LocalToolsTests','MemoryTests','ExperienceTests'))
$ErrorActionPreference='Stop'
$appDir = Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
. (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
foreach($test in $TestNames) {
 $exe = Join-Path $WorkDirectory ($test+'.exe')
 & "$fw\csc.exe" /target:exe ("/main:"+$test) ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot ($test+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$test build failed"}
 $report=Join-Path $WorkDirectory ($test+'-stage2.txt')
 & $exe $report $WorkDirectory
 if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $report;throw "$test failed"}
 Get-Content -LiteralPath $report
}
