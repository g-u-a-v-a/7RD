param([switch]$Live)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $root ('Reports\ScreenLocate-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
$framework=Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework64\v4.0.30319'
$exe=Join-Path $work 'ScreenLocateTests.exe'
$files=@('Source\ScreenLocator.cs','Tests\SyntheticScreen.cs','Tests\ScreenMeasurement.cs','Tests\ScreenLocateTests.cs') | ForEach-Object {Join-Path $root $_}
& "$framework\csc.exe" /nologo /noconfig /target:exe /platform:x64 /codepage:65001 /r:System.dll,System.Core.dll,System.Drawing.dll,System.Net.Http.dll,System.Web.Extensions.dll ("/out:"+$exe) @files
if($LASTEXITCODE){throw 'Screen locate compile failed'}
if($Live){& $exe --live}else{& $exe}
if($LASTEXITCODE){throw 'Screen locate failed'}
