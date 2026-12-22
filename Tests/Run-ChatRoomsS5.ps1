param([switch]$Preview,[switch]$Benchmark,[ValidateSet(4096,8192)][int]$Limit=8192)
$ErrorActionPreference='Stop'
if($Preview -and $Benchmark){throw 'Choose one mode'}
$work=Join-Path $env:TEMP ('SundayRoomsS5-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$exe=Join-Path $work 'S5.exe'
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Security.dll /r:System.Web.Extensions.dll "/out:$exe" "$PSScriptRoot\..\Source\ChatRoomStore.cs" "$PSScriptRoot\..\Source\ChatRoomContext.cs" "$PSScriptRoot\ChatRoomsS5.cs"
if($LASTEXITCODE){throw 'S5 compile failed'}
$mode=if($Preview){'preview'}elseif($Benchmark){'benchmark'}else{'test'}
Write-Output "Synthetic directory: $work"
& $exe $mode $Limit
if($LASTEXITCODE){throw 'S5 failed'}
