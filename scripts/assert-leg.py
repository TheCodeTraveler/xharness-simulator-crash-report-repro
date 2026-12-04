#!/usr/bin/env python3
"""Judge one leg from the JSON files the xunit scenarios wrote. A missing file fails the leg."""
import json
import os
import sys

OWN_PID = 200

def bug_case(reason):
    return lambda r: (r["matchedReport"] is not None and r["matchedProcessId"] == r["reportPid"] != OWN_PID
                      and r["matchReason"] == reason and len(r["copiedReports"]) == 1)


def own_case(reason):
    return lambda r: r["matchedReport"] is not None and r["matchedProcessId"] == OWN_PID and r["matchReason"] == reason


def foreign_ignored(r):
    return r["matchedReport"] is None and r["reportsCreatedDuringRun"] == 1 and len(r["copiedReports"]) == 1


def no_report(r):
    return r["matchedReport"] is None and r["reportsCreatedDuringRun"] == 0 and not r["copiedReports"]


BUNDLE, NAME = "bundle identifier", "process name"

LEGS = {
    "bug": [
        ("unpatched", "foreign-report",
         "unmodified xharness: a crash report from ANOTHER simulator (pid 300), matched by bundle identifier, is matched as this run's crash",
         bug_case(BUNDLE)),
        ("unpatched", "foreign-report-no-bundle-id",
         "unmodified xharness: same, but the report has no bundle id, so it is matched by process name (the real-world case)",
         bug_case(NAME)),
    ],
    "control": [
        ("unpatched", "no-report",
         "unmodified xharness, no crash report: nothing is matched",
         no_report),
        ("unpatched", "own-report",
         "unmodified xharness, own simulator's report (pid 200), bundle identifier: matched",
         own_case(BUNDLE)),
        ("unpatched", "own-report-no-bundle-id",
         "unmodified xharness, own simulator's report (pid 200), process name: matched",
         own_case(NAME)),
    ],
    "fix": [
        ("patched", "no-report",
         "patched xharness, no crash report: nothing is matched",
         no_report),
        ("patched", "foreign-report",
         "patched xharness, foreign report with bundle id: not matched (still copied)",
         foreign_ignored),
        ("patched", "foreign-report-no-bundle-id",
         "patched xharness, foreign report without bundle id: not matched (still copied)",
         foreign_ignored),
        ("patched", "own-report",
         "patched xharness, own report (bundle identifier): still matched",
         own_case(BUNDLE)),
        ("patched", "own-report-no-bundle-id",
         "patched xharness, own report (process name): still matched",
         own_case(NAME)),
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
            observed = f"matchedReport={r['matchedReport']}, matchedProcessId={r['matchedProcessId']}, reportsCreatedDuringRun={r['reportsCreatedDuringRun']}, matchReason={r['matchReason']}, copiedReports={len(r['copiedReports'])}"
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
