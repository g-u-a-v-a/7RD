[CmdletBinding(DefaultParameterSetName='Tests')]
param([Parameter(ParameterSetName='Preview')][switch]$Preview,[Parameter(ParameterSetName='Live')][switch]$Live)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayQuestion-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
New-Item -ItemType Directory -Path (Join-Path $work 'Source') | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'Source\Chat.xaml') -Destination (Join-Path $work 'Source')
$exe=Join-Path $work 'DiaryQuestionTests.exe'
$testArgs=@($arguments | Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:DiaryQuestionTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'DiaryQuestionTests.cs') (Join-Path $PSScriptRoot 'DiarySummaryTests.cs')
if($LASTEXITCODE){throw 'Question test compile failed'}
if($Live){& $exe --live}
elseif($Preview){& $exe --preview}
else{& $exe}
if($LASTEXITCODE){throw 'Question tests failed'}
