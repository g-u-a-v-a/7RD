$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayLivelyOverview-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'LivelyOverviewTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:LivelyOverviewTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'LivelyOverviewTests.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs')
if($LASTEXITCODE){throw 'LivelyOverview test compile failed'}
& $exe
if($LASTEXITCODE){throw 'LivelyOverview tests failed'}
