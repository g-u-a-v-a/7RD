[CmdletBinding(DefaultParameterSetName='Tests')]
param(
 [Parameter(ParameterSetName='Tests')][switch]$SyntheticOnly,
 [Parameter(ParameterSetName='Preview')][switch]$Preview,
 [Parameter(ParameterSetName='Quality')][switch]$Quality
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayRoomsS8-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'S8.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
if($SyntheticOnly){
 $testArgs=@($testArgs | Where-Object {$_ -notmatch 'MondaySeeds\.dpapi'}) + '/define:SYNTHETIC_ONLY'
}
& "$framework\csc.exe" /target:exe /main:WhaleDesk.ChatRoomsS8 "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'ChatRoomsS8.cs') (Join-Path $PSScriptRoot 'DesktopRecallTests.cs')
if($LASTEXITCODE){throw 'S8 compile failed'}
$mode=if($Preview){'preview'}elseif($Quality){'quality'}else{'test'}
& $exe $mode
if($LASTEXITCODE){throw 'S8 failed'}
