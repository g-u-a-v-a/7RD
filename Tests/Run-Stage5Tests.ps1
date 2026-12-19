param([string]$WorkDirectory=(Join-Path $env:TEMP ('SundayStage5-'+[guid]::NewGuid().ToString('N'))), [string]$PreviewImage, [switch]$SkipBuild)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$WorkDirectory=[IO.Path]::GetFullPath($WorkDirectory)
New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
if(-not $SkipBuild){& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')}
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source\Chat.xaml') -Force
if(-not $PreviewImage){$PreviewImage=Join-Path $appDir 'Assets\Sunday-preview.png'}
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.Xaml.dll','System.Web.Extensions.dll','System.Net.Http.dll','System.Drawing.dll','System.Windows.Forms.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll')|ForEach-Object{'/r:'+(Join-Path $fw $_)}
foreach($name in @('Stage5Tests','Stage5Probe','Stage5LaunchTests','Stage5PanelTests')){
 & "$fw\csc.exe" /nologo /target:winexe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) @refs (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw "$name compile failed"}
}
foreach($name in @('Stage5Tests','Stage5LaunchTests','Stage5PanelTests')){
 $fixture=Join-Path $env:TEMP ('s5-'+[guid]::NewGuid().ToString('N'))
 $report=Join-Path $WorkDirectory ($name+'.txt')
 $argsList=@($fixture,$report)
 if($name -eq 'Stage5LaunchTests'){$argsList=@($fixture,(Join-Path $WorkDirectory 'Stage5Probe.exe'),$report)}
 if($name -eq 'Stage5PanelTests'){$argsList=@($fixture,$PreviewImage)}
 $test=Start-Process -FilePath (Join-Path $WorkDirectory ($name+'.exe')) -ArgumentList ($argsList|ForEach-Object{'"'+$_+'"'}) -WindowStyle Hidden -PassThru
 $timeout=if($name -eq 'Stage5LaunchTests'){120000}else{30000}
 # Non-blocking caller can poll this script while a local-model test is running.
 if(-not $test.WaitForExit($timeout)){$test.Kill();throw "$name timeout"}
 if($name -eq 'Stage5PanelTests'){Copy-Item -LiteralPath (Join-Path $fixture 'Stage5PanelTests.txt') -Destination $report -Force;foreach($image in @('vision-chat.png','launcher-chat.png')){if(Test-Path -LiteralPath (Join-Path $fixture $image)){Copy-Item -LiteralPath (Join-Path $fixture $image) -Destination (Join-Path $WorkDirectory $image) -Force}}}
 if($test.ExitCode -ne 0){Get-Content -LiteralPath $report;throw "$name failed"}
 Write-Output ($name+': '+@(Select-String -LiteralPath $report -Pattern '^PASS').Count+' passed')
}
