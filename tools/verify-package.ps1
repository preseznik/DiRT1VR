[CmdletBinding()]
param([string]$OutDir)
# Checks a release made by tools\package.ps1: the zip has the launcher, the renderer, the docs and
# the licences; the renderer is a Release build without the test hooks; SHA256SUMS.txt matches the
# zip and Setup. Exit code 0 when everything holds.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$OutDir) { $OutDir = Join-Path $root 'artifacts\package' }
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'launcher\DiRT1VR.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$zip = Join-Path $OutDir "DiRT1VR-$version.zip"
$setup = Join-Path $OutDir "DiRT1VR-$version-Setup.exe"
$sums = Join-Path $OutDir "SHA256SUMS-$version.txt"
$failures = @()
function Fail($text) { $script:failures += $text; Write-Output "FAIL $text" }
function Pass($text) { Write-Output "ok   $text" }

foreach ($file in $zip, $setup, $sums) { if (Test-Path -LiteralPath $file) { Pass "found $(Split-Path $file -Leaf)" } else { Fail "missing $file" } }
if ($failures) { exit 1 }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $names = $archive.Entries | ForEach-Object { $_.FullName -replace '^[^/]+/', '' }
    foreach ($required in 'DiRT1VR.exe', 'renderer/d3d9.dll', 'renderer/dirt1vr-neural-helper.exe', 'renderer/nvngx.dll_dirt1vr.dll', 'licenses/nr-caller-LICENSE.txt', 'README.md', 'CHANGELOG.md', 'licenses/THIRD-PARTY-NOTICES.txt',
                          'licenses/MinHook-LICENSE.txt', 'licenses/OpenXR-SDK-LICENSE-Apache-2.0.txt', 'licenses/dotnet-LICENSE.txt') {
        if ($names -contains $required) { Pass "zip has $required" } else { Fail "zip lacks $required" }
    }
    foreach ($name in $names) { if ($name -match '\.pdb$') { Fail "zip has a debug file $name" } }
    $entry = $archive.Entries | Where-Object { $_.FullName -like '*/renderer/d3d9.dll' } | Select-Object -First 1
    if ($entry) {
        $stream = $entry.Open(); $memory = [IO.MemoryStream]::new(); $stream.CopyTo($memory); $stream.Dispose()
        $bytes = $memory.ToArray()
        $wide = [Text.Encoding]::Unicode.GetString($bytes)
        $narrow = [Text.Encoding]::ASCII.GetString($bytes)
        if ($wide.Contains('DIRT1VR_TEST_PAD') -or $narrow.Contains('test pad:')) { Fail 'the renderer has the test hooks (build without -TestHooks)' } else { Pass 'renderer has no test hooks' }
        if ([BitConverter]::ToUInt16($bytes, [BitConverter]::ToInt32($bytes, 0x3C) + 4) -eq 0x14C) { Pass 'renderer is 32-bit' } else { Fail 'renderer is not 32-bit' }
    }
    $changelog = $archive.Entries | Where-Object { $_.FullName -like '*/CHANGELOG.md' } | Select-Object -First 1
    if ($changelog) {
        $reader = [IO.StreamReader]::new($changelog.Open()); $text = $reader.ReadToEnd(); $reader.Dispose()
        if ($text -match "(?m)^## $([regex]::Escape($version))\b") { Pass "CHANGELOG has $version" } else { Fail "CHANGELOG has no section for $version" }
    }
} finally { $archive.Dispose() }

foreach ($line in Get-Content -LiteralPath $sums) {
    if ($line -notmatch '^([0-9a-f]{64})  (.+)$') { continue }
    $file = Join-Path $OutDir $Matches[2]
    if (!(Test-Path -LiteralPath $file)) { Fail "SHA256SUMS names a missing $($Matches[2])"; continue }
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -eq $Matches[1]) { Pass "sha256 $($Matches[2])" } else { Fail "sha256 differs for $($Matches[2])" }
}
if ($failures) { Write-Output "$($failures.Count) check(s) failed"; exit 1 }
Write-Output "Package $version verified."
