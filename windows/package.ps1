[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $PSScriptRoot 'dist'),
    [string]$BuildDir = (Join-Path $PSScriptRoot 'build')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$Destination = (New-Item -ItemType Directory -Force -Path $Destination).FullName
$BuildDir = (New-Item -ItemType Directory -Force -Path $BuildDir).FullName
$version = '0.1.0-preview.1'
$runtime = Join-Path $Destination "DotDesk-$version-windows-x64.zip"
$source = Join-Path $Destination "DotDesk-$version-source.zip"
$checksums = Join-Path $Destination 'SHA256SUMS.txt'
foreach ($file in @($runtime,$source,$checksums)) {
    if (Test-Path -LiteralPath $file) { throw "Choose a new destination. Already exists: $file" }
}

& "$PSScriptRoot\build.ps1" -OutDir $BuildDir -Test
$exe = Join-Path $BuildDir 'DotDesk.exe'
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -ne $version) {
    throw 'Unexpected application version.'
}
function Write-DotDeskZip([string]$File, [System.Collections.IDictionary]$Entries) {
    $archive = [IO.Compression.ZipFile]::Open($File,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $Entries.GetEnumerator()) {
            $item = Get-Item -LiteralPath $entry.Value
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected link' }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$item.FullName,$entry.Key)
        }
    } finally { $archive.Dispose() }
}
$runEntries = [ordered]@{
    'DotDesk.exe' = $exe
    'START-HERE.txt' = "$PSScriptRoot\START-HERE.txt"
    'LICENSE' = "$root\LICENSE"
    'NOTICE.md' = "$root\NOTICE.md"
    'PRIVACY.md' = "$root\PRIVACY.md"
}
$srcEntries = [ordered]@{}
$files = @(
    '.gitattributes','.gitignore','AGENTS.md','LICENSE','NOTICE.md','PRIVACY.md','README.md',
    'docs/preview.png','docs/RELEASE.md','macos/README.md',
    'shared/art/xiaopi.svg','shared/contracts/README.md','shared/contracts/links.tsv',
    'windows/app.manifest','windows/build.ps1','windows/package.ps1','windows/README.md','windows/START-HERE.txt',
    'windows/src/Character.cs','windows/src/Conversation.cs','windows/src/Desktop.cs',
    'windows/src/Pet.cs','windows/src/Program.cs','windows/src/Settings.cs','windows/src/Settings.xaml',
    'windows/tests/Launch.cs','windows/tests/Tests.cs','windows/tools/Icon.cs'
)
foreach ($path in $files) { $srcEntries["DotDesk/$path"] = Join-Path $root $path }
Write-DotDeskZip $runtime $runEntries
Write-DotDeskZip $source $srcEntries
$lines = foreach ($path in @($runtime,$source)) {
    $sum = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant()
    "$sum  $([IO.Path]::GetFileName($path))"
}
[IO.File]::WriteAllLines($checksums,[string[]]$lines,[Text.Encoding]::ASCII)
$lines
