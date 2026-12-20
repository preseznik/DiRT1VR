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
#   - Clean up on a fixture (its own data folder and fake game folder): it removes what the mod
#     left and no longer needs, keeps everything else, and so does the uninstaller's cleanup;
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

    # Clean up (Cleanup.cs) on a fixture: its own data folder (DIRT1VR_DATA_DIR) and a fake game
    # folder, never the player's. What the mod left and no longer needs goes; everything else stays.
    if (Get-Process DiRT -ErrorAction SilentlyContinue) { '     cleanup check skipped: DiRT is running' }
    else {
        $data = Join-Path $work 'data'; $game = Join-Path $work 'game'; $gone = Join-Path $work 'gone'
        $updates = Join-Path $data 'updates'; $logs = Join-Path $data 'logs'; $sessions = Join-Path $data 'sessions'
        New-Item -ItemType Directory -Force -Path $updates, $logs, $sessions, (Join-Path $game 'ActionMap'), (Join-Path $game 'savegame'), (Join-Path $logs 'screenshots') | Out-Null
        function Put([string]$path, [string]$text) { [IO.File]::WriteAllText($path, $text) }
        function Sha([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
        $old = Join-Path $updates 'DiRT1VR-0.0.1-Setup.exe'; Put $old 'old installer'; Put "$old.sha256" "$(Sha $old) $((Get-Item $old).Length)"
        $edited = Join-Path $updates 'DiRT1VR-0.0.2-Setup.exe'; Put $edited 'changed installer'; Put "$edited.sha256" "$('0' * 64) 17"
        $newer = Join-Path $updates 'DiRT1VR-99.0.0-Setup.exe'; Put $newer 'newer installer'
        $part = Join-Path $updates ('DiRT1VR-0.0.3-Setup.exe.' + ('a' * 32) + '.part'); Put $part 'partial'; (Get-Item $part).LastWriteTime = (Get-Date).AddHours(-2)
        $mine = Join-Path $updates 'notes.txt'; Put $mine 'the player''s file'
        $runs = 1..7 | ForEach-Object { Join-Path $logs ('2026010{0}-120000-vr' -f $_) }
        foreach ($run in $runs) { New-Item -ItemType Directory -Force -Path $run | Out-Null; Put (Join-Path $run 'proxy.log') 'log' }
        Put (Join-Path $runs[6] 'crash.dmp') 'dump'
        foreach ($name in 'settings.json', 'seats.txt', 'driving-controls.json') { Put (Join-Path $data $name) '{}' }
        Put (Join-Path $game 'DiRT.exe') 'not the game'
        Put (Join-Path $game 'savegame\Autosave0') 'save'
        Copy-Item -LiteralPath (Join-Path $app 'renderer\d3d9.dll') -Destination (Join-Path $game 'd3d9.dll')
        Put (Join-Path $game 'ActionMap\actionMapPaths.xml') '<paths><path>ActionMap\dirt1vr_actionMap1.xml</path></paths>'
        Put (Join-Path $game 'ActionMap\dirt1vr_actionMap0.xml') 'left by a session'
        Put (Join-Path $game 'ActionMap\dirt1vr_actionMap1.xml') 'still listed'
        function JournalPath([string]$folder) {
            $key = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes([IO.Path]::GetFullPath($folder).ToUpperInvariant()))).Substring(0, 16)
            Join-Path $sessions "$key.json"
        }
        $staleJournal = JournalPath $gone
        Put $staleJournal (@{ Game = $gone; StartedUtc = '2026-01-01T00:00:00Z'; Vr = $true; Files = @() } | ConvertTo-Json)
        $exe = Join-Path $app 'DiRT1VR.exe'
        $env:DIRT1VR_DATA_DIR = $data; $env:DIRT1VR_CLEANUP_TEST_DELETE = '1'
        try {
            $planFile = Join-Path $work 'cleanup-plan.txt'
            $p = Start-Process -FilePath $exe -ArgumentList '--cleanup-plan', "`"$planFile`"", "`"$game`"" -PassThru -Wait
            $plan = @(Get-Content -LiteralPath $planFile -ErrorAction SilentlyContinue)
            $plan | Where-Object { $_ -notmatch 'ShaderCache' } | ForEach-Object { "     plan $_" }
            Check 'cleanup plan' ($p.ExitCode -eq 0 -and $plan.Count -gt 0)
            Check 'cleanup lists the crash dump unticked' ([bool]($plan | Where-Object { $_ -like '  CrashDump *crash.dmp*' }))
            $runFile = Join-Path $work 'cleanup-run.txt'
            $r = Start-Process -FilePath $exe -ArgumentList '--cleanup-run', "`"$runFile`"", "`"$game`"" -PassThru -Wait
            Get-Content -LiteralPath $runFile -ErrorAction SilentlyContinue | Where-Object { $_ -like 'moved*' -or $_ -like 'problem*' } | ForEach-Object { "     run $_" }
            Check 'cleanup run' ($r.ExitCode -eq 0)
            foreach ($path in @($old, "$old.sha256", $part, $runs[0], $runs[1], $staleJournal, (Join-Path $game 'd3d9.dll'), (Join-Path $game 'ActionMap\dirt1vr_actionMap0.xml'))) {
                Check "cleanup removed $($path.Substring($work.Length + 1))" (!(Test-Path -LiteralPath $path))
            }
            foreach ($path in @($edited, $newer, $mine, $runs[2], $runs[6], (Join-Path $runs[6] 'crash.dmp'), (Join-Path $logs 'screenshots'), (Join-Path $data 'settings.json'), (Join-Path $data 'seats.txt'),
                                (Join-Path $data 'driving-controls.json'), (Join-Path $game 'DiRT.exe'), (Join-Path $game 'savegame\Autosave0'), (Join-Path $game 'ActionMap\actionMapPaths.xml'), (Join-Path $game 'ActionMap\dirt1vr_actionMap1.xml'))) {
                Check "cleanup kept $($path.Substring($work.Length + 1))" (Test-Path -LiteralPath $path)
            }
            $u = Start-Process -FilePath $exe -ArgumentList '--cleanup-uninstall' -PassThru -Wait
            Check 'uninstall cleanup' ($u.ExitCode -eq 0)
            Check 'uninstall cleanup removed every session log' (@(Get-ChildItem -LiteralPath $logs -Directory | Where-Object Name -match '^\d{8}-\d{6}-(vr|flat)$').Count -eq 0)
            foreach ($path in @($edited, $newer, $mine, (Join-Path $logs 'screenshots'), (Join-Path $data 'settings.json'), (Join-Path $data 'seats.txt'), (Join-Path $data 'driving-controls.json'))) {
                Check "uninstall cleanup kept $($path.Substring($work.Length + 1))" (Test-Path -LiteralPath $path)
            }
        }
        finally { Remove-Item Env:DIRT1VR_DATA_DIR, Env:DIRT1VR_CLEANUP_TEST_DELETE -ErrorAction SilentlyContinue }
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
