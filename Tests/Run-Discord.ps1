param([switch]$LiveModel,[switch]$LiveGateway)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$out=Join-Path $env:TEMP ("SundayDiscord-"+[guid]::NewGuid().ToString("N"))
New-Item -Path $out -ItemType Directory -Force | Out-Null
& (Join-Path $root 'Build.ps1') -OutputPath (Join-Path $out 'WhaleDesk.exe')
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /codepage:65001 "/out:$out\DiscordSmoke.exe" "/r:$out\WhaleDesk.exe" /r:System.Web.Extensions.dll "$PSScriptRoot\DiscordSmoke.cs"
if($LASTEXITCODE){throw 'Compile failed'}
$options=@()
if($LiveModel){$options+='live'}
if($LiveGateway){$options+='gateway'}
& "$out\DiscordSmoke.exe" @options
if($LASTEXITCODE){throw 'Tests failed'}
