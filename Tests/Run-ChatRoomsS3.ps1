param([switch]$Preview)
$ErrorActionPreference='Stop'
$work=Join-Path $env:TEMP ('SundayRoomsS3-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$exe=Join-Path $work 'RoomsS3.exe'
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('System.Security.dll','System.Web.Extensions.dll','System.Xaml.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll') | ForEach-Object { '/r:'+(Join-Path $fw $_) }
& "$fw\csc.exe" /nologo /optimize+ /codepage:65001 /platform:x64 @refs "/out:$exe" "/resource:$PSScriptRoot\..\Source\ChatRooms.xaml,ChatRooms.xaml" "$PSScriptRoot\..\Source\ChatRoomStore.cs" "$PSScriptRoot\..\Source\ChatRoomsWindow.cs" "$PSScriptRoot\ChatRoomsS3.cs"
if($LASTEXITCODE){throw 'S3 compile failed'}
if($Preview){& $exe preview}else{& $exe test}
if($LASTEXITCODE){throw 'S3 failed'}
