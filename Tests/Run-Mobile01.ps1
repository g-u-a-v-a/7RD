[CmdletBinding(DefaultParameterSetName='Tests')]
param([Parameter(ParameterSetName='Browser')][switch]$Preview,
 [Parameter(ParameterSetName='Desktop',Mandatory=$true)]
 [ValidateSet('Off','Empty','Paired','Confirm','Error')][string]$Desktop,
 [Parameter(ParameterSetName='Desktop')][switch]$Capture)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('Sunday-Mobile01-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Synthetic directory: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'Mobile01.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):' -and $_ -notmatch 'MondaySeeds\.dpapi'})
& "$framework\csc.exe" /target:exe /main:WhaleDesk.Mobile01 "/out:$exe" @testArgs (Join-Path $PSScriptRoot 'Mobile01.cs') (Join-Path $PSScriptRoot 'Mobile05.cs')
if($LASTEXITCODE){throw 'Mobile01 compile failed'}
if($Desktop){
 $mode=if($Capture){'capture'}else{'desktop'}
 & $exe $mode $Desktop
}elseif($Preview){ & $exe preview }else{ & $exe test }
if($LASTEXITCODE){throw 'Mobile01 failed'}
