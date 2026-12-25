# SPDX-License-Identifier: GPL-3.0-only
param([string]$SdkRoot)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$f=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if(!$SdkRoot){$SdkRoot=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10}
$meta=Get-ChildItem (Join-Path $SdkRoot 'UnionMetadata') -Directory | Where-Object {$_.Name -match '^10\.0\.\d+\.\d+$' -and [version]$_.Name -ge [version]'10.0.26100.0' -and (Test-Path (Join-Path $_.FullName 'Windows.winmd'))} | Sort-Object {[version]$_.Name} -Descending |Select-Object -First 1
if(!$meta){throw 'Windows SDK 10.0.26100.0 or newer required.'}
$refs=@('WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Xaml') | ForEach-Object {"/r:$f\$_.dll"}
$refs+="/r:$($meta.FullName)\Windows.winmd"
New-Item -Type Directory -Path bin -Force|Out-Null
$csc=Join-Path $f 'csc.exe'

$sender=(Get-StartApps -Name 'Windows PowerShell'|Where-Object Name -eq 'Windows PowerShell').AppID
if(!$sender){throw 'Windows PowerShell shortcut missing'}
foreach($name in 'HistorySender','HistoryReader'){
 & $csc /nologo /target:exe "/out:bin\$name.exe" @refs tests\HistoryProbe.cs src\RoutePolicy.cs
 if($LASTEXITCODE){throw 'History probe compilation failed'}
}
$tag='tf'+[Guid]::NewGuid().ToString('N').Substring(0,14)
try{
 & .\bin\HistorySender.exe send $sender $tag
 if($LASTEXITCODE){throw 'Sender failed'}
 Start-Sleep -Milliseconds 900
 & .\bin\HistoryReader.exe read $sender $tag
 $rc=$LASTEXITCODE
}finally{
 & .\bin\HistorySender.exe clean $sender $tag
 if($LASTEXITCODE){throw 'Cleanup failed'}
}
exit $rc
