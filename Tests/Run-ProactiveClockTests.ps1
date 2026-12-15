param([switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayClock-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ProactiveClockTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:ProactiveClockTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ProactiveClockTests.cs') (Join-Path $PSScriptRoot 'ProactiveClockPreview.cs')
if($LASTEXITCODE){throw 'Proactive clock test compile failed'}
if($Preview){& $exe --preview}else{& $exe}
if($LASTEXITCODE){throw 'Proactive clock tests failed'}
