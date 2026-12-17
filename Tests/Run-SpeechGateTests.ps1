param([switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundaySpeech-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'SpeechGateTests.exe'
$testArgs=@($arguments|Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:SpeechGateTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'SpeechGateTests.cs') (Join-Path $PSScriptRoot 'SpeechGatePreview.cs')
if($LASTEXITCODE){throw 'Speech gate test compile failed'}
if($Preview){& $exe --preview}else{& $exe}
if($LASTEXITCODE){throw 'Speech gate tests failed'}
