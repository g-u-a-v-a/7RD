param([string]$WorkDirectory = (Join-Path $env:TEMP 'SundayDesktopTests'))
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Path (Join-Path $WorkDirectory 'Source') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $appDir 'Source\Chat.xaml') -Destination (Join-Path $WorkDirectory 'Source\Chat.xaml') -Force
$refs=@('System.dll','System.Core.dll','System.Security.dll','System.Xaml.dll','System.Net.Http.dll','System.Web.Extensions.dll','System.Drawing.dll','System.Windows.Forms.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll')|ForEach-Object{Join-Path $fw $_}
$refs+=@('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll')|ForEach-Object{Join-Path "$fw\WPF" $_}
$exe=Join-Path $WorkDirectory 'DesktopBehaviorTests.exe'
$arguments=@('/nologo','/target:winexe','/main:DesktopBehaviorTests','/platform:x64','/codepage:65001',('/out:'+$exe),('/win32icon:'+(Join-Path $appDir 'WhaleDesk.ico')))
foreach($r in $refs){$arguments+=('/reference:'+$r)}
$arguments+=@(Get-ChildItem -LiteralPath (Join-Path $appDir 'Source') -Filter '*.cs' | ForEach-Object{$_.FullName})
$arguments+=(Join-Path $PSScriptRoot 'DesktopBehaviorTests.cs')
& "$fw\csc.exe" @arguments
if($LASTEXITCODE -ne 0){throw 'Desktop behavior test build failed'}
$report=Join-Path $appDir 'DesktopBehaviorTests.txt'
$test=Start-Process -FilePath $exe -ArgumentList ('"'+$report+'"') -WindowStyle Hidden -PassThru
if(-not $test.WaitForExit(30000)){$test.Kill();throw 'Desktop behavior tests timed out'}
Get-Content -LiteralPath $report
if($test.ExitCode -ne 0){throw 'Desktop behavior tests failed'}
