param([string]$WorkDirectory=(Join-Path $env:TEMP ('SundayAway-'+[guid]::NewGuid().ToString('N'))),[switch]$RestrictedEnvironment)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$WorkDirectory=[IO.Path]::GetFullPath($WorkDirectory)
New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source') -Force
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs=@('Microsoft.CSharp.dll','System.Xaml.dll','System.Web.Extensions.dll','System.Net.Http.dll','System.Drawing.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll')|ForEach-Object{'/r:'+(Join-Path $fw $_)}
foreach($name in @('AwayBrokerTests','AwaySetupTests','AwayFlowTests','AwayPanelTests','AwayButtonTargetTests','AwayMultiGameBrokerTests','AwayMultiGameFlowTests','AwayProcessTests')){
 $assembly=if($name -in @('AwayBrokerTests','AwaySetupTests','AwayProcessTests','AwayMultiGameBrokerTests')){'SundayApprovedRunner.exe'}else{'WhaleDesk.exe'}
 & "$fw\csc.exe" /nologo /target:winexe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory $assembly)) ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) @refs (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
 $report=Join-Path $WorkDirectory ($name+'.txt')
 if($RestrictedEnvironment -and $name -eq 'AwayProcessTests'){
  $reason='SKIP: AwayProcessTests (-RestrictedEnvironment, requires job breakaway and WMI)'
  Set-Content -LiteralPath $report -Value $reason -Encoding UTF8
  Write-Output $reason
  continue
 }
 $fixture=Join-Path $env:TEMP ('awaytest-'+[guid]::NewGuid().ToString('N'))
 $testArguments=@(('"'+$fixture+'"'),('"'+$report+'"'))
 if($RestrictedEnvironment -and $name -eq 'AwaySetupTests'){$testArguments+='--restricted'}
 $test=Start-Process -FilePath (Join-Path $WorkDirectory ($name+'.exe')) -ArgumentList $testArguments -WindowStyle Hidden -PassThru
 if(-not $test.WaitForExit(90000)){$test.Kill();throw "$name timeout"}
 if($name -eq 'AwayPanelTests'){Copy-Item -LiteralPath (Join-Path $fixture 'AwayPanelTests.txt') -Destination $report -Force;if($test.ExitCode -eq 0){Copy-Item -LiteralPath (Join-Path $fixture 'away-panel.png') -Destination (Join-Path $WorkDirectory 'away-panel.png') -Force}}
 if($test.ExitCode -ne 0){Get-Content -LiteralPath $report;throw "$name failed"}
 Get-Content -LiteralPath $report | Where-Object {$_ -match '^SKIP:'}
 Write-Output ($name+': '+@(Select-String -LiteralPath $report -Pattern '^PASS').Count+' passed')
}
