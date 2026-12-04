#!/usr/bin/env bash
# One-command local repro: ./scripts/repro.sh  (needs git, python3, internet; any OS with bash)
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
work="${WORK_DIR:-$root/work}"
rm -rf "$work"; mkdir -p "$work"
"$root/scripts/checkout-xharness.sh" "$work/xharness-unpatched"
"$root/scripts/run-xunit.sh" unpatched "$work/xharness-unpatched" "$work/results"
"$root/scripts/checkout-xharness.sh" "$work/xharness-patched"
"$root/scripts/run-xunit.sh" patched "$work/xharness-patched" "$work/results" "$root/patches/pass-simulator-udid.patch"
rc=0
for leg in bug control fix; do
  python3 "$root/scripts/assert-leg.py" "$leg" "$work/results" || rc=1
done
exit $rc
