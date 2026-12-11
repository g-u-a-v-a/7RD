param([string]$WorkDirectory=(Join-Path $env:TEMP ('SundayEngine-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
foreach($name in @('SundayTaskEngineTests','CodexTests','SundayRuntimeTests')){
 & "$fw\csc.exe" /nologo /target:exe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) /r:System.Web.Extensions.dll ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
 $report=Join-Path $WorkDirectory ($name+'.txt');$fixture=Join-Path $WorkDirectory ($name+'-Data')
 if($name -eq 'CodexTests'){& (Join-Path $WorkDirectory ($name+'.exe')) $report}else{& (Join-Path $WorkDirectory ($name+'.exe')) $fixture $report}
 if($LASTEXITCODE -ne 0){throw "$name failed"}
}
