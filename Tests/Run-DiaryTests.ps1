param([switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayDiary-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'DiaryTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:DiaryTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'DiaryTests.cs')
if($LASTEXITCODE){throw 'Diary tests failed to compile'}
if($Preview){& $exe --preview}else{& $exe}
if($LASTEXITCODE){throw 'Diary tests failed'}
