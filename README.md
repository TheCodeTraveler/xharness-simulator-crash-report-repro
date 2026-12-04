# xharness-simulator-crash-report-repro

On a host that runs more than one iOS simulator, `CrashSnapshotReporter` (dotnet/xharness) scans the host-wide `~/Library/Logs/DiagnosticReports` and matches a new report to the app by bundle id or process name only. A crash of the same app on another simulator is reported as this run's crash (`matchedReport`) and its `.ips` is copied into this run's output.

Upstream issue: (to be filed)
CI: (run link added after the first run)

## Repro

```bash
./scripts/repro.sh   # needs bash, git, python3, internet; macOS or Linux
```

It checks out dotnet/xharness at `3aef03a84ca48d693e99157858c6d5d1f0b9ee57` (main; the latest published package `11.0.0-prerelease.26569.1` is that commit, and the real-world runs used `26556.1`, whose `CrashSnapshotReporter.cs` is identical) with the SDK its `global.json` selects, adds one xunit file ([tests/CrashSnapshotReporterSimulatorRepro.cs](tests/CrashSnapshotReporterSimulatorRepro.cs)) and runs the real `CrashSnapshotReporter` in simulator mode against a fake `$HOME/Library/Logs/DiagnosticReports`. The reports mirror the real `.ips` layout, with `procPath` and `coalitionName` naming a simulator UDID. The reporter is for the run on simulator `AAAAAAAA-...` (app pid 200):

1. `StartCaptureAsync` on an empty directory.
2. A `Sample-*.ips` with the app's bundle id and process name appears.
3. `EndCaptureAsync`.

## Observed vs expected

- Observed: a report from simulator `BBBBBBBB-...` (pid 300) becomes `MatchedReport` (match reason "process name" or "bundle identifier").
- Expected: it is ignored, because its `coalitionName` and `procPath` name another simulator. The run's own report (simulator `AAAAAAAA-...`, pid 200) must still match.

## Legs

| Leg | Setup | Leg passes when |
|---|---|---|
| bug | unmodified xharness, report from the other simulator | `MatchedReport` is that foreign report (pid 300) |
| control | unmodified xharness: (a) no report, (b) the run's own simulator's report | (a) `MatchedReport` is null; (b) it is the own report (pid 200) |
| fix | [patched copy](patches/pass-simulator-udid.patch): optional `simulatorUdid` ctor argument; reports naming another UDID are skipped | foreign report ignored; own report still matched |

Each scenario writes `results/<variant>-<scenario>.json`; `scripts/assert-leg.py` judges it and fails when a file is missing. The workflow ([.github/workflows/repro.yml](.github/workflows/repro.yml)) is green only when the bug leg shows the bug and the control and fix legs are clean. The job summary has a table of expected vs observed per leg.

Local result: all five scenario checks PASS (bug, 2 control, 2 fix). Judging the fix leg on unpatched results, and the bug leg on patched results, exits 1.

## Real-world evidence

Two runs on a Mac running several simulators in parallel (XHarness `11.0.0-prerelease.26556.1`):

- A run on simulator `C5889716` passed 439/439 with its own app at pid 79259. XHarness logged `Matched crash report ...-203418.ips ... (process name)` and wrote `matchedReport.processId 79831` into `xharness-result.json`. That report's `coalitionName` is `com.apple.CoreSimulator.SimDevice.C65D8A29-...`, a concurrent run whose app had crashed. XHarness's own exit code stayed 0; a caller that trusts `matchedReport` fails the passing run.
- A run on `DD2FAC4B` whose own app did crash (exit 80) was given pid 24380 from simulator `3780D6D5`, so the attached report and stack belong to another run.

## Root cause

[`CrashSnapshotReporter.cs`](https://github.com/dotnet/xharness/blob/3aef03a84ca48d693e99157858c6d5d1f0b9ee57/src/Microsoft.DotNet.XHarness.iOS.Shared/CrashSnapshotReporter.cs#L377-L388): the simulator snapshot is every file in the host's `DiagnosticReports`, shared by all simulators. [Matching](https://github.com/dotnet/xharness/blob/3aef03a84ca48d693e99157858c6d5d1f0b9ee57/src/Microsoft.DotNet.XHarness.iOS.Shared/CrashSnapshotReporter.cs#L276-L284) compares bundle id or process name only. The pid is parsed but only stored, and the class never receives the simulator UDID. When the results file is missing (`TestReporter.cs` L567-L574), a foreign `MatchedReport` also turns the outcome into an app crash (exit 80).

## Recommended fix

Pass the simulator UDID (and the launched pid when known) to `CrashSnapshotReporter`. For simulator runs, skip reports whose `coalitionName` or `procPath` names another UDID, and prefer a pid match. See [the patch](patches/pass-simulator-udid.patch), which covers the reporter; callers (`AppRunner`, `AppTester`) would pass `device.UDID`.

Related: dotnet/xharness#1685 (closed; #1696 added bundle id / process name matching and left this gap), dotnet/xharness#1672 (device path).
