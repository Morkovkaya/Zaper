param([string]$SourceRoot="", [string]$BaselineInstaller="")
$ErrorActionPreference = 'Stop'
$root = if ($SourceRoot) { (Resolve-Path $SourceRoot).Path } else { Split-Path $PSScriptRoot -Parent }
$payload = Join-Path $root 'build\payload'
$evidence = Join-Path $root 'build\evidence'
New-Item -ItemType Directory $evidence -Force | Out-Null
function Run-App($exe, $arguments) {
    # Do not let diagnostics from a prior invocation be mistaken for this run.
    $appRoot = Split-Path (Split-Path $exe -Parent) -Parent
    $staleError = Join-Path $appRoot 'package-error.txt'
    if (Test-Path $staleError) { Remove-Item -LiteralPath $staleError -Force }
    Write-Output "RUN: $arguments"
    $p = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
    if (!$p.WaitForExit(180000)) {
        Stop-Process -Id $p.Id -Force
        Get-ChildItem $appRoot -Recurse -Filter '*error*.txt' | ForEach-Object { Get-Content $_.FullName }
        throw "Application timed out: $arguments"
    }
    $p.Refresh()
    Write-Output "EXIT: $($p.ExitCode)"
    if ($p.ExitCode -ne 0) {
        foreach ($report in @('package-error.txt', 'package-service-test.txt', 'zapret2-installer-test-engine-status.json', 'engine-service.log')) {
            $path = Join-Path $appRoot $report
            if (Test-Path $path) { Write-Output "--- $report ---"; Get-Content $path -Tail 100 }
        }
        if ($arguments -match '--ui-test') {
            foreach ($report in @('ui-test.txt', 'layout-test.txt', 'tray-test.txt')) {
                $path = Join-Path $appRoot "app\tests\$report"
                if (Test-Path $path) { Write-Output "--- $report ---"; Get-Content $path }
            }
        }
        throw "Application failed ($($p.ExitCode)): $arguments"
    }
}
$app = Join-Path $payload 'app\Zapret2Manager.exe'
$staleError = Join-Path $payload 'package-error.txt'
'STALE ERROR FROM A PREVIOUS RUN' | Set-Content $staleError
Run-App $app '--configure-package'
if (Test-Path $staleError) { throw 'Successful package configuration left a stale package-error.txt' }
# Keep every attempt: Cygwin initialization and the old process-enumeration
# check can race on hosted runners. Other failures are never retried.
function Run-Suite($suiteApp, $suiteSwitch, $report, $extraArgs = '') {
for ($attempt = 1; $attempt -le 3; $attempt++) {
    try {
        $arguments = "$suiteSwitch `"$report`""
        if ($extraArgs) { $arguments += " $extraArgs" }
        Run-App $suiteApp $arguments
        break
    } catch {
        if (!(Test-Path $report)) { throw }
        Copy-Item $report ($report -replace '\.txt$', "-attempt-$attempt.txt")
        $text = Get-Content $report -Raw
        $failLines = @($text -split "`n" | Where-Object { $_ -match '^FAIL:' })
        $knownTransient = $failLines.Count -eq 1 -and ($failLines[0] -match 'cancelled curl process cleaned up|exit=-1073741502|exit=0xC0000142')
        if (!$knownTransient -or $attempt -eq 3) { throw }
        Write-Output "Retrying known runner race; original evidence retained (attempt $attempt)."
        Start-Sleep -Seconds 2
    }
}
}
Run-Suite $app '--self-test' "$evidence\self-test.txt"
Run-Suite $app '--test-atomic-write' "$evidence\atomic-write.txt"
Run-Suite $app '--test-discord-voice-profile' "$evidence\discord-voice-profile.txt"
Run-Suite $app '--test-hosts-save' "$evidence\hosts-save.txt"
Run-Suite $app '--test-exclusions' "$evidence\exclusions.txt"
Run-Suite $app '--test-exclusion-owner-cache' "$evidence\exclusion-owner-cache.txt"
Run-Suite $app '--test-save-exclusions' "$evidence\save-exclusions.txt"
Run-Suite $app '--test-about-consolidation' "$evidence\update-actions-test.txt"
Run-Suite $app '--test-update-channels' "$evidence\update-channels-test.txt"
Run-Suite $app '--test-engine-health' "$evidence\engine-health-test.txt"
Run-Suite $app '--test-diagnostic-log-reader' "$evidence\diagnostic-log-reader-test.txt"
Run-Suite $app '--test-bounded-log' "$evidence\bounded-log-test.txt"
Run-Suite $app '--test-udp-diagnostics' "$evidence\udp-diagnostics-test.txt"
New-Item -ItemType Directory "$payload\app\tests" -Force | Out-Null
Run-App $app '--ui-test'
Copy-Item "$payload\app\tests\*" $evidence -Force
foreach ($report in @('self-test.txt', 'atomic-write.txt', 'discord-voice-profile.txt', 'hosts-save.txt', 'exclusions.txt', 'exclusion-owner-cache.txt', 'save-exclusions.txt', 'update-actions-test.txt', 'update-channels-test.txt', 'engine-health-test.txt', 'diagnostic-log-reader-test.txt', 'bounded-log-test.txt', 'udp-diagnostics-test.txt', 'ui-test.txt', 'tray-test.txt')) {
    $text = Get-Content (Join-Path $evidence $report) -Raw
    if ($text -match '(?m)^FAIL:' -or $text -notmatch 'PASS') { throw "Failed report: $report`n$text" }
}
Run-Suite $app '--test-convenience' "$evidence\convenience.txt" '--integration'
Run-Suite $app '--test-repair-batch' "$evidence\repair-batch.txt"
foreach ($report in @('package-service-test.txt', 'zapret2-installer-test-engine-status.json', 'engine-service.log')) {
    $path = Join-Path $payload $report
    if (Test-Path $path) { Remove-Item -LiteralPath $path -Force }
}
try { Run-App $app '--test-package-service' }
finally {
    foreach ($report in @('package-error.txt', 'package-service-test.txt', 'zapret2-installer-test-engine-status.json', 'engine-service.log')) {
        $path = Join-Path $payload $report
        if (Test-Path $path) { Copy-Item $path (Join-Path $evidence $report) -Force }
    }
}
$target = Join-Path $env:RUNNER_TEMP 'zapret2-installer-test'
$installer = (Get-ChildItem "$root\dist\Zapret2Manager-Setup-*-x64.exe" | Select-Object -First 1).FullName
function Install-TestPackage($package, $installRoot, $log) {
    if (!(Test-Path -LiteralPath $package -PathType Leaf)) { throw "Installer not found: $package" }
    $installArgs = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TESTMODE=1 /DIR=`"$installRoot`" /LOG=`"$log`""
    $p = Start-Process -FilePath $package -ArgumentList $installArgs -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Installer failed ($($p.ExitCode)): $package`n$(Get-Content -LiteralPath $log -Tail 80 -ErrorAction SilentlyContinue)" }
}
if ($BaselineInstaller) {
    Install-TestPackage $BaselineInstaller $target "$evidence\stable-baseline-install.log"
}
Install-TestPackage $installer $target "$evidence\canary-upgrade-install.log"
if (!(Test-Path -LiteralPath (Join-Path $target 'runtime-sha256.json') -PathType Leaf)) {
    throw 'Installed package is missing runtime-sha256.json'
}
$runtimeReport = Join-Path $evidence 'runtime-package-test.txt'
try {
    Run-App "$target\app\Zapret2Manager.exe" '--check-runtime'
    'PASS: installed runtime files exist and match runtime-sha256.json' | Set-Content -LiteralPath $runtimeReport
} catch {
    $runtimeError = Join-Path $target 'package-error.txt'
    if (Test-Path -LiteralPath $runtimeError) { Get-Content -LiteralPath $runtimeError }
    "FAIL: installed runtime preflight: $($_.Exception.Message)" | Set-Content -LiteralPath $runtimeReport
    throw
}
Run-Suite "$target\app\Zapret2Manager.exe" '--package-check' "$evidence\installed-check.txt"
$installedUpdateReport = Join-Path $evidence 'installed-update-channels-test.txt'
Run-Suite "$target\app\Zapret2Manager.exe" '--test-update-channels' $installedUpdateReport
$installedUpdateText = Get-Content $installedUpdateReport -Raw
if ($installedUpdateText -match '(?m)^FAIL:' -or $installedUpdateText -notmatch 'PASS') { throw "Failed installed update report:`n$installedUpdateText" }
$licenseRoot = Join-Path $target 'licenses'
$requiredLicenses = @('Zapret2Manager-MIT.txt', 'zapret2.txt', 'WinDivert.txt', 'Cygwin.html', 'Cygwin-COPYING.txt', 'Cygwin-COPYING.LIB.txt', 'curl.txt', 'OpenSSL.txt', 'nghttp2.txt', 'nghttp3.txt', 'Flowseal-wssize-MIT.txt', 'SOURCES.txt')
$licenseResults = foreach ($name in $requiredLicenses) {
    $path = Join-Path $licenseRoot $name
    if ((Test-Path -LiteralPath $path -PathType Leaf) -and (Get-Item -LiteralPath $path).Length -gt 0) { "PASS: installed license file $name" }
    else { "FAIL: installed license file missing or empty: $name" }
}
$licenseReport = Join-Path $evidence 'license-package-test.txt'
$licenseResults | Set-Content -LiteralPath $licenseReport
if ($licenseResults -match '^FAIL:') { throw "Installed package is missing license files:`n$($licenseResults -join "`n")" }
$uninstaller = Get-ChildItem "$target\uninstall\unins*.exe" | Select-Object -First 1
$p = Start-Process $uninstaller.FullName -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Uninstaller failed: $($p.ExitCode)" }
$installEvidence = if ($BaselineInstaller) { 'PASS: isolated stable-to-current installer upgrade, runtime/configuration checks and uninstall' } else { 'PASS: isolated install, installed configuration checks and uninstall' }
$installEvidence | Set-Content "$evidence\installer-test.txt"
