[CmdletBinding()]
param([string]$OutDir,[switch]$UI,[switch]$Soak,[string]$Unpacked)
$ErrorActionPreference='Stop'
if(!$OutDir){ $OutDir=Join-Path $PSScriptRoot '..\build\pilot-check' }
& "$PSScriptRoot\build.ps1" -OutDir $OutDir
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$opts=@('/nologo','/codepage:65001','/platform:x64','/warnaserror+',"/lib:$net\WPF",'/r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,UIAutomationProvider.dll,UIAutomationTypes.dll,System.Xaml.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Net.Http.dll,System.Web.dll,PipiDesk.exe')
Push-Location $OutDir
try {
    & "$net\csc.exe" @opts /out:Pilot.Tests.exe "/main:Program" "$PSScriptRoot\tests\Contract.cs"
    if($LASTEXITCODE){throw 'Test compile failed'}
    & .\Pilot.Tests.exe
    if($LASTEXITCODE){throw 'Offline tests failed'}
    if($Soak) {
        & "$net\csc.exe" @opts /out:Pilot.Tests.exe /main:Soak "$PSScriptRoot\tests\Soak.cs"
        if($LASTEXITCODE){throw 'Stress test build failed'}
        & .\Pilot.Tests.exe
        if($LASTEXITCODE){throw 'Stress test failed'}
    }
    if($UI) {
        & "$net\csc.exe" @opts /out:Pilot.Tests.exe /main:WindowTests "$PSScriptRoot\tests\Contract.cs" "$PSScriptRoot\tests\PanelTest.cs" "$PSScriptRoot\tests\DayTest.cs"
        if($LASTEXITCODE){throw 'WPF test compile failed'}
        & .\Pilot.Tests.exe
        if($LASTEXITCODE){throw 'WPF tests failed'}
        if($Unpacked){
            & "$net\csc.exe" @opts "/win32manifest:$PSScriptRoot\..\app.manifest" /out:Launch.exe "$PSScriptRoot\tests\Launch.cs"
            if($LASTEXITCODE){throw 'Launch test compile failed'}
            & .\Launch.exe $Unpacked
            if($LASTEXITCODE){throw 'Launch test failed'}
        }
    }
} finally {Pop-Location}
