$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('Sunday-Llama-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $PSScriptRoot '..\Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
'using System.IO;class Probe {static void Main(){File.WriteAllText("opened.txt",System.Diagnostics.Process.GetCurrentProcess().Id.ToString());}}' | Set-Content (Join-Path $work 'Probe.cs')
& "$framework\csc.exe" /nologo /target:winexe "/out:$work\SundayProbe.exe" (Join-Path $work 'Probe.cs')
if($LASTEXITCODE){throw 'Probe compile failed'}
& "$framework\csc.exe" /target:exe /main:WhaleDesk.LlamaLive "/out:$work\Live.exe" @testArgs (Join-Path $PSScriptRoot 'LlamaLive.cs')
if($LASTEXITCODE){throw 'Live compile failed'}
& "$work\Live.exe"
if($LASTEXITCODE){throw 'Live failed'}
