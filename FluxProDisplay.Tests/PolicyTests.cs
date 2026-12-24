using System.Security.Principal;
using Xunit;

namespace FluxProDisplay.Tests;

public class PolicyTests
{
    [Fact]
    public void PawnIoMissingVersionRequiresInstall()
    {
        Assert.Contains("not installed", PreflightPolicy.GetPawnIoProblem(null));
    }

    [Theory]
    [InlineData("2.0.9.9")]
    [InlineData("1.0")]
    public void PawnIoOlderVersionRequiresUpdate(string version)
    {
        Assert.Contains("outdated", PreflightPolicy.GetPawnIoProblem(new Version(version)));
    }

    [Theory]
    [InlineData("2.1.0.0")]
    [InlineData("2.2.0.0")]
    public void PawnIoSupportedVersionHasNoProblem(string version)
    {
        Assert.Null(PreflightPolicy.GetPawnIoProblem(new Version(version)));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    public void IUnityConflictRequiresEitherProcess(bool iUnity, bool service, bool expected)
    {
        Assert.Equal(expected, PreflightPolicy.IsIUnityRunning(iUnity, service));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Flux Pro\FluxProDisplay.exe", "\"C:\\Program Files\\Flux Pro\\FluxProDisplay.exe\"")]
    [InlineData(@"C:\FluxProDisplay.exe", "\"C:\\FluxProDisplay.exe\"")]
    public void ServiceExecutablePathIsQuoted(string input, string expected)
    {
        Assert.Equal(expected, ServiceRegistrationPolicy.QuoteExecutablePath(input));
    }
}
