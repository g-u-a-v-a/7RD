param([string]$WorkDirectory = (Join-Path $env:TEMP 'SundayAnimationTests'),[string]$PreviewPath)
$ErrorActionPreference='Stop'
$appDir=Split-Path $PSScriptRoot -Parent
$fw='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
$exe=Join-Path $WorkDirectory 'AnimationTests.exe'
$argsList=@('/nologo','/target:exe','/codepage:65001',('/out:'+$exe),'/r:System.Web.Extensions.dll','/r:System.Xaml.dll',('/r:'+(Join-Path $fw 'WPF\PresentationCore.dll')),('/r:'+(Join-Path $fw 'WPF\PresentationFramework.dll')),('/r:'+(Join-Path $fw 'WPF\WindowsBase.dll')),(Join-Path $appDir 'Source\AnimatedSpirit.cs'),(Join-Path $PSScriptRoot 'AnimationTests.cs'))
& "$fw\csc.exe" @argsList
if($LASTEXITCODE -ne 0){throw 'Animation tests build failed'}
if(-not $PreviewPath){$PreviewPath=Join-Path $WorkDirectory 'Sunday-v2-states-preview.png'}
& $exe (Join-Path $appDir 'Assets\SundayV2') (Join-Path $appDir 'AnimationTests.txt') $PreviewPath
if($LASTEXITCODE -ne 0){throw 'Animation tests failed'}
