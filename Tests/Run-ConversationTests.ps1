param([switch]$Preview,[switch]$Local,[switch]$Quality)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundaySpeech-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'ConversationTests.exe'
$testArgs=@($arguments|Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:ConversationTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'ConversationTests.cs') (Join-Path $PSScriptRoot 'ConversationPreview.cs') (Join-Path $PSScriptRoot 'DiarySummaryTests.cs')
if($LASTEXITCODE){throw 'Conversation test compile failed'}
if($Local){& $exe --local}elseif($Quality){& $exe --quality}elseif($Preview){& $exe --preview}else{& $exe}
if($LASTEXITCODE){throw 'Conversation tests failed'}
