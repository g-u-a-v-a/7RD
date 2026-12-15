[CmdletBinding(DefaultParameterSetName='Tests')]
param(
 [Parameter(ParameterSetName='Live')][switch]$Live,
 [Parameter(ParameterSetName='Preview')][switch]$Preview
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayAutomatic-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'DiaryAutomaticTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:DiaryAutomaticTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'DiaryAutomaticTests.cs') (Join-Path $PSScriptRoot 'DiaryAutoLive.cs')
if($LASTEXITCODE){throw 'Auto summary test compile failed'}
if($Live){& $exe --live}
elseif($Preview){& $exe --preview}
else{& $exe}
if($LASTEXITCODE){throw 'Auto summary tests failed'}
