$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ConnectionTestPrerequisites.ps1')
$work=Join-Path ([IO.Path]::GetTempPath()) ('Sunday prerequisites '+[guid]::NewGuid().ToString('N'))
$base=Join-Path $work 'Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Path (Join-Path $base 'WPF') -Force | Out-Null
if((Get-ConnectionTestSkipReason Fixture '') -ne 'SKIP: Fixture requires Windows'){throw 'Missing Windows'}
Write-Output 'PASS missing Windows'
foreach($file in 'csc.exe','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll'){
 if((Get-ConnectionTestSkipReason Fixture $work) -ne "SKIP: Fixture requires .NET Framework 4.x (Framework64 missing $file)"){throw "Missing $file"}
 Write-Output "PASS missing $file"
 New-Item -ItemType File -Path (Join-Path $base $file) | Out-Null
}
if(Get-ConnectionTestSkipReason Fixture $work){throw 'Unexpected skip'}
Write-Output 'PASS complete fixture'
# Exercise only the early return in isolated copies. No build script or live app is present.
Set-Content -LiteralPath (Join-Path $work 'ConnectionTestPrerequisites.ps1') -Value 'function Get-ConnectionTestSkipReason($Suite) { "SKIP: $Suite fixture" }'
foreach($suite in 'StartupTests','CodexTests','HardeningTests','DesktopBehaviorTests','DesktopDiagnosticsTests'){
 $runner=if($suite -eq 'DesktopDiagnosticsTests'){'DesktopBehaviorTests'}else{$suite}
 $script=Join-Path $work "Run-$runner.ps1"
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Run-$runner.ps1") -Destination $script -Force
 $options=@{}
 if($suite -ne 'HardeningTests'){$options=@{WorkDirectory=$work;ReportInWorkDirectory=$true}}
 if($suite -eq 'DesktopDiagnosticsTests'){$options.DiagnosticsOnly=$true}
 $result=& $script @options
 if($result -ne "SKIP: $suite fixture"){throw "Missing skip for $suite"}
 if($options.Count){
  $report=Join-Path $work "$suite.txt"
  if([IO.File]::ReadAllText($report).TrimEnd() -ne $result){throw "Wrong report for $suite"}
  Set-Content -LiteralPath $report -Value 'PASS: stale' -Encoding UTF8
 }
 Write-Output "PASS $suite skip"
 try{& $script @options -RequireComplete | Out-Null;throw 'Strict mode returned'}
 catch{if($_.Exception.Message -ne "Incomplete test suite: $suite"){throw}}
 Write-Output "PASS $suite strict"
 if($options.Count){
  if([IO.File]::ReadAllText($report).TrimEnd() -ne $result){throw "Stale report after strict failure for $suite"}
  Write-Output "PASS $suite strict skip replaces stale report"
 }
}
if([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT){
 $previousTemp=$env:TEMP
 $previousTmp=$env:TMP
 try{
  $env:TEMP=$null
  $env:TMP=$work
  foreach($suite in 'Startup','Codex','DesktopBehavior'){
   $result=& (Join-Path $work "Run-${suite}Tests.ps1") -ReportInWorkDirectory
   if($result -ne "SKIP: ${suite}Tests fixture"){throw "Missing TEMP fallback for $suite"}
   $folder=if($suite -eq 'DesktopBehavior'){'SundayDesktopTests'}else{"Sunday${suite}Tests"}
   $fallback=Join-Path (Join-Path $work $folder) "${suite}Tests.txt"
   if([IO.File]::ReadAllText($fallback).TrimEnd() -ne $result){throw "Wrong fallback report for $suite"}
   Write-Output "PASS $suite default directory without TEMP"
  }
 }finally{
  $env:TEMP=$previousTemp
  $env:TMP=$previousTmp
 }
}
