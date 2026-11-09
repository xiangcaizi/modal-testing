#requires -Version 7.2
param([Parameter(Mandatory)][string]$PackageDirectory)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repoPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$sourcePath = (Resolve-Path -LiteralPath $PackageDirectory).Path
$run = Join-Path $repoPath ('artifacts/validation/package-guards/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$copy = Join-Path $run 'copy'
Copy-Item -LiteralPath $sourcePath -Destination $copy -Recurse
$testScript = Join-Path $repoPath 'tools/packaging/Test-Portable.ps1'
$checks = [Collections.Generic.List[string]]::new()
function Expect-Rejection([string]$name, [string]$message, [scriptblock]$action) {
    $rejected = $false
    try { & $action } catch { if ($_.Exception.Message -notlike "*$message*") { throw }; $rejected = $true }
    if (-not $rejected) { throw "Guard did not reject $name" }
    $checks.Add($name)
}
$extra = Join-Path $copy 'unexpected.txt'; Set-Content -LiteralPath $extra -Value 'extra'
Expect-Rejection 'unexpected-file' 'file count differs' { & $testScript -PackageDirectory $copy -EvidenceDirectory (Join-Path $run 'extra-evidence') }
Remove-Item -LiteralPath $extra
$readme = Join-Path $copy '使用说明.txt'; $original = [IO.File]::ReadAllBytes($readme)
try {
    Add-Content -LiteralPath $readme -Value 'Injected corruption in validation copy only.'
    Expect-Rejection 'changed-file' 'hash mismatch' { & $testScript -PackageDirectory $copy -EvidenceDirectory (Join-Path $run 'corrupt-evidence') }
} finally { [IO.File]::WriteAllBytes($readme, $original) }
$existing = Join-Path $run 'existing'; New-Item -ItemType Directory -Path $existing | Out-Null
$sentinel = Join-Path $existing 'sentinel.txt'; Set-Content -LiteralPath $sentinel -Value 'keep'
$sentinelHash = (Get-FileHash -LiteralPath $sentinel -Algorithm SHA256).Hash
Expect-Rejection 'script-existing-output' 'already exists' { & $testScript -PackageDirectory $copy -EvidenceDirectory $existing }
function Check-Exit([string]$name, [string[]]$arguments, [int]$expected) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $copy 'ModalTesting.Desktop.exe'; $start.WorkingDirectory = $run
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true; $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $start.RedirectStandardError = $true
    foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw 'Could not start test child.' }
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(20000)) { $process.Kill($true); throw 'Guard test timed out.' }
        $stderr.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $run "$name.txt")
        if ($process.ExitCode -ne $expected) { throw "Unexpected exit for ${name}: $($process.ExitCode)" }
    } finally { $process.Dispose() }
    $checks.Add($name)
}
Check-Exit 'missing-argument' @('--verify-package') 2
Check-Exit 'relative-output' @('--verify-package', 'relative-output') 1
Check-Exit 'app-existing-output' @('--verify-package', $existing) 1
if ((Get-FileHash -LiteralPath $sentinel -Algorithm SHA256).Hash -ne $sentinelHash -or @(Get-ChildItem -LiteralPath $existing).Count -ne 1) { throw 'Existing output was changed.' }
if (Test-Path -LiteralPath (Join-Path $run 'relative-output')) { throw 'Relative output was created.' }
# The successful check also verifies that the disposable copy was restored exactly.
& $testScript -PackageDirectory $copy -EvidenceDirectory (Join-Path $run 'restored-positive')
[ordered]@{ Status = 'passed'; Package = $sourcePath; Checks = $checks; OriginalPackageUnchanged = $true; SentinelPreserved = $true } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'report.json')
Write-Output "Package guard validation passed: $run"
