# xharness-simulator-crash-report-repro

On a host that runs more than one iOS simulator, `CrashSnapshotReporter` (dotnet/xharness) scans the host-wide `~/Library/Logs/DiagnosticReports` and matches a new report to the app by bundle id or process name only. A crash of the same app on another simulator is reported as this run's crash (`matchedReport`). The reporter also copies that `.ips` into this run's logs ([`CrashSnapshotReporter.cs` L127](https://github.com/dotnet/xharness/blob/3aef03a84ca48d693e99157858c6d5d1f0b9ee57/src/Microsoft.DotNet.XHarness.iOS.Shared/CrashSnapshotReporter.cs#L127), recorded as `copiedReports`).

Upstream issue: (to be filed)
CI: [Repro workflow runs](https://github.com/TheCodeTraveler/xharness-simulator-crash-report-repro/actions/workflows/repro.yml) (green only when all three legs hold; the run link for the final version is added after it passes)

## Repro

```bash
./scripts/repro.sh   # needs bash, git, python3, internet; macOS or Linux
```

It does this:

- Checks out dotnet/xharness at `3aef03a84ca48d693e99157858c6d5d1f0b9ee57` (main; the latest published package `11.0.0-prerelease.26569.1` is that commit, and the real-world runs used `26556.1`, whose `CrashSnapshotReporter.cs` is identical), with the SDK its `global.json` selects.
- Adds one xunit file ([tests/CrashSnapshotReporterSimulatorRepro.cs](tests/CrashSnapshotReporterSimulatorRepro.cs)).
- Runs the real `CrashSnapshotReporter` in simulator mode against a fake `$HOME/Library/Logs/DiagnosticReports`.

The reports mirror the real `.ips` layout, with `procPath` and `coalitionName` naming a simulator UDID. The reporter is for the run on simulator `AAAAAAAA-...` (app pid 200):

1. `StartCaptureAsync` on an empty directory.
2. A `Sample-*.ips` appears. Variant A has the app's bundle id in the header (matched by "bundle identifier"). Variant B has no bundle id, as in the real run whose verdict flipped, so only the process name can match.
3. `EndCaptureAsync`.

## Observed vs expected

- Observed: a report from simulator `BBBBBBBB-...` (pid 300) becomes `MatchedReport` (match reason "bundle identifier" in variant A, "process name" in variant B).
- Expected: it is ignored, because its `coalitionName` and `procPath` name another simulator. The run's own report (simulator `AAAAAAAA-...`, pid 200) must still match.

## Legs

| Leg | Setup | Leg passes when |
|---|---|---|
| bug | unmodified xharness, report from the other simulator (variants A and B) | `MatchedReport` is that foreign report (pid 300) with the expected match reason |
| control | unmodified xharness: (a) no report, (b) the run's own simulator's report (variants A and B) | (a) `MatchedReport` is null; (b) it is the own report (pid 200) with the expected match reason |
| fix | [patched copy](patches/pass-simulator-udid.patch): optional `simulatorUdid` ctor argument; reports naming another UDID are not matched (still copied) | no report: nothing matched; foreign report (both variants) not matched; own report (both variants) still matched; upstream `CrashReportSnapshotTests` also run |

Each scenario writes `results/<variant>-<scenario>.json` (including `matchReason` and `copiedReports`); `scripts/assert-leg.py` judges it, asserts the match reason, and fails when a file is missing. The workflow ([.github/workflows/repro.yml](.github/workflows/repro.yml)) is green only when the bug leg shows the bug and the control and fix legs are clean. The job summary has a table of expected vs observed per leg.

Result: see the latest green [workflow run](https://github.com/TheCodeTraveler/xharness-simulator-crash-report-repro/actions/workflows/repro.yml); its job summary lists every scenario. Locally, all 10 scenario checks PASS (bug 2, control 3, fix 5).

## Real-world evidence

Two runs on a Mac running several simulators in parallel (XHarness `11.0.0-prerelease.26556.1`):

- A run on simulator `C5889716` passed 439/439 with its own app at pid 79259. XHarness logged `Matched crash report ...-203418.ips ... (process name)` and wrote `matchedReport.processId 79831` into `xharness-result.json`. That report's `coalitionName` is `com.apple.CoreSimulator.SimDevice.C65D8A29-...`, a concurrent run whose app had crashed. XHarness's own exit code stayed 0; a caller that trusts `matchedReport` fails the passing run.
- A run on `DD2FAC4B` whose own app did crash (exit 80) was given pid 24380 from simulator `3780D6D5`, so the attached report and stack belong to another run.

## Root cause

[`CrashSnapshotReporter.cs`](https://github.com/dotnet/xharness/blob/3aef03a84ca48d693e99157858c6d5d1f0b9ee57/src/Microsoft.DotNet.XHarness.iOS.Shared/CrashSnapshotReporter.cs#L377-L388): the simulator snapshot is every file in the host's `DiagnosticReports`, shared by all simulators. [Matching](https://github.com/dotnet/xharness/blob/3aef03a84ca48d693e99157858c6d5d1f0b9ee57/src/Microsoft.DotNet.XHarness.iOS.Shared/CrashSnapshotReporter.cs#L276-L284) compares bundle id or process name only. The pid is parsed but only stored, and the class never receives the simulator UDID. When the results file is missing ([`TestReporter.cs` L567-L574](https://github.com/dotnet/xharness/blob/3aef03a84ca48d693e99157858c6d5d1f0b9ee57/src/Microsoft.DotNet.XHarness.iOS.Shared/TestReporter.cs#L567-L574)), a foreign `MatchedReport` also turns the outcome into an app crash (exit 80).

## Recommended fix

Pass the simulator UDID (and the launched pid when known) to `CrashSnapshotReporter`. For simulator runs, skip reports whose `coalitionName` or `procPath` names another UDID, and prefer a pid match. See [the patch](patches/pass-simulator-udid.patch), which covers the reporter; `CrashSnapshotReporterFactory` (which passes no UDID today) and the callers (`AppRunner`, `AppTester`) would pass `device.UDID`.

Related: dotnet/xharness#1685 (closed; [#1696](https://github.com/dotnet/xharness/pull/1696) added bundle id / process name matching and left this gap), dotnet/xharness#1672 (device path).
