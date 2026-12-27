$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayMood-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'MoodTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:MoodTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'MoodTests.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs')
if($LASTEXITCODE){throw 'Mood test compile failed'}
& $exe
if($LASTEXITCODE){throw 'Mood tests failed'}
