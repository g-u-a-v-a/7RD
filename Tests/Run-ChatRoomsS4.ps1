param([switch]$Preview)
$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('SundayRoomsS4-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$exe=Join-Path $work 'S4.exe'
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /define:S4_PREVIEW /platform:x64 /codepage:65001 /r:System.Security.dll /r:System.Web.Extensions.dll "/out:$exe" "$PSScriptRoot\..\Source\ChatRoomStore.cs" "$PSScriptRoot\..\Source\ChatRoomMigration.cs" "$PSScriptRoot\ChatRoomsS4.cs"
if($LASTEXITCODE){throw 'S4 compile failed'}
if($Preview){& $exe preview}else{& $exe test}
if($LASTEXITCODE){throw 'S4 failed'}
