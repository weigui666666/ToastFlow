# SPDX-License-Identifier: GPL-3.0-only
param([switch]$TemporaryProtocol,[string]$SdkRoot)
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
foreach($name in 'RouteClient','RouteReceiver'){
 $target=if($name -eq 'RouteReceiver'){'winexe'}else{'exe'}
 & $csc /nologo "/target:$target" "/out:bin\$name.exe" @refs tests\RouteProbe.cs
 if($LASTEXITCODE){throw 'Route probe compilation failed'}
}
$tag='tf'+[Guid]::NewGuid().ToString('N').Substring(0,14)
$path="Software\Classes\$tag"
$exe=(Resolve-Path .\bin\RouteReceiver.exe).Path
$hk=[Microsoft.Win32.Registry]::CurrentUser
$created=$false
$ready=[Threading.EventWaitHandle]::new($false,'ManualReset',$tag+'ready')
$uri=[Threading.EventWaitHandle]::new($false,'ManualReset',$tag+'uri')
$ok=$false
try{
 & .\bin\RouteClient.exe send $tag $sender
 if($LASTEXITCODE){throw 'Test notification failed'}
 Start-Sleep -Milliseconds 700
 if($TemporaryProtocol){
  if([Microsoft.Win32.Registry]::ClassesRoot.OpenSubKey($tag)){throw 'Protocol already exists'}
  $key=$hk.CreateSubKey($path)
  $created=$true
  try{
   $key.SetValue('','URL:ToastFlow local test')
   $key.SetValue('URL Protocol','')
   $cmd=$key.CreateSubKey('shell\open\command')
   try{$cmd.SetValue('',('"'+$exe+'" receive '+$tag+' "%1"'))}finally{$cmd.Close()}
  }finally{$key.Close()}
  try{
   & .\bin\RouteClient.exe protocol $tag $sender
   $got=($LASTEXITCODE -eq 0 -and $uri.WaitOne(5000))
   Write-Host "Windows URI exact destination received=$got"
  }finally{
   $hk.DeleteSubKeyTree($path,$false)
   $created=$false
   Write-Host "Temporary protocol removed=$($null -eq $hk.OpenSubKey($path))"
  }
 }
 $hostProcess=Start-Process -FilePath $exe -ArgumentList @('serve',$tag) -WindowStyle Hidden -PassThru
 if(!$ready.WaitOne(4000)){throw 'Local test COM server not ready'}
 & .\bin\RouteClient.exe reply $tag $sender
 $sent=$LASTEXITCODE
 $ok=$sent -eq 0 -and $hostProcess.WaitForExit(4500) -and $hostProcess.ExitCode -eq 0
 Write-Host "Local COM exact reply received=$ok"
}finally{
 if($created){$hk.DeleteSubKeyTree($path,$false)}
 & .\bin\RouteClient.exe clean $tag $sender
 $clean=$LASTEXITCODE -eq 0
 Write-Host "Test notifications removed=$clean"
 $ready.Dispose()
 $uri.Dispose()
}
if(!$clean -or !$ok -or ($TemporaryProtocol -and !$got)){exit 1}
