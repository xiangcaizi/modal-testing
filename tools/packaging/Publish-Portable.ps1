#requires -Version 7.2
param([ValidatePattern('^[a-zA-Z0-9-]+$')][string]$Suffix, [switch]$AllowDirty, [switch]$UpdateLockFiles)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repoPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location -LiteralPath $repoPath
try {
    [xml]$properties = Get-Content -LiteralPath (Join-Path $repoPath 'Directory.Build.props') -Raw
    $version = [string]$properties.Project.PropertyGroup.Version
    $runtimeVersion = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'runtime-version.txt') -Raw).Trim()
    $sourceCommit = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify source revision.' }
    $dirty = [bool](& git status --porcelain)
    if ($dirty -and -not $AllowDirty) { throw 'Commit the reviewed source first, or explicitly use -AllowDirty for a candidate.' }
    $name = "ModalTesting-$version-win-x64" + $(if ($Suffix) { "-$Suffix" } else { '' })
    $packageRoot = Join-Path $repoPath 'artifacts/packages'
    $finalPath = Join-Path $packageRoot $name
    $zipPath = "$finalPath.zip"
    if ((Test-Path -LiteralPath $finalPath) -or (Test-Path -LiteralPath $zipPath)) { throw 'This package already exists; use a different candidate suffix.' }
    $runId = [Guid]::NewGuid().ToString('N')
    $stageRoot = Join-Path $repoPath "artifacts/package-staging/$runId"
    $stagePath = Join-Path $stageRoot $name
    $buildPath = Join-Path $repoPath 'artifacts/package-build'
    New-Item -ItemType Directory -Path $stagePath, $packageRoot -Force | Out-Null
    $project = Join-Path $repoPath 'src/ModalTesting.Desktop/ModalTesting.Desktop.csproj'
    $common = @('--runtime', 'win-x64', '--artifacts-path', $buildPath, '-p:SelfContained=true', "-p:RuntimeFrameworkVersion=$runtimeVersion", '-p:PackagingBuild=true')
    $restoreArgs = @('restore', $project) + $common + @('--verbosity', 'minimal')
    if (-not $UpdateLockFiles) { $restoreArgs += '--locked-mode' }
    & dotnet @restoreArgs
    if ($LASTEXITCODE -ne 0) { throw 'Package restore failed.' }
    & dotnet publish $project --configuration Release --no-restore @common --output $stagePath -p:PublishTrimmed=false -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -p:UseSharedCompilation=false -m:1 -nr:false --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'Package build failed.' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'QuickStart.txt') -Destination (Join-Path $stagePath '使用说明.txt')
    $docPath = Join-Path $stagePath 'docs'; New-Item -ItemType Directory -Path $docPath | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $docPath 'user-guide') -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/modal-selection.md') -Destination (Join-Path $docPath 'user-guide/modal-selection.md')
    foreach ($doc in @('algorithms/vector-fitting.md', 'user-guide/single-candidate-review.md', 'algorithms/single-candidate-review.md', 'user-guide/single-response-refinement.md', 'algorithms/single-response-refinement.md', 'user-guide/refinement-review.md', 'algorithms/refinement-review.md', 'user-guide/shared-candidate-review.md', 'algorithms/shared-candidate-review.md', 'user-guide/shared-modal-refinement.md', 'algorithms/shared-modal-refinement.md', 'user-guide/repeated-modal-groups.md', 'algorithms/repeated-modal-groups.md', 'user-guide/analysis-versions.md', 'user-guide/advanced-modal-identification.md', 'algorithms/lscf-identification.md', 'algorithms/polyreference-identification.md', 'requirements/signal-background.md', 'user-guide/signal-background.md', 'requirements/frequency-consistency.md', 'user-guide/unified-modal-analysis.md', 'user-guide/shared-modal-fitting.md', 'user-guide/result-export.md', 'user-guide/analysis-report.md', 'user-guide/structure-animation.md', 'user-guide/frf-import.md', 'formats/result-exports.md', 'requirements/workbench-recovery.md', 'requirements/separated-workflows.md', 'requirements/unified-workbench.md', 'requirements/measurement-deletion.md', 'user-guide/multi-point-projects.md', 'user-guide/portable-package.md', 'user-guide/projects.md', 'user-guide/sensor-catalog.md', 'user-guide/continuous-h1.md', 'user-guide/recorded-impacts.md', 'algorithms/recorded-impacts.md', 'algorithms/continuous-h1.md', 'user-guide/continuous-signals.md', 'algorithms/signal-band-power.md', 'formats/mtproj.md', 'formats/mtsignal.md', 'formats/mtsignalset.md', 'formats/signal-workspace.md')) {
        $target = Join-Path $docPath $doc; New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination $target
    }
    foreach ($doc in @('user-guide/initial-identification.md', 'user-guide/shared-real-refinement.md', 'algorithms/shared-real-refinement.md', 'user-guide/mode-shape-output.md')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination (Join-Path $docPath $doc)
    }
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/current-measurement.md') -Destination (Join-Path $docPath 'user-guide/current-measurement.md')
    foreach ($doc in @('user-guide/common-modal-current.md', 'user-guide/refinement-settings.md', 'user-guide/real-modal-search-bounds.md', 'user-guide/single-frf-parameters.md', 'user-guide/matrix-dynamics.md', 'algorithms/matrix-dynamics.md', 'formats/matrix-dynamics-model.md')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination (Join-Path $docPath $doc)
    }
    foreach ($doc in @('requirements/dynamics-export-localization.md', 'user-guide/real-modal-dynamics.md', 'algorithms/real-modal-dynamics.md', 'user-guide/dynamics-export.md', 'formats/dynamics-model.md')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination (Join-Path $docPath $doc)
    }
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/single-analysis-versions.md') -Destination (Join-Path $docPath 'user-guide/single-analysis-versions.md')
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/single-policy-comparison.md') -Destination (Join-Path $docPath 'user-guide/single-policy-comparison.md')
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/candidate-decisions.md') -Destination (Join-Path $docPath 'user-guide/candidate-decisions.md')
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/requirements/candidate-decisions.md') -Destination (Join-Path $docPath 'requirements/candidate-decisions.md')
    foreach ($doc in @('repeatability-study', 'repeatability-study-protocol', 'single-policy-audit', 'weak-mode-diagnosis', 'weak-mode-diagnosis-protocol', 'iterated-lscf-study', 'iterated-lscf-study-protocol', 'weighted-lscf-study', 'weighted-lscf-study-protocol')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/algorithms/$doc.md") -Destination (Join-Path $docPath "algorithms/$doc.md")
    }
    $evidencePath = Join-Path $docPath 'algorithms/evidence'; New-Item -ItemType Directory -Path $evidencePath -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/local-single-presentation-20261203.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/single-method-navigation-20261203.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/common-viewer-method-20261203.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-view-state-20261203.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-page-state-20261203.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-page-zoom-20261203.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-main-plot-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/cmp-tables-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/frequency-viewport-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-result-tables-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-spectrum-viewport-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-output-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/transfer-interaction-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/review-feedback-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-input-consistency-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/impact-waveform-context-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/capture-input-consistency-20261204.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/live-impact-replacement-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/ni-capabilities-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/device-setup-consistency-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/capture-lifecycle-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/capture-automatic-stop-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/ni-device-capabilities.md') -Destination (Join-Path $docPath 'user-guide/ni-device-capabilities.md')
    $releaseDocs = Join-Path $docPath 'releases'; New-Item -ItemType Directory -Path $releaseDocs -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.11.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.12.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.13.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.14.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.15.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.16.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.17.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.18.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.19.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.20.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.21.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.22.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.23.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.24.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.25.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.26.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.27.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.28.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.29.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.30.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.31.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.32.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.33.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.34.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.35.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.36.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.37.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.38.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.39.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.40.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.41.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.42.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.43.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.44.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.45.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.46.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.47.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.78.48.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.0.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.1.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.2.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.3.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.4.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.11.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.14.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.15.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.16.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.17.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.18.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.19.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.20.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/spectrum-cursors-07920.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/view-range-feedback-07919.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/chain-trend-07918.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/region-spectrum-07917.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/stability-readouts-07916.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/cmif.md') -Destination (Join-Path $docPath 'user-guide/cmif.md')
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/cmif-readouts-07915.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/refinement-readouts-07914.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.13.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/diagnostic-readouts-07913.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.12.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-axis-07912.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/range-margin-07911.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.10.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/transfer-empty-07910.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.9.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/impact-readout-0799.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.8.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/h1-band-statistics-0798.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.7.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/h1-tracker-0797.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.6.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/h1-processing-0796.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/releases/0.79.5.md') -Destination $releaseDocs
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/candidate-range-feedback-0795.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/local-fit-diagnostics-0794.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/local-bounds-context-0793.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/identification-feedback-0792.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/local-fit-draft-0791.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/initial-identification-0790.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-plot-navigation-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-peak-navigation-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/transfer-gesture-viewport-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/transfer-band-focus-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/plot-reset-availability-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-time-gesture-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/capture-preview-context-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/sensor-target-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/sensor-retention-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/signal-type-switch-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/channel-error-focus-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/channel-setup-feedback-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-busy-reset-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/transfer-band-gesture-20261211.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-defaults-feedback-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/modal-busy-presentation-20261210.json') -Destination $evidencePath
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/cmp-import.md') -Destination (Join-Path $docPath 'user-guide/cmp-import.md')
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/evidence/mode-shape-output-20261203.json') -Destination (Join-Path $evidencePath 'mode-shape-output-20261203.json')
    foreach ($evidence in @('modal-sort-selection-20261129.json', 'modal-table-focus-20261129.json', 'modal-viewer-scroll-20261129.json', 'modal-axis-readability-20261129.json', 'modal-vertical-view-20261129.json', 'modal-view-history-20261129.json', 'modal-view-range-20261129.json', 'modal-viewer-actions-20261129.json', 'modal-viewer-layout-20261129.json', 'modal-table-sort-20261129.json', 'modal-table-return-20261129.json', 'modal-tracker-consistency-20261129.json', 'modal-plot-consistency-20261129.json', 'refinement-input-precision-20261128.json', 'modal-selection-validation-20261128.json', 'common-input-readiness-20261128.json', 'modal-scan-input-20261128.json', 'modal-result-reset-20261128.json', 'common-method-navigation-20261128.json', 'export-interaction-20261128.json', 'modal-focus-20261128.json', 'refinement-recovery-20261128.json', 'scan-recovery-20261128.json', 'scan-draft-20261128.json', 'candidate-visibility-20261128.json', 'candidate-refresh-20261128.json', 'modal-navigation-20261128.json', 'modal-continuity-20261128.json', 'modal-presentation-20261128.json', 'common-presentation-20261128.json', 'workflow-audit-20261127.json', 'common-search-20261127.json', 'common-current-20261127.json', 'workflow-audit-20261125.json', 'refinement-consistency-20261125.json', 'real-modal-bounds-20261125.json', 'single-frf-parameters-20261125.json', 'matrix-dynamics-20261125.json', 'real-modal-dynamics-20261124.json', 'vector-fitting-integration-20261124.json', 'repeatability-study-20261123.json', 'single-policy-audit-20261123.json', 'weak-mode-study-20261123.json', 'iterated-scan-study-20261120.json', 'weighted-scan-study-20261120.json')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/algorithms/evidence/$evidence") -Destination (Join-Path $evidencePath $evidence)
    }
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/user-guide/single-scan-diagnostics.md') -Destination (Join-Path $docPath 'user-guide/single-scan-diagnostics.md')
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/algorithms/single-scan-continuation.md') -Destination (Join-Path $docPath 'algorithms/single-scan-continuation.md')
    foreach ($doc in @('user-guide/modal-input-diagnosis.md', 'requirements/modal-input-diagnosis.md', 'user-guide/single-representatives.md', 'algorithms/single-representatives.md', 'requirements/single-representatives.md', 'requirements/single-scan-diagnostics.md')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination (Join-Path $docPath $doc)
    }
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/requirements/refinement-adoption.md') -Destination (Join-Path $docPath 'requirements/refinement-adoption.md')
    foreach ($doc in @('user-guide/single-duplicate-review.md', 'requirements/single-duplicate-review.md')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination (Join-Path $docPath $doc)
    }
    foreach ($doc in @('user-guide/iepe-diagnostics.md', 'requirements/iepe-diagnostics.md', 'user-guide/live-impacts.md', 'requirements/live-impacts.md')) {
        Copy-Item -LiteralPath (Join-Path $repoPath "docs/$doc") -Destination (Join-Path $docPath $doc)
    }
    $assets = Get-Content -LiteralPath (Join-Path $buildPath 'obj/ModalTesting.Desktop/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
    $cachePath = $assets.project.restore.packagesPath
    $dependencies = [Collections.Generic.List[object]]::new()
    $licensePath = Join-Path $stagePath 'licenses'; New-Item -ItemType Directory -Path $licensePath | Out-Null
    $libraryPaths = @($assets.libraries.GetEnumerator() | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object { $_.Value.path })
    $libraryPaths += @("microsoft.netcore.app.runtime.win-x64/$runtimeVersion", "microsoft.windowsdesktop.app.runtime.win-x64/$runtimeVersion")
    foreach ($library in $libraryPaths | Sort-Object -Unique) {
        $libraryRoot = Join-Path $cachePath $library
        $libraryName = $library.Replace('/', '-')
        $destination = Join-Path $licensePath $libraryName
        New-Item -ItemType Directory -Path $destination | Out-Null
        $licenseFiles = @(Get-ChildItem -LiteralPath $libraryRoot -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)' })
        foreach ($file in $licenseFiles) { Copy-Item -LiteralPath $file.FullName -Destination $destination }
        if ($library -like 'oxyplot.*') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'licenses/OxyPlot.txt') -Destination $destination }
        if ($library -like 'pdfsharp-wpf/*') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'licenses/PDFsharp.txt') -Destination $destination }
        if ($library -like 'mathnet.numerics/*') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'licenses/MathNet.txt') -Destination $destination }
        if (@(Get-ChildItem -LiteralPath $destination -File).Count -eq 0) { throw "Missing license text for $library" }
        $nuspec = @(Get-ChildItem -LiteralPath $libraryRoot -Filter '*.nuspec' -File)[0]
        Copy-Item -LiteralPath $nuspec.FullName -Destination $destination
        $dependencies.Add([ordered]@{ Package = $library; Notices = "licenses/$libraryName" })
    }
    @"
ModalTesting $version - GPL-3.0-only
Source commit: $sourceCommit
Complete corresponding project source and build scripts:
https://github.com/xiangcaizi/modal-testing/tree/$sourceCommit
https://github.com/xiangcaizi/modal-testing/releases/tag/v$version
Build instructions: docs/development.md
Third-party sources and licenses: THIRD-PARTY-NOTICES.md and licenses/
"@ | Set-Content -LiteralPath (Join-Path $stagePath 'SOURCE.txt') -Encoding utf8
    Copy-Item -LiteralPath (Join-Path $repoPath 'docs/development.md') -Destination (Join-Path $docPath 'development.md')
    $files = @(Get-ChildItem -LiteralPath $stagePath -Recurse -File | Sort-Object FullName | ForEach-Object {
        [ordered]@{ Path = [IO.Path]::GetRelativePath($stagePath, $_.FullName).Replace('\', '/'); Bytes = $_.Length; Sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    })
    [ordered]@{ Version = $version; RuntimeIdentifier = 'win-x64'; RuntimeVersion = $runtimeVersion; SelfContained = $true;
        SourceCommit = $sourceCommit; SourceDirty = $dirty; BuiltUtc = [DateTime]::UtcNow.ToString('O'); Dependencies = $dependencies; Files = $files
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $stagePath 'package-manifest.json') -Encoding utf8
    $evidenceRoot = Join-Path $repoPath "artifacts/validation/portable-package/$runId"
    & (Join-Path $PSScriptRoot 'Test-Portable.ps1') -PackageDirectory $stagePath -EvidenceDirectory (Join-Path $evidenceRoot 'before-zip')
    $stagedZip = Join-Path $stageRoot "$name.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($stagePath, $stagedZip, [IO.Compression.CompressionLevel]::Optimal, $true)
    $unzipRoot = Join-Path $evidenceRoot '解压 复测'
    [IO.Compression.ZipFile]::ExtractToDirectory($stagedZip, $unzipRoot)
    & (Join-Path $PSScriptRoot 'Test-Portable.ps1') -PackageDirectory (Join-Path $unzipRoot $name) -EvidenceDirectory (Join-Path $evidenceRoot 'after-unzip')
    # Move only new, fully verified build outputs; both resolved targets must stay within this repository's artifacts.
    $artifactRoot = [IO.Path]::GetFullPath((Join-Path $repoPath 'artifacts')) + [IO.Path]::DirectorySeparatorChar
    foreach ($movePath in @($stagePath, $finalPath, $stagedZip, $zipPath)) {
        if (-not [IO.Path]::GetFullPath($movePath).StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Package move escaped artifacts.' }
    }
    Move-Item -LiteralPath $stagePath -Destination $finalPath
    Move-Item -LiteralPath $stagedZip -Destination $zipPath
    $zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    "$zipHash  $name.zip" | Set-Content -LiteralPath "$zipPath.sha256" -Encoding ascii
    [ordered]@{ Status = 'passed'; Version = $version; Package = $finalPath; Zip = $zipPath; ZipBytes = (Get-Item -LiteralPath $zipPath).Length; ZipSha256 = $zipHash;
        Files = $files.Count; SourceCommit = $sourceCommit; SourceDirty = $dirty; Evidence = $evidenceRoot
    } | ConvertTo-Json | Set-Content -LiteralPath "$finalPath.validation.json" -Encoding utf8
    Write-Output "Verified portable package: $zipPath"
} finally { Pop-Location }
