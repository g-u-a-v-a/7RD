$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayPrivateDiary-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
$unexpected=Get-ChildItem (Join-Path $root 'Source') -Filter '*.cs' |
 Where-Object {$_.Name -notin 'PrivateDiary.cs','PrivateDiaryPanel.cs','DiaryPanel.cs','MemoryPanel.cs','DiarySummaryWindow.cs'} |
 Select-String -Pattern 'PrivateDiary|Diary[/\\]Private'
if($unexpected){throw "Unexpected private diary consumer: $unexpected"}
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'PrivateDiaryTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:PrivateDiaryTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'PrivateDiaryTests.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs')
if($LASTEXITCODE){throw 'Private diary test compile failed'}
& $exe
if($LASTEXITCODE){throw 'Private diary tests failed'}
