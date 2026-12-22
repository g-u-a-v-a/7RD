[CmdletBinding(DefaultParameterSetName='Tests')]
param(
 [Parameter(ParameterSetName='Preview')][switch]$Preview,
 [Parameter(ParameterSetName='Quality')][switch]$Quality
)
$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('SundayRoomsS6-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$exe=Join-Path $work 'S6.exe'
$files=@('ChatRoomStore','ChatRoomContext','ChatRoomSummary','RoomQwen') | ForEach-Object {Join-Path $PSScriptRoot "..\Source\$_.cs"}
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll "/out:$exe" @files "$PSScriptRoot\ChatRoomsS6.cs" "$PSScriptRoot\SummaryTests.cs"
if($LASTEXITCODE){throw 'S6 compile failed'}
$mode=if($Preview){'preview'}elseif($Quality){'quality'}else{'test'}
Write-Output "Synthetic directory: $work"
& $exe $mode
if($LASTEXITCODE){throw 'S6 failed'}
