[CmdletBinding()]
param([string]$OutDir)
$ErrorActionPreference='Stop'
if(!$OutDir){ $OutDir=Join-Path $PSScriptRoot '..\build\slack-pilot' }
$win = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $win
$out = (New-Item -ItemType Directory -Force -Path $OutDir).FullName
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$win\build.ps1" -OutDir $out -IconOnly
$flags=@('/nologo','/codepage:65001','/platform:x64','/warnaserror+','/optimize+',
    "/lib:$net\WPF", "/win32manifest:$win\app.manifest",
    '/r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll',
    '/r:Microsoft.CSharp.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Xml.Linq.dll,System.Net.Http.dll,System.Web.dll,System.Web.Extensions.dll')
& "$net\csc.exe" @flags "/out:$out\DrawPack.exe" "$PSScriptRoot\DrawPack.cs" "$PSScriptRoot\Costume.cs" "$win\src\Character.cs" "/resource:$root\shared\art\xiaopi.svg,xiaopi.svg"
if($LASTEXITCODE){throw 'Art compiler failed'}
& "$out\DrawPack.exe" "$out\layers.bin"
if($LASTEXITCODE){throw 'Art bake failed'}
$src=@("$win\src\Character.cs","$win\src\Desktop.cs","$PSScriptRoot\Companion.cs",
    "$PSScriptRoot\Login.cs","$PSScriptRoot\Slack.cs","$PSScriptRoot\Preferences.cs","$PSScriptRoot\Panel.cs","$PSScriptRoot\Profile.cs","$PSScriptRoot\Speech.cs","$PSScriptRoot\Movement.cs","$PSScriptRoot\Day.cs","$PSScriptRoot\Reminders.cs","$PSScriptRoot\ReminderVoice.cs","$PSScriptRoot\Play.cs","$PSScriptRoot\Roam.cs","$PSScriptRoot\PetMenu.cs","$PSScriptRoot\Surface.cs","$PSScriptRoot\WindowLink.cs","$PSScriptRoot\Report.cs","$PSScriptRoot\Sharing.cs","$PSScriptRoot\PartnerApi.cs","$PSScriptRoot\PartnerCenter.cs","$PSScriptRoot\Models.cs","$PSScriptRoot\RhythmPage.cs","$PSScriptRoot\About.cs")
& "$net\csc.exe" @flags /target:winexe "/resource:$root\LICENSE,LICENSE" "/resource:$root\shared\product.json,product.json" "/resource:$out\layers.bin,layers" "/out:$out\PipiDesk.exe" "/win32icon:$out\DotDesk.ico" "/resource:$root\shared\art\xiaopi.svg,xiaopi.svg" "/resource:$PSScriptRoot\Panel.xaml,Panel.xaml" "/resource:$PSScriptRoot\Options.xaml,Options.xaml" @src
if ($LASTEXITCODE -ne 0) { throw 'Slack pilot build failed' }
