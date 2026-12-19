param([switch]$Installed,[switch]$RequireComplete)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ConnectionTestPrerequisites.ps1')
$reason=Get-ConnectionTestSkipReason HardeningTests
if($reason){
 Write-Output $reason
 if($RequireComplete){throw 'Incomplete test suite: HardeningTests'}
 return
}
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path ([IO.Path]::GetTempPath()) ('SundayHardening-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'HardeningTests.exe'
$testArgs=@($arguments|Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:HardeningTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'HardeningTests.cs') (Join-Path $PSScriptRoot 'DiarySummaryTests.cs')
if($LASTEXITCODE){throw 'Hardening tests failed to compile'}
if($Installed){& $exe --installed}else{& $exe}
if($LASTEXITCODE){throw 'Hardening tests failed'}
