// Copied into tests/Microsoft.DotNet.XHarness.iOS.Shared.Tests of a dotnet/xharness checkout.
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.DotNet.XHarness.Common.Logging;
using Microsoft.DotNet.XHarness.iOS.Shared.Execution;
using Microsoft.DotNet.XHarness.iOS.Shared.Logging;
using Moq;
using Xunit;

namespace Microsoft.DotNet.XHarness.iOS.Shared.Tests;

// Each scenario records what it observed in $REPRO_RESULTS_DIR/<prefix>-<scenario>.json (prefix: REPRO_VARIANT);
// scripts/assert-leg.py judges it, so a test that did not run cannot pass.
public class CrashSnapshotReporterSimulatorRepro
{
    const string appName = "Sample";
    const string appBundleId = "com.example.sample";
    const string ownSimulatorUdid = "AAAAAAAA-1111-2222-3333-444444444444";
    const string otherSimulatorUdid = "BBBBBBBB-5555-6666-7777-888888888888";
    const int ownAppPid = 200;
    const int otherAppPid = 300;

    [Fact]
    public Task CrashOfSameAppOnAnotherSimulator() => RunScenarioAsync("foreign-report", otherSimulatorUdid, otherAppPid);

    [Fact]
    public Task CrashOfTheRunsOwnApp() => RunScenarioAsync("own-report", ownSimulatorUdid, ownAppPid);

    [Fact]
    public Task CrashOfSameAppOnAnotherSimulatorWithoutBundleId() => RunScenarioAsync("foreign-report-no-bundle-id", otherSimulatorUdid, otherAppPid, includeBundleId: false);

    [Fact]
    public Task CrashOfTheRunsOwnAppWithoutBundleId() => RunScenarioAsync("own-report-no-bundle-id", ownSimulatorUdid, ownAppPid, includeBundleId: false);

    [Fact]
    public Task NoCrash() => RunScenarioAsync("no-report", reportSimulatorUdid: null, reportPid: 0);

    static async Task RunScenarioAsync(string scenario, string reportSimulatorUdid, int reportPid, bool includeBundleId = true)
    {
        var resultsDirectory = Environment.GetEnvironmentVariable("REPRO_RESULTS_DIR")
            ?? throw new InvalidOperationException("REPRO_RESULTS_DIR is not set");
        var variant = Environment.GetEnvironmentVariable("REPRO_VARIANT")
            ?? throw new InvalidOperationException("REPRO_VARIANT is not set");
        Directory.CreateDirectory(resultsDirectory);

        var fakeHome = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var reportsDirectory = Path.Combine(fakeHome, "Library", "Logs", "DiagnosticReports");
        Directory.CreateDirectory(reportsDirectory);
        var xcodeRoot = Path.Combine(fakeHome, "Xcode");
        Directory.CreateDirectory(xcodeRoot);

        var originalHome = Environment.GetEnvironmentVariable("HOME");
        Environment.SetEnvironmentVariable("HOME", fakeHome);
        try
        {
            var processManager = new Mock<IMlaunchProcessManager>();
            processManager.SetupGet(x => x.XcodeRoot).Returns(xcodeRoot);

            var copiedReports = new System.Collections.Generic.List<string>();
            var logs = new Mock<ILogs>();
            logs.Setup(x => x.Create(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool?>()))
                .Returns(() => Mock.Of<IFileBackedLog>());
            logs.Setup(x => x.AddFile(It.IsAny<string>(), It.IsAny<string>()))
                .Returns((string path, string _) =>
                {
                    copiedReports.Add(Path.GetFileName(path));
                    return Mock.Of<IFileBackedLog>(log => log.FullPath == path);
                });

            var reporter = CreateReporter(processManager.Object, logs.Object);

            await reporter.StartCaptureAsync();

            string reportName = null;
            if (reportSimulatorUdid is not null)
            {
                reportName = $"{appName}-2026-12-01-0000{reportPid}.ips";
                WriteSimulatorReport(Path.Combine(reportsDirectory, reportName), reportSimulatorUdid, reportPid, includeBundleId);
            }

            await reporter.EndCaptureAsync(TimeSpan.FromSeconds(2));

            var matched = reporter.CaptureDiagnostics.MatchedReport;
            File.WriteAllText(Path.Combine(resultsDirectory, $"{variant}-{scenario}.json"), JsonSerializer.Serialize(new
            {
                variant,
                scenario,
                ownSimulatorUdid,
                ownAppPid,
                reportSimulatorUdid,
                reportPid,
                reportsCreatedDuringRun = reporter.CaptureDiagnostics.ReportsCreatedDuringRun,
                matchedReport = matched?.Name,
                matchedProcessId = matched?.ProcessId,
                matchReason = matched?.MatchReason,
                copiedReports,
            }));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", originalHome);
            Directory.Delete(fakeHome, recursive: true);
        }
    }

    // The unmodified reporter has no simulator UDID parameter; the patched copy adds an optional last one.
    static CrashSnapshotReporter CreateReporter(IMlaunchProcessManager processManager, ILogs logs)
    {
        var appInformation = new AppBundleInformation(appName, appBundleId, "/tmp", "/tmp", supports32b: false);
        var constructor = typeof(CrashSnapshotReporter).GetConstructors().Single();
        var arguments = constructor.GetParameters().Select(parameter => parameter.Name switch
        {
            "processManager" => (object)processManager,
            "log" => Mock.Of<ILog>(),
            "logs" => logs,
            "isDevice" => false,
            "deviceName" => null,
            "appInformation" => appInformation,
            "simulatorUdid" => ownSimulatorUdid,
            _ => parameter.HasDefaultValue ? parameter.DefaultValue : throw new InvalidOperationException($"Unexpected parameter {parameter.Name}"),
        }).ToArray();
        return (CrashSnapshotReporter)constructor.Invoke(arguments);
    }

    // Mirrors the real .ips layout: a JSON header line, then a JSON payload that names the simulator in procPath and coalitionName.
    static void WriteSimulatorReport(string path, string simulatorUdid, int pid, bool includeBundleId)
    {
        // Without bundleID (and no bundleInfo in the payload) only the process name can match, as in the real run whose verdict flipped.
        var header = includeBundleId
            ? JsonSerializer.Serialize(new { app_name = appName, bundleID = appBundleId, bug_type = "309", timestamp = "2026-12-01 00:00:00.00 +0000" })
            : JsonSerializer.Serialize(new { app_name = appName, name = appName, bug_type = "309", timestamp = "2026-12-01 00:00:00.00 +0000" });
        var body = JsonSerializer.Serialize(new
        {
            pid,
            procName = appName,
            procPath = $"/Users/runner/Library/Developer/CoreSimulator/Devices/{simulatorUdid}/data/Containers/Bundle/Application/X/{appName}.app/{appName}",
            coalitionName = $"com.apple.CoreSimulator.SimDevice.{simulatorUdid}",
        });
        File.WriteAllText(path, header + "\n" + body);
    }
}
