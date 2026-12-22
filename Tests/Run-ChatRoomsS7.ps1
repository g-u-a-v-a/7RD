[CmdletBinding(DefaultParameterSetName='Tests')]
param(
 [Parameter(ParameterSetName='Preview')][switch]$Preview,
 [Parameter(ParameterSetName='Local')][switch]$Local
)
$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('SundayRoomsS7-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$exe=Join-Path $work 'S7.exe'
$files=@('ChatRoomStore','ChatRoomContext','ChatRoomSummary','RoomQwen','ChatRoomSchedule','DiaryIdleProbe','DiaryGpu','IdlePolicy') | ForEach-Object {Join-Path $PSScriptRoot "..\Source\$_.cs"}
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll "/out:$exe" @files "$PSScriptRoot\ChatRoomsS7.cs"
if($LASTEXITCODE){throw 'S7 compile failed'}
$mode=if($Preview){'preview'}elseif($Local){'Local'}else{'test'}
Write-Output "Synthetic directory: $work"
& $exe $mode
if($LASTEXITCODE){throw 'S7 failed'}
