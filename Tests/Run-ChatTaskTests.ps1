param([string]$WorkDirectory=(Join-Path $PSScriptRoot ('..\artifacts\C-'+[guid]::NewGuid().ToString('N').Substring(0,12))),[switch]$SkipBuild)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$WorkDirectory=[IO.Path]::GetFullPath($WorkDirectory)
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
if(-not $SkipBuild){& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')}
New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source\Chat.xaml') -Force
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.Xaml.dll','System.Web.Extensions.dll','System.Net.Http.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll')|ForEach-Object{'/r:'+(Join-Path $fw $_)}
foreach($name in @('ChatTaskTests','ChatTaskProtocolTests','ChatTaskPanelTests')){
 $exe=Join-Path $WorkDirectory ($name+'.exe')
 & "$fw\csc.exe" /nologo /target:winexe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) ('/out:'+$exe) @refs (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
 $fixture=Join-Path $WorkDirectory ($name+'-'+[guid]::NewGuid().ToString('N'))
 $report=Join-Path $WorkDirectory ($name+'.txt')
 $second=if($name -eq 'ChatTaskPanelTests'){Join-Path $appDir 'Source\Chat.xaml'}else{$report}
 $test=Start-Process -FilePath $exe -ArgumentList @(('"'+$fixture+'"'),('"'+$second+'"')) -WindowStyle Hidden -PassThru
 if(-not $test.WaitForExit(30000)){$test.Kill();throw "$name timeout"}
 if($name -eq 'ChatTaskPanelTests'){
  Copy-Item -LiteralPath (Join-Path $fixture 'ChatTaskPanelTests.txt') -Destination $report -Force
  foreach($image in @('task-card.png','task-center.png')){if(Test-Path -LiteralPath (Join-Path $fixture $image)){Copy-Item -LiteralPath (Join-Path $fixture $image) -Destination (Join-Path $WorkDirectory $image) -Force}}
 }
 if($test.ExitCode -ne 0){Get-Content -LiteralPath $report;throw "$name failed"}
 Write-Output ($name+': '+@(Select-String -LiteralPath $report -Pattern '^PASS').Count+' passed')
}
