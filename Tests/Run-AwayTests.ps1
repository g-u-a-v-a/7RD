param([string]$WorkDirectory)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$WorkDirectory=[IO.Path]::GetFullPath($WorkDirectory)
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs=@('Microsoft.CSharp.dll','System.Xaml.dll','System.Web.Extensions.dll','System.Net.Http.dll','System.Drawing.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll')|ForEach-Object{'/r:'+(Join-Path $fw $_)}
foreach($name in @('AwayBrokerTests','AwaySetupTests','AwayProcessTests','AwayFlowTests','AwayPanelTests','AwayButtonTargetTests','AwayMultiGameBrokerTests','AwayMultiGameFlowTests')){
 $assembly=if($name -in @('AwayBrokerTests','AwaySetupTests','AwayProcessTests','AwayMultiGameBrokerTests')){'SundayApprovedRunner.exe'}else{'WhaleDesk.exe'}
 & "$fw\csc.exe" /nologo /target:winexe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory $assembly)) ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) @refs (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
 $fixture=Join-Path $env:TEMP ('awaytest-'+[guid]::NewGuid().ToString('N'))
 $report=Join-Path $WorkDirectory ($name+'.txt')
 $test=Start-Process -FilePath (Join-Path $WorkDirectory ($name+'.exe')) -ArgumentList @(('"'+$fixture+'"'),('"'+$report+'"')) -WindowStyle Hidden -PassThru
 if(-not $test.WaitForExit(90000)){$test.Kill();throw "$name timeout"}
 if($name -eq 'AwayPanelTests'){Copy-Item -LiteralPath (Join-Path $fixture 'AwayPanelTests.txt') -Destination $report -Force;Copy-Item -LiteralPath (Join-Path $fixture 'away-panel.png') -Destination (Join-Path $WorkDirectory 'away-panel.png') -Force}
 if($test.ExitCode -ne 0){Get-Content -LiteralPath $report;throw "$name failed"}
 Write-Output ($name+': '+@(Select-String -LiteralPath $report -Pattern '^PASS').Count+' passed')
}
