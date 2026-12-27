$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayFootprints-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
$unexpected=Get-ChildItem (Join-Path $root 'Source') -Filter '*.cs' -Recurse |
 Where-Object {$_.Name -notin 'FootprintSession.cs','FootprintPanel.cs','MemoryPanel.cs'} |
 Select-String -Pattern 'Footprint(Session|Panel|Trial)|窗台足跡'
if($unexpected){throw "Unexpected footprint consumer: $unexpected"}
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'FootprintTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:FootprintTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'FootprintTests.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs')
if($LASTEXITCODE){throw 'Footprint test compile failed'}
& $exe
if($LASTEXITCODE){throw 'Footprint tests failed'}
