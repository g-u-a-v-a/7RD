param([string]$WorkDirectory=(Join-Path $env:TEMP ('SundayModelFirst-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$WorkDirectory=[IO.Path]::GetFullPath($WorkDirectory)
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source\Chat.xaml') -Force
& (Join-Path $appDir 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.Xaml.dll','System.Web.Extensions.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll')|ForEach-Object{'/r:'+(Join-Path $fw $_)}
foreach($name in @('OperationHelpTests','ModelFirstChatTests')){
 & "$fw\csc.exe" /nologo /target:winexe /codepage:65001 ('/r:'+(Join-Path $WorkDirectory 'WhaleDesk.exe')) ('/out:'+(Join-Path $WorkDirectory ($name+'.exe'))) @refs (Join-Path $PSScriptRoot ($name+'.cs'))
 if($LASTEXITCODE -ne 0){throw 'Test compile failed'}
}
$fixture=Join-Path $WorkDirectory ('Fixture-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $fixture 'Source') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $fixture 'Source\Chat.xaml')
'using System;using System.IO;class Marker {static void Main(){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launched.txt"),"started");}}' | Set-Content -LiteralPath (Join-Path $fixture 'Marker.cs')
& "$fw\csc.exe" /nologo /target:winexe ('/out:'+(Join-Path $fixture 'TestCompanion.exe')) (Join-Path $fixture 'Marker.cs')
if($LASTEXITCODE -ne 0){throw 'Marker compile failed'}
$test=Start-Process -FilePath (Join-Path $WorkDirectory 'ModelFirstChatTests.exe') -ArgumentList ('"'+$fixture+'"') -WindowStyle Hidden -PassThru
if(-not $test.WaitForExit(30000)){$test.Kill();throw 'Chat test timeout'}
Copy-Item -LiteralPath (Join-Path $fixture 'model-first-chat-tests.txt') -Destination (Join-Path $appDir 'ModelFirstChatTests.txt') -Force
Get-Content -LiteralPath (Join-Path $appDir 'ModelFirstChatTests.txt')
if($test.ExitCode -ne 0){throw 'Chat test failed'}
$fixture|Set-Content -LiteralPath (Join-Path $WorkDirectory 'last-chat-fixture.txt')
$helpFixture=Join-Path $WorkDirectory ('Help-'+[guid]::NewGuid().ToString('N'))
$report=Join-Path $appDir 'OperationHelpTests.txt'
$test=Start-Process -FilePath (Join-Path $WorkDirectory 'OperationHelpTests.exe') -ArgumentList @(('"'+$report+'"'),('"'+$helpFixture+'"')) -WindowStyle Hidden -PassThru
if(-not $test.WaitForExit(30000)){$test.Kill();throw 'Help test timeout'}
Get-Content -LiteralPath $report
if($test.ExitCode -ne 0){throw 'Help tests failed'}
