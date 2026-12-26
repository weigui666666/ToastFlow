# SPDX-License-Identifier: GPL-3.0-only
param([switch]$Test,[string]$SdkRoot,[switch]$TestMotion)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$f=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if(!$SdkRoot){$SdkRoot=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10}
$meta=Get-ChildItem (Join-Path $SdkRoot 'UnionMetadata') -Directory | Where-Object {$_.Name -match '^10\.0\.\d+\.\d+$' -and [version]$_.Name -ge [version]'10.0.26100.0' -and (Test-Path (Join-Path $_.FullName 'Windows.winmd'))} | Sort-Object {[version]$_.Name} -Descending |Select-Object -First 1
if(!$meta){throw 'Windows SDK 10.0.26100.0 or newer required.'}
$refs=@('WPF\UIAutomationClient','WPF\UIAutomationTypes','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Xaml') | ForEach-Object {"/r:$f\$_.dll"}
$refs+="/r:$($meta.FullName)\Windows.winmd"
New-Item -Type Directory -Path bin -Force|Out-Null
$csc=Join-Path $f 'csc.exe'
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:assets\app.ico /win32manifest:src\app.manifest /out:bin\ToastFlow.exe @refs (Get-ChildItem src\*.cs).FullName
if($LASTEXITCODE){throw 'Build failed'}
if($Test){
 & $csc /nologo /target:exe /define:GUIDE /main:EdgeTests /out:bin\EdgeTests.exe @refs (Get-ChildItem src\*.cs).FullName tests\EdgeTests.cs
 if($LASTEXITCODE){throw 'Edge test build failed'}
 & .\bin\EdgeTests.exe
 if($LASTEXITCODE){throw 'Edge tests failed'}
 & $csc /nologo /target:exe /main:DeliveryTests /out:bin\DeliveryTests.exe @refs (Get-ChildItem src\*.cs).FullName tests\DeliveryTests.cs
 if($LASTEXITCODE){throw 'Delivery test build failed'}
 & .\bin\DeliveryTests.exe
 if($LASTEXITCODE){throw 'Delivery tests failed'}
 & $csc /nologo /target:exe /main:IconTests /out:bin\IconTests.exe @refs (Get-ChildItem src\*.cs).FullName tests\IconTests.cs
 if($LASTEXITCODE){throw 'Icon test build failed'}
 & .\bin\IconTests.exe
 if($LASTEXITCODE){throw 'Icon tests failed'}
 & $csc /nologo /out:bin\LayoutTests.exe src\Placement.cs tests\LayoutTests.cs
 if($LASTEXITCODE){throw 'Test build failed'}
 & .\bin\LayoutTests.exe
 if($LASTEXITCODE){throw 'Layout tests failed'}
 $p=Start-Process .\bin\ToastFlow.exe -ArgumentList '--test' -PassThru -Wait -WindowStyle Hidden -WorkingDirectory "$PSScriptRoot\bin"
 if($p.ExitCode){throw "UI checks failed: $($p.ExitCode)"}
 Write-Host 'PASS UI checks'
 & $csc /nologo /target:exe /main:StackingTests /win32manifest:src\app.manifest /out:bin\StackingTests.exe @refs (Get-ChildItem src\*.cs).FullName tests\StackingTests.cs
 if($LASTEXITCODE){throw 'Stacking test build failed'}
 & .\bin\StackingTests.exe
 if($LASTEXITCODE){throw 'Stacking tests failed'}
}
if($Test){
 & $csc /nologo /out:bin\WindowTests.exe src\ExistingWindow.cs tests\WindowTests.cs
 if($LASTEXITCODE){throw 'Window test build failed'}
 & .\bin\WindowTests.exe
 if($LASTEXITCODE){throw 'Window tests failed'}
}

if($TestMotion){
 & $csc /nologo /target:exe /optimize+ /main:FlightTests /win32manifest:src\app.manifest /out:bin\FlightTests.exe @refs (Get-ChildItem src\*.cs).FullName tests\FlightTests.cs
 if($LASTEXITCODE){throw 'Motion test build failed'}
 & .\bin\FlightTests.exe
 if($LASTEXITCODE){throw 'Motion tests failed'}
}
