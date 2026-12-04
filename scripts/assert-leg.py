#!/usr/bin/env python3
"""Judge one leg from the JSON files the xunit scenarios wrote. A missing file fails the leg."""
import json
import os
import sys

OWN_PID = 200

# leg: list of (variant, scenario, expectation, predicate on the result)
LEGS = {
    "bug": [
        ("unpatched", "foreign-report",
         "unmodified xharness: a same-name crash report from ANOTHER simulator (pid 300) is matched as this run's crash",
         lambda r: r["matchedReport"] is not None and r["matchedProcessId"] == r["reportPid"] != OWN_PID),
    ],
    "control": [
        ("unpatched", "no-report",
         "unmodified xharness, no crash report: nothing is matched",
         lambda r: r["matchedReport"] is None and r["reportsCreatedDuringRun"] == 0),
        ("unpatched", "own-report",
         "unmodified xharness, crash report of this run's own simulator (pid 200): matched",
         lambda r: r["matchedReport"] is not None and r["matchedProcessId"] == OWN_PID),
    ],
    "fix": [
        ("patched", "foreign-report",
         "patched xharness, same foreign report as bug: ignored",
         lambda r: r["matchedReport"] is None and r["reportsCreatedDuringRun"] == 1),
        ("patched", "own-report",
         "patched xharness, own simulator's report: still matched",
         lambda r: r["matchedReport"] is not None and r["matchedProcessId"] == OWN_PID),
    ],
}


def main():
    leg, results_dir = sys.argv[1], sys.argv[2]
    all_ok = True
    rows = []
    for variant, scenario, expected, predicate in LEGS[leg]:
        path = os.path.join(results_dir, f"{variant}-{scenario}.json")
        if not os.path.exists(path):
            observed, ok = f"MISSING {os.path.basename(path)}: the test did not run", False
        else:
            with open(path) as f:
                r = json.load(f)
            ok = bool(predicate(r))
            observed = f"matchedReport={r['matchedReport']}, matchedProcessId={r['matchedProcessId']}, reportsCreatedDuringRun={r['reportsCreatedDuringRun']}"
        all_ok &= ok
        rows.append(f"| {leg} | {expected} | {observed} | {'PASS' if ok else 'FAIL'} |")
    print("\n".join(rows))
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a") as f:
            if leg == "bug":
                f.write("| Leg | Expected | Observed | Result |\n|---|---|---|---|\n")
            f.write("\n".join(rows) + "\n")
    sys.exit(0 if all_ok else 1)


main()
