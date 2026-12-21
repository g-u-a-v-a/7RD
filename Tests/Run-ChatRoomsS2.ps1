[CmdletBinding(DefaultParameterSetName='Tests')]
param([Parameter(ParameterSetName='Preview')][switch]$Preview,
      [Parameter(ParameterSetName='Stress')][switch]$Stress)
$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('SundayRooms-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
$exe=Join-Path $work 'Rooms.exe'
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /codepage:65001 /platform:x64 /r:System.Security.dll /r:System.Web.Extensions.dll "/out:$exe" "$PSScriptRoot\..\Source\ChatRoomStore.cs" "$PSScriptRoot\ChatRoomsS2.cs"
if($LASTEXITCODE){throw 'S2 compile failed'}
if($Preview){& $exe preview}elseif($Stress){& $exe stress}else{& $exe test}
if($LASTEXITCODE){throw 'S2 failed'}
