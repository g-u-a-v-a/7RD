[CmdletBinding(DefaultParameterSetName='Tests')]
param(
 [Parameter(ParameterSetName='Local')][switch]$Local,
 [Parameter(ParameterSetName='Conversation')][switch]$ConversationPreview,
 [Parameter(ParameterSetName='ConversationLive')][switch]$ConversationLive,
 [Parameter(ParameterSetName='Quality')][switch]$Quality,
 [Parameter(ParameterSetName='Preview')][switch]$Preview,
 [Parameter(ParameterSetName='Live')][switch]$LivePreview
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$work=Join-Path $env:TEMP ('SundayDiscordSpeech-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
Write-Output "Isolated build: $work"
. (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $work 'WhaleDesk.exe')
$exe=Join-Path $work 'DiscordSpeechTests.exe'
$testArgs=@($arguments|Where-Object {$_ -notmatch '^/(out|target):'})
& "$framework\csc.exe" /target:exe /main:DiscordSpeechTests ("/out:"+$exe) @testArgs (Join-Path $PSScriptRoot 'DiscordSpeechTests.cs') (Join-Path $PSScriptRoot 'DiscordSpeechPreview.cs') (Join-Path $PSScriptRoot 'DiscordSpeechFixture.cs') (Join-Path $PSScriptRoot 'DiscordConversationQuality.cs')
if($LASTEXITCODE){throw 'Discord speech compile failed'}
if($Local){& $exe --local}elseif($ConversationPreview){& $exe --conversation}elseif($ConversationLive){& $exe --conversation-live}elseif($Quality){& $exe --quality}elseif($Preview){& $exe --preview}elseif($LivePreview){& $exe --live-preview}else{& $exe}
if($LASTEXITCODE){throw 'Discord speech tests failed'}
