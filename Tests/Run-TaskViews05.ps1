[CmdletBinding()]
param([switch]$Preview,[switch]$VerifyExpiry,[ValidateSet('Wide','Minimum','Empty','Desktop','Draft')][string]$Scenario='Wide')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-TaskViews05-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'TaskViews05.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.TaskViews05 "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'TaskViews05.cs') (Join-Path $PSScriptRoot 'Interaction03d.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs')
if($LASTEXITCODE){throw '05 compile failed'}
Copy-Item (Join-Path $root 'Source/Chat.xaml') (Join-Path $work 'Chat.xaml')
if($VerifyExpiry){ & $exe --expiry }elseif($Preview){ & $exe --preview $Scenario }else{ & $exe }
if($LASTEXITCODE){throw '05 preview or STA smoke test failed'}
