param([switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayReference-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'DiaryReferenceTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:DiaryReferenceTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'DiaryReferenceTests.cs') (Join-Path $PSScriptRoot 'DiaryReferenceWindow.cs')
if($LASTEXITCODE){throw 'Diary reference test compile failed'}
if($Preview){& $exe --preview}else{& $exe}
if($LASTEXITCODE){throw 'Diary reference tests failed'}
