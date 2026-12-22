param([switch]$Preview,[switch]$RoomPreview,[switch]$CaptureRooms)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayIsolation-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ChatIsolation.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:ChatIsolation ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ChatIsolation.cs') (Join-Path $PSScriptRoot 'ChatIsolationS1.cs') (Join-Path $PSScriptRoot 'DiarySummaryTests.cs')
if($LASTEXITCODE){throw 'Isolation test compile failed'}
Copy-Item (Join-Path $root 'Source\Chat.xaml') (Join-Path $work 'Chat.xaml')
if($CaptureRooms){& $exe --rooms --capture}elseif($RoomPreview){& $exe --rooms}elseif($Preview){& $exe --preview}else{& $exe}
if($LASTEXITCODE){throw 'Isolation checks failed'}
