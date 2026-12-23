[CmdletBinding(DefaultParameterSetName='Tests')]
param(
 [Parameter(ParameterSetName='Preview')][switch]$Preview,
 [Parameter(ParameterSetName='Local')][switch]$Local
)
$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('SundayRoomsS7-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$exe=Join-Path $work 'S7.exe'
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.ChatRoomsS7 "/out:$exe" @testArgs "$root\Source\ChatRoomSchedule.cs" "$PSScriptRoot\ChatRoomsS7.cs"
if($LASTEXITCODE){throw 'S7 compile failed'}
$mode=if($Preview){'preview'}elseif($Local){'Local'}else{'test'}
Write-Output "Synthetic directory: $work"
& $exe $mode
if($LASTEXITCODE){throw 'S7 failed'}
