#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$packagePath = (Resolve-Path -LiteralPath $PackageDirectory).Path
$evidencePath = [IO.Path]::GetFullPath($EvidenceDirectory)
if (Test-Path -LiteralPath $evidencePath) { throw 'Evidence directory already exists.' }
if ($evidencePath.StartsWith($packagePath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Evidence must be outside the package.' }
New-Item -ItemType Directory -Path $evidencePath | Out-Null
$manifest = Get-Content -LiteralPath (Join-Path $packagePath 'package-manifest.json') -Raw | ConvertFrom-Json
function Assert-PackageFiles {
    $manifestPath = Join-Path $packagePath 'package-manifest.json'
    $actualFiles = @(Get-ChildItem -LiteralPath $packagePath -File -Recurse | Where-Object FullName -ne $manifestPath)
    if ($actualFiles.Count -ne $manifest.Files.Count) { throw 'Package file count differs from manifest.' }
    foreach ($entry in $manifest.Files) {
        $filePath = [IO.Path]::GetFullPath((Join-Path $packagePath $entry.Path))
        if (-not $filePath.StartsWith($packagePath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Manifest path is outside the package.' }
        if ((Get-FileHash -LiteralPath $filePath -Algorithm SHA256).Hash -ne $entry.Sha256) { throw "Package hash mismatch: $($entry.Path)" }
    }
}
Assert-PackageFiles
$runtimeConfig = Get-Content -LiteralPath (Join-Path $packagePath 'ModalTesting.Desktop.runtimeconfig.json') -Raw | ConvertFrom-Json -AsHashtable
if ($runtimeConfig.runtimeOptions.ContainsKey('framework') -or $runtimeConfig.runtimeOptions.ContainsKey('frameworks')) { throw 'Package depends on an installed shared runtime.' }
foreach ($required in @('ModalTesting.Desktop.exe', 'coreclr.dll', 'hostfxr.dll', 'System.Private.CoreLib.dll', 'PresentationFramework.dll', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'SOURCE.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $packagePath $required))) { throw "Missing self-contained component: $required" }
}
$emptyRuntime = Join-Path $evidencePath 'empty-dotnet'
New-Item -ItemType Directory -Path $emptyRuntime | Out-Null
$startInfo = [Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = Join-Path $packagePath 'ModalTesting.Desktop.exe'
$startInfo.UseShellExecute = $false
$startInfo.CreateNoWindow = $true
$startInfo.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
$startInfo.WorkingDirectory = $evidencePath
$startInfo.RedirectStandardError = $true
$startInfo.RedirectStandardOutput = $true
$startInfo.Environment['DOTNET_ROOT'] = $emptyRuntime
$startInfo.Environment['DOTNET_ROOT_X64'] = $emptyRuntime
$startInfo.Environment['DOTNET_MULTILEVEL_LOOKUP'] = '0'
$startInfo.Environment['PATH'] = (Join-Path $env:WINDIR 'System32') + ';' + $env:WINDIR
$checkDirectory = Join-Path $evidencePath '自检 output'
$startInfo.ArgumentList.Add('--verify-package')
$startInfo.ArgumentList.Add($checkDirectory)
$process = [Diagnostics.Process]::new()
$process.StartInfo = $startInfo
try {
    if (-not $process.Start()) { throw 'Could not start the packaged application.' }
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(60000)) { $process.Kill($true); throw 'Packaged application verification timed out.' }
    $stdout.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $evidencePath 'stdout.txt')
    $stderr.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $evidencePath 'stderr.txt')
    if ($process.ExitCode -ne 0) { throw "Packaged application returned exit code $($process.ExitCode). See evidence stderr and failure.txt." }
} finally { $process.Dispose() }
$check = Get-Content -LiteralPath (Join-Path $checkDirectory 'package-check.json') -Raw | ConvertFrom-Json
if ($check.Status -ne 'passed' -or $check.Architecture -ne 'X64' -or $check.HardwareCalls -ne 0 -or $check.BindingErrors.Count -ne 0) { throw 'Package workflow verification failed.' }
foreach ($assemblyPath in @($check.ProcessPath, $check.RuntimeAssembly, $check.WpfAssembly, $check.PlotAssembly, $check.PdfAssembly)) {
    if (-not $assemblyPath.StartsWith($packagePath + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw "Dependency was loaded from outside the package: $assemblyPath" }
}
if ($check.Version -ne $manifest.Version) { throw 'Executable version differs from the package manifest.' }
Assert-PackageFiles
Write-Output "Portable package passed: $packagePath"
