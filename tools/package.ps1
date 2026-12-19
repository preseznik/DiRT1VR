[CmdletBinding()]
param([string]$InnoCompiler = "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe", [string]$OutDir)
# Builds a release package: the portable zip DiRT1VR-<version>.zip and the installer
# DiRT1VR-<version>-Setup.exe, from a Release build without the test hooks.
# The version is the launcher's <Version> in launcher/DiRT1VR.csproj.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$OutDir) { $OutDir = Join-Path $root 'artifacts\package' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'launcher\DiRT1VR.csproj') -Raw
$version = ($project.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "No plain major.minor.patch <Version> in the launcher project: '$version'" }
if (!(Test-Path -LiteralPath $InnoCompiler)) { throw "Inno Setup 7 (ISCC.exe) not found at $InnoCompiler" }

$native = Join-Path $root 'build\release'
& "$PSScriptRoot\build.ps1" -NativeOnly -Config Release -BuildDir $native
$dll = Join-Path $native 'bin\d3d9.dll'
# The test hooks never ship: their log text must not be in the release renderer.
if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll)).Contains('test pad:')) { throw 'The release renderer contains the test hooks.' }

# The launcher's informational version carries the commit (+<hash>): say when the tree differs from it.
if (git -C $root status --porcelain) { Write-Warning 'Uncommitted changes: the package is stamped with the last commit but contains them.' }
$stage = Join-Path $OutDir "DiRT1VR-$version"
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
& dotnet publish (Join-Path $root 'launcher\DiRT1VR.csproj') -c Release --nologo -o $stage "-p:NativeBin=$native\bin"
if ($LASTEXITCODE) { throw 'Launcher publish failed.' }
Get-ChildItem -LiteralPath $stage -Filter *.pdb | Remove-Item
Copy-Item -LiteralPath (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md') -Destination $stage
Copy-Item -LiteralPath (Join-Path $root 'licenses') -Destination (Join-Path $stage 'licenses') -Recurse
foreach ($required in 'DiRT1VR.exe', 'driving_input.dll', 'renderer\d3d9.dll', 'renderer\dirt1vr-neural-helper.exe', 'renderer\nvngx.dll_dirt1vr.dll', 'licenses\nr-caller-LICENSE.txt', 'README.md', 'CHANGELOG.md', 'licenses\THIRD-PARTY-NOTICES.txt', 'licenses\MinHook-LICENSE.txt', 'licenses\OpenXR-SDK-LICENSE-Apache-2.0.txt') {
    if (!(Test-Path -LiteralPath (Join-Path $stage $required))) { throw "Staged package lacks $required" }
}

$zip = Join-Path $OutDir "DiRT1VR-$version.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)

& $InnoCompiler /Qp "/DStage=$stage" "/DPackageVersion=$version" (Join-Path $root 'installer\DiRT1VR.iss')
if ($LASTEXITCODE) { throw 'Installer build failed.' }
$setup = Join-Path $OutDir "DiRT1VR-$version-Setup.exe"
if (!(Test-Path -LiteralPath $setup)) { throw "Installer not found: $setup" }

$sums = @()
foreach ($file in $zip, $setup) {
    $item = Get-Item -LiteralPath $file
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $sums += "$hash  $($item.Name)"
    '{0}  {1:N0} bytes  sha256 {2}' -f $item.Name, $item.Length, $hash
}
Set-Content -LiteralPath (Join-Path $OutDir "SHA256SUMS-$version.txt") -Value $sums -Encoding ascii
& (Join-Path $PSScriptRoot 'verify-package.ps1') -OutDir $OutDir
if ($LASTEXITCODE) { throw 'Package verification failed.' }
# Install it (its own app id, a temporary folder): every staged file must be installed, and the
# installed launcher's Driving controls dialog must load the controller capture.
& (Join-Path $PSScriptRoot 'install-check.ps1') -Stage $stage -Version $version -InnoCompiler $InnoCompiler
if ($LASTEXITCODE) { throw 'Installed-build check failed.' }
