param([string]$WorkDirectory=(Join-Path $env:TEMP ('SundayRuntime-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
foreach($name in @('SundayRuntimeTests','ProtocolTests','AppAliasTests')){
 & "$fw\csc.exe" /nologo /target:exe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) /r:System.Net.Http.dll /r:System.Web.Extensions.dll ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
 $report=Join-Path $WorkDirectory ($name+'.txt')
 $fixture=Join-Path $WorkDirectory ($name+'-Data')
 if($name -eq 'SundayRuntimeTests'){& (Join-Path $WorkDirectory ($name+'.exe')) $fixture $report}else{& (Join-Path $WorkDirectory ($name+'.exe')) $report $fixture}
 if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $report;throw "$name failed"}
 if($name -ne 'SundayRuntimeTests'){Get-Content -LiteralPath $report}
}
