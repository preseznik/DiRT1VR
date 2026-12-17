[CmdletBinding()]
param([switch]$NativeOnly, [switch]$TestHooks, [ValidateSet('Release', 'RelWithDebInfo', 'Debug')][string]$Config = 'RelWithDebInfo', [string]$BuildDir)
# Builds the 32-bit native mod files (d3d9.dll proxy) and, once it exists, the launcher.
# Adapted from rFactor1VR tools/build.ps1. -BuildDir (default build/native) keeps a Release
# build apart from the development build.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
# -TestHooks builds the test-only hooks (src/test_pad.cpp) into build\test, never into a release.
if (!$BuildDir) { $BuildDir = Join-Path $root ($(if ($TestHooks) { 'build\test' } else { 'build\native' })) }
$testFlag = if ($TestHooks) { 'ON' } else { 'OFF' }
$BuildDir = [IO.Path]::GetFullPath($BuildDir)
& "$PSScriptRoot/bootstrap.ps1"
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual Studio C++ x86 build tools are required.' }
$cmake = Join-Path $vs 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
$ninja = Join-Path $vs 'Common7/IDE/CommonExtensions/Microsoft/CMake/Ninja/ninja.exe'
$python = (Get-Command python -ErrorAction Stop).Source
if (!(Test-Path -LiteralPath $cmake)) { $cmake = (Get-Command cmake -ErrorAction Stop).Source }
if (!(Test-Path -LiteralPath $ninja)) { $ninja = (Get-Command ninja -ErrorAction Stop).Source }
New-Item -ItemType Directory -Force -Path (Split-Path $BuildDir -Parent) | Out-Null
# A fixed batch file imports MSVC's x86 environment. It does not manipulate files.
$batch = @"
@echo off
call "$vs\VC\Auxiliary\Build\vcvars32.bat" >nul
if errorlevel 1 exit /b 1
"$cmake" -S "$root" -B "$BuildDir" -G Ninja -DCMAKE_MAKE_PROGRAM="$ninja" -DCMAKE_BUILD_TYPE=$Config -DPython3_EXECUTABLE="$python" -DDIRT1VR_TEST_HOOKS=$testFlag
if errorlevel 1 exit /b 1
"$cmake" --build "$BuildDir" --parallel 8
exit /b %errorlevel%
"@
$batchPath = Join-Path (Split-Path $BuildDir -Parent) 'native-build.cmd'
[IO.File]::WriteAllText($batchPath, $batch, [Text.Encoding]::ASCII)
& $env:ComSpec /d /c $batchPath
if ($LASTEXITCODE) { throw 'Native build failed.' }

# The launcher's controller capture helper (Driving controls): 64-bit, like the launcher.
if (!$TestHooks) {
    $inputBuild = Join-Path (Split-Path $BuildDir -Parent) 'driving-input-x64'
    $inputBatch = @"
@echo off
call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
"$cmake" -S "$root\tools\driving-input" -B "$inputBuild" -G Ninja -DCMAKE_MAKE_PROGRAM="$ninja" -DCMAKE_BUILD_TYPE=Release
if errorlevel 1 exit /b 1
"$cmake" --build "$inputBuild" --parallel 8 --target driving_input
exit /b %errorlevel%
"@
    $inputBatchPath = Join-Path (Split-Path $BuildDir -Parent) 'driving-input-build.cmd'
    [IO.File]::WriteAllText($inputBatchPath, $inputBatch, [Text.Encoding]::ASCII)
    & $env:ComSpec /d /c $inputBatchPath
    if ($LASTEXITCODE) { throw 'Controller capture helper build failed.' }
    Copy-Item -LiteralPath (Join-Path $inputBuild 'driving_input.dll') -Destination (Join-Path $BuildDir 'bin') -Force
}

$launcher = Join-Path $root 'launcher/DiRT1VR.csproj'
if (!$NativeOnly -and !$TestHooks -and (Test-Path -LiteralPath $launcher)) {
    & dotnet build $launcher -c Release --nologo "-p:NativeBin=$BuildDir\bin"
    if ($LASTEXITCODE) { throw 'Launcher build failed.' }
}
