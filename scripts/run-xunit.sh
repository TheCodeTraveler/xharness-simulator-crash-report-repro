#!/usr/bin/env bash
# Usage: run-xunit.sh <variant: unpatched|patched> <xharness-checkout> <results-dir> [patch-file]
set -euo pipefail
variant="$1"
checkout="$(cd "$2" && pwd)"
results_dir="$(mkdir -p "$3" && cd "$3" && pwd)"
patch_file="${4:-}"
repo_root="$(cd "$(dirname "$0")/.." && pwd)"
tests_project="$checkout/tests/Microsoft.DotNet.XHarness.iOS.Shared.Tests"

cp "$repo_root/tests/CrashSnapshotReporterSimulatorRepro.cs" "$tests_project/"
if [ -n "$patch_file" ]; then
  git -C "$checkout" apply "$patch_file"
fi

test_filter="FullyQualifiedName~CrashSnapshotReporterSimulatorRepro"
if [ -n "$patch_file" ]; then
  test_filter="$test_filter|FullyQualifiedName~CrashReportSnapshotTests"
fi

export REPRO_RESULTS_DIR="$results_dir"
export REPRO_VARIANT="$variant"
(cd "$checkout" && ./.dotnet/dotnet test tests/Microsoft.DotNet.XHarness.iOS.Shared.Tests/Microsoft.DotNet.XHarness.iOS.Shared.Tests.csproj \
  -c Release --filter "$test_filter")
