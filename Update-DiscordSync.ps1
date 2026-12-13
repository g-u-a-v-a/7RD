[CmdletBinding(SupportsShouldProcess)]
param()
function Get-SundayDigest([string]$LiteralPath) {
 $sha=[Security.Cryptography.SHA256]::Create()
 try { [pscustomobject]@{Hash=[BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($LiteralPath)))} }
 finally { $sha.Dispose() }
}
$ErrorActionPreference='Stop'
$destination=Join-Path $PSScriptRoot 'artifacts\Sunday-Discord'
$source=Join-Path $PSScriptRoot 'artifacts\Sunday-Discord-Sync'
$target=Join-Path $destination 'WhaleDesk.exe'
$release=Join-Path $source 'WhaleDesk.exe'
foreach($folder in @($source,$destination)){
 foreach($part in @('WhaleDesk.exe','Source\Chat.xaml','WhaleDesk.exe.config')){
  if(-not (Test-Path -LiteralPath (Join-Path $folder $part) -PathType Leaf)){throw "缺少 $part，未更新。"}
 }
}
foreach($part in @('Source\Chat.xaml','WhaleDesk.exe.config')){
 if((Get-SundayDigest -LiteralPath (Join-Path $source $part)).Hash -ne (Get-SundayDigest -LiteralPath (Join-Path $destination $part)).Hash){throw "版本不相容，請核對 $part。"}
}
$hash=(Get-SundayDigest -LiteralPath $release).Hash
if($hash -eq (Get-SundayDigest -LiteralPath $target).Hash){Write-Output '目前已是此版本。';return}
if(-not $PSCmdlet.ShouldProcess($target,'備份並更新 Sunday 主程式')){return}
if(Get-Process -Name WhaleDesk -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -eq $target }){throw '請先從系統匣退出 Sunday，再執行更新。'}
$unique=[Guid]::NewGuid().ToString('N')
$backup=Join-Path $destination ("WhaleDesk-"+$unique+".bak")
$stage=Join-Path $destination ("WhaleDesk-"+$unique+".tmp")
Copy-Item -LiteralPath $release -Destination $stage
if((Get-SundayDigest -LiteralPath $stage).Hash -ne $hash){throw '複製驗證失敗，未更新。'}
[IO.File]::Replace($stage,$target,$backup)
Write-Output "更新完成，原程式備份在 $backup"
Write-Output "請開啟 $target"
