param([string]$WorkDirectory=(Join-Path $PSScriptRoot ('..\artifacts\A-'+[guid]::NewGuid().ToString('N').Substring(0,12))),[switch]$SkipBuild)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
if(-not $SkipBuild){& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')}
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
foreach($name in @('AutonomyRuntimeTests','P1Tests','SundayRuntimeTests','OperationHelpTests','AppAliasTests','SundayTaskEngineTests','CodexTests')){
 & "$fw\csc.exe" /nologo /target:exe /platform:x64 /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) /r:System.Net.Http.dll /r:System.Web.Extensions.dll ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
 $report=Join-Path $WorkDirectory ($name+'.txt')
 $fixture=Join-Path $WorkDirectory ('Fixture-'+[guid]::NewGuid().ToString('N').Substring(0,12))
 if($name -in @('AutonomyRuntimeTests','SundayRuntimeTests','SundayTaskEngineTests')){& (Join-Path $WorkDirectory ($name+'.exe')) $fixture $report}else{& (Join-Path $WorkDirectory ($name+'.exe')) $report $fixture}
 if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $report;throw "$name failed"}
 Write-Output ($name+': '+@(Select-String -LiteralPath $report -Pattern '^PASS').Count+' passed')
}
