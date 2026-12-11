$ErrorActionPreference='Stop'
$appRoot=Split-Path $PSScriptRoot -Parent
Copy-Item -LiteralPath (Join-Path $appRoot 'Assets\SundayV2\Sunday.ico') -Destination (Join-Path $appRoot 'WhaleDesk.ico') -Force
Write-Output 'Copied the supplied Sunday v2 icon. Run Build.ps1 to embed it.'
