param([string]$OutDir,[switch]$Test)
$ErrorActionPreference='Stop'
if(!$OutDir){$OutDir=Join-Path $PSScriptRoot '..\build\installer'}
$out=(New-Item -ItemType Directory -Force -Path $OutDir).FullName
& "$PSScriptRoot\..\slack-pilot\build.ps1" -OutDir $out
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$setup=Join-Path $out 'PipiDesk-0.15.1-windows-x64-setup.exe'
& "$net\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /warnaserror+ /optimize+ /r:Microsoft.CSharp.dll,System.Windows.Forms.dll "/out:$setup" "/win32icon:$out\DotDesk.ico" "/win32manifest:$PSScriptRoot\..\app.manifest" "/resource:$out\PipiDesk.exe,payload" "/resource:$PSScriptRoot\..\..\LICENSE,LICENSE" "$PSScriptRoot\Setup.cs"
if($LASTEXITCODE){throw 'Installer build failed'}
if($Test){
    $proc=Start-Process -FilePath $setup -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
    if($proc.ExitCode -ne 0){throw "Installer test failed $($proc.ExitCode)"}
    'PASS - isolated install, reinstall, menu and startup shortcut cleanup, uninstall and collision protection'
}
Get-FileHash $setup
