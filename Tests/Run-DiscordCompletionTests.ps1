param([string]$WorkDirectory=(Join-Path $env:TEMP ('SundayCompletion-'+[guid]::NewGuid().ToString('N'))))
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Path $WorkDirectory -Force | Out-Null
# Compile the fixture with the same source list to exercise internal, in-memory consent.
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $WorkDirectory 'WhaleDesk.exe')
$exe=Join-Path $WorkDirectory 'DiscordCompletionTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:DiscordCompletionTests ("/out:"+$exe) @testArgs (Join-Path $root 'Tests\DiscordCompletionTests.cs')
if($LASTEXITCODE){throw 'Completion test compile failed'}
& $exe (Join-Path $WorkDirectory ([guid]::NewGuid().ToString('N')))
if($LASTEXITCODE){throw 'Completion test failed'}
