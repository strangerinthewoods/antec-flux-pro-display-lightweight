using Xunit;

namespace FluxProDisplay.Tests;

public class PreflightChecksTests
{
    [Fact]
    public void ProcessAndRegistryPreflightChecksRunOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;

        _ = PreflightChecks.IsIUnityRunning();
        var driverProblem = PreflightChecks.GetPawnIoProblem();

        Assert.True(driverProblem == null ||
                    driverProblem.Contains("PawnIO driver is not installed", StringComparison.Ordinal) ||
                    driverProblem.Contains("PawnIO driver is outdated", StringComparison.Ordinal));
    }
}
