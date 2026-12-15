param([switch]$Preview,[switch]$Live,[int]$Observe=0)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayClock-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
if($Observe -gt 0){
 $exe=Join-Path $work 'Observe.exe'
 $testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
 & "$framework\csc.exe" /target:exe /main:ClockObservation ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ClockObservation.cs')
 if($LASTEXITCODE){throw 'Observation compile failed'}
 foreach($mode in 'off','empty','dual'){
  Start-Process -WindowStyle Hidden -FilePath $exe -ArgumentList $mode,$Observe -RedirectStandardOutput (Join-Path $work "$mode.log") -RedirectStandardError (Join-Path $work "$mode.err")
 }
 return
}
$exe=Join-Path $work 'ProactiveClockTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:ClockIntegrationTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ClockIntegrationTests.cs') (Join-Path $PSScriptRoot 'ClockObservation.cs') (Join-Path $PSScriptRoot 'ProactiveClockTests.cs') (Join-Path $PSScriptRoot 'ProactiveClockPreview.cs')
if($LASTEXITCODE){throw 'Proactive clock test compile failed'}
if($Preview){& $exe --preview}elseif($Live){& $exe --live}else{& $exe}
if($LASTEXITCODE){throw 'Proactive clock tests failed'}