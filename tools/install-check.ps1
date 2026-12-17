[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Stage,     # the staged package folder (artifacts\package\DiRT1VR-<version>)
    [Parameter(Mandatory)][string]$Version,
    [string]$InnoCompiler = "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    [switch]$RequireController                # also fail when the Driving controls dialog lists no controller
)
# Installed-build check (package.ps1, e2e-launch.ps1): builds Setup from installer\DiRT1VR.iss with
# the same files but its own app id and name (TestInstall: the player's install and its uninstall
# entry are never touched), installs it silently into a temporary folder, and checks
#   - every staged file was installed (same size): nothing the launcher loads is left out,
#   - the installed launcher's Driving controls dialog, Modern and Classic, opens and can read
#     controllers (driving_input.dll found and loaded), and with -RequireController lists one;
# then uninstalls it. Exit code 0 when all pass.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$Stage = [IO.Path]::GetFullPath($Stage)
$work = Join-Path ([IO.Path]::GetTempPath()) ("DiRT1VR-install-check-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$app = Join-Path $work 'app'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$failed = 0
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { "ok   $name" } else { "FAIL $name $detail"; $script:failed++ }
}
try {
    & $InnoCompiler /Qp /DTestInstall "/DStage=$Stage" "/DPackageVersion=$Version" "/O$work" '/Fcheck-setup' (Join-Path $root 'installer\DiRT1VR.iss')
    if ($LASTEXITCODE) { throw 'Test installer build failed.' }
    $setup = Start-Process -FilePath (Join-Path $work 'check-setup.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER', "/DIR=`"$app`"", "/LOG=`"$work\setup.log`"" -PassThru -Wait
    Check 'installed' ($setup.ExitCode -eq 0 -and (Test-Path -LiteralPath (Join-Path $app 'DiRT1VR.exe'))) "(Setup exit code $($setup.ExitCode), log $work\setup.log)"

    foreach ($file in Get-ChildItem -LiteralPath $Stage -Recurse -File) {
        $relative = $file.FullName.Substring($Stage.Length + 1)
        $installed = Join-Path $app $relative
        Check "installed $relative" ((Test-Path -LiteralPath $installed) -and (Get-Item -LiteralPath $installed).Length -eq $file.Length)
    }

    foreach ($look in 'modern', 'classic') {
        $report = Join-Path $work "driving-$look.txt"
        $arguments = @('--driving-dialog', "`"$report`"")
        if ($look -eq 'classic') { $arguments += 'classic' }
        $dialog = Start-Process -FilePath (Join-Path $app 'DiRT1VR.exe') -ArgumentList $arguments -WorkingDirectory $work -PassThru
        if (!$dialog.WaitForExit(60000)) { $dialog.Kill(); Check "driving dialog ($look) closes" $false '(killed after 60 s)'; continue }
        $lines = if (Test-Path -LiteralPath $report) { @(Get-Content -LiteralPath $report) } else { @() }
        $lines | ForEach-Object { "     $look $_" }
        $status = ($lines | Where-Object { $_ -like 'status: *' } | Select-Object -First 1)
        Check "driving dialog ($look) opens" ($dialog.ExitCode -eq 0 -and $lines.Count -gt 0)
        Check "driving dialog ($look) reads controllers" ($status -and $status -notmatch "can't be read") "($status)"
        $controllers = @($lines | Where-Object { $_ -like 'device: *' -and $_ -ne 'device: Keyboard' })
        if ($RequireController) { Check "driving dialog ($look) lists a controller" ($controllers.Count -gt 0) }
        else { "     $look lists $($controllers.Count) controller(s)" }
    }
}
finally {
    $uninstaller = Join-Path $app 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) {
        $u = Start-Process -FilePath $uninstaller -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait
        Check 'uninstalled' ($u.ExitCode -eq 0)
    }
    # The uninstaller removes itself a moment later.
    for ($i = 0; $i -lt 20 -and (Test-Path -LiteralPath $app); $i++) { Start-Sleep -Milliseconds 500 }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
if ($failed) { "Installed-build check: $failed failed."; exit 1 }
'Installed-build check passed.'
exit 0
