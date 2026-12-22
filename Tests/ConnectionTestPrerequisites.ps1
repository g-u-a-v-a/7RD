function Get-ConnectionTestSkipReason {
 param([string]$Suite,[string]$WindowsDirectory=([Environment]::GetFolderPath('Windows')))
 if(-not $WindowsDirectory){return "SKIP: $Suite requires Windows"}
 $base=Join-Path $WindowsDirectory 'Microsoft.NET\Framework64\v4.0.30319'
 foreach($file in 'csc.exe','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll'){
  if(-not (Test-Path -LiteralPath (Join-Path $base $file) -PathType Leaf -ErrorAction Stop)){
   return "SKIP: $Suite requires .NET Framework 4.x (Framework64 missing $file)"
  }
 }
}
