[CmdletBinding(DefaultParameterSetName='Test')]
param(
 [Parameter(ParameterSetName='Preview')][switch]$Preview,
 [Parameter(ParameterSetName='Benchmark')][switch]$Benchmark,
 [Parameter(ParameterSetName='Observe')][switch]$Observe,
 [Parameter(ParameterSetName='Measure')][switch]$Measure,
 [Parameter(ParameterSetName='Regression')][switch]$Regression
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundaySchedule-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
if($Benchmark -or $Observe){
 $exe=Join-Path $work 'GpuBench.exe'
 $files=@('Source\DiaryGpu.cs','Source\DiaryIdleProbe.cs','Tests\DiaryGpuBench.cs') | ForEach-Object {Join-Path $root $_}
 & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /nowarn:0649 /platform:x64 /optimize+ /codepage:65001 ("/out:"+$exe) @files
 if($LASTEXITCODE){throw 'Probe compile failed'}
 if($Observe){& $exe observe}else{
  & $exe pdh
  if($LASTEXITCODE){throw 'PDH failed'}
  & $exe managed
 }
 if($LASTEXITCODE){throw 'Probe failed'}
 return
}
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
$name=if($Regression){'MemoryTests'}else{'DiaryScheduleTests'}
$exe=Join-Path $work ($name+'.exe')
& "$framework\csc.exe" /target:exe ("/main:"+$name) ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot ($name+'.cs'))
if($LASTEXITCODE){throw 'Test compile failed'}
if($Preview){& $exe --preview}
elseif($Measure){& $exe --measure}
elseif($Regression){
 $report=Join-Path $work 'MemoryTests.txt'
 & $exe $report $work
 Get-Content -LiteralPath $report -Encoding UTF8
}else{& $exe}
if($LASTEXITCODE){throw 'Test failed'}
