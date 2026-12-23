[CmdletBinding(DefaultParameterSetName='Tests')]
param([Parameter(ParameterSetName='Benchmark')][switch]$Benchmark,
      [Parameter(ParameterSetName='Preview')][switch]$TimePreview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $env:TEMP ('SundaySpeed-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir|Out-Null
Write-Output "Isolation: $dir"
. (Join-Path $root 'Build.ps1') -OutputPath "$dir\WhaleDesk.exe" | Out-File "$dir\build.log"
$testArgs=@($arguments|Where-Object {$_ -notmatch '^/(out|target):'})
$name=if($Benchmark){'ChatSpeedProbe'}else{'LocalTimeTests'}
$extra=@()
if(!$Benchmark){$extra+=Join-Path $PSScriptRoot 'DiarySummaryTests.cs'}
& "$framework\csc.exe" /target:exe "/main:$name" "/out:$dir\$name.exe" @testArgs "$PSScriptRoot\$name.cs" @extra
if($LASTEXITCODE){throw 'compile failed'}
if($Benchmark -and 'qwen3.5-9b-q4' -notin (Invoke-RestMethod http://127.0.0.1:1234/api/v1/models -TimeoutSec 5 -MaximumRedirection 0).models.loaded_instances.id){throw 'Load qwen3.5-9b-q4 first'}
$flags=@()
if($TimePreview){$flags+='--preview'}
& "$dir\$name.exe" @flags | Tee-Object "$dir\results.txt"
if($LASTEXITCODE){throw 'test failed'}