$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-CloudTrial-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'CloudTrialTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.CloudTrialTests "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'CloudTrialTests.cs')
if($LASTEXITCODE){throw 'Cloud trial compile failed'}
& $exe
if($LASTEXITCODE){throw 'Cloud trial tests failed'}
