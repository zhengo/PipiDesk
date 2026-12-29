[CmdletBinding()]
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'build'),
    [switch]$Test,
    [switch]$IconOnly
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path $compiler)) { throw 'Requires Windows x64 and .NET Framework 4.8.' }
$root = Split-Path -Parent $PSScriptRoot
$OutDir = (New-Item -ItemType Directory -Path $OutDir -Force).FullName
$options = @('/nologo', '/warnaserror+', '/optimize+', '/platform:x64', '/codepage:65001',
    "/lib:$framework\WPF", '/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll',
    '/r:System.Xml.Linq.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll',
    "/win32manifest:$PSScriptRoot\app.manifest")
$art = "/resource:$root\shared\art\xiaopi.svg,xiaopi.svg"
function Invoke-DotDeskCompiler([string[]]$Sources) {
    & $compiler @options @Sources
    if ($LASTEXITCODE -ne 0) { throw 'C# build failed' }
}
Invoke-DotDeskCompiler @("/out:$OutDir\MakeIcon.exe", $art, "$PSScriptRoot\tools\Icon.cs", "$PSScriptRoot\src\Character.cs")
& "$OutDir\MakeIcon.exe" "$OutDir\DotDesk.ico"
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed' }
if ($IconOnly) { return }
$files = @('Character','Conversation','Desktop','Pet','Program','Settings') | ForEach-Object { "$PSScriptRoot\src\$_.cs" }
Invoke-DotDeskCompiler (@('/target:winexe', "/out:$OutDir\DotDesk.exe", "/win32icon:$OutDir\DotDesk.ico",
    "/resource:$PSScriptRoot\src\Settings.xaml,Settings.xaml", $art) + $files)
if ($Test) {
    Invoke-DotDeskCompiler @("/out:$OutDir\Launch.exe", "$PSScriptRoot\tests\Launch.cs")
    Invoke-DotDeskCompiler @("/out:$OutDir\DotDesk.Tests.exe", "/r:$OutDir\DotDesk.exe", "$PSScriptRoot\tests\Tests.cs")
    & "$OutDir\DotDesk.Tests.exe" "$root\shared\contracts\links.tsv" "$OutDir"
    if ($LASTEXITCODE -ne 0) { throw 'DotDesk tests failed' }
}
