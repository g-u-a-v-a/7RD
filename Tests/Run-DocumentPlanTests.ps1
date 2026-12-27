$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayDocuments-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'DocumentPlanTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
$testArgs+='/reference:'+(Join-Path $framework 'WPF\UIAutomationProvider.dll')
& "$framework\csc.exe" /target:exe /main:DocumentPlanTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'DocumentPlanTests.cs') (Join-Path $PSScriptRoot 'DocumentMoveTests.cs')
if($LASTEXITCODE){throw 'Document plan compile failed'}
$fixture=New-Item -ItemType Directory -Path (Join-Path $work 'Fixture')
$outside=New-Item -ItemType Directory -Path (Join-Path $work 'Outside')
New-Item -ItemType Junction -Path (Join-Path $fixture.FullName 'link') -Target $outside.FullName | Out-Null
$escape=New-Item -ItemType Directory -Path (Join-Path $work 'Escape')
$empty=New-Item -ItemType Directory -Path (Join-Path $work 'Empty')
New-Item -ItemType Junction -Path (Join-Path $escape.FullName '整理後') -Target $empty.FullName | Out-Null
& $exe $fixture.FullName $outside.FullName (Join-Path $root 'Source') $escape.FullName $empty.FullName
if($LASTEXITCODE){throw 'Document plan tests failed'}
