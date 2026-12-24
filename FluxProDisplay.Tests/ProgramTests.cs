using Xunit;

namespace FluxProDisplay.Tests;

public class ProgramTests
{
    [Theory]
    [InlineData("help")]
    [InlineData("unexpected")]
    [InlineData("INSTALL-extra")]
    public void UnknownCommandPrintsUsageAndReturnsError(string command)
    {
        var originalOut = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);

            var result = Program.Main([command]);

            Assert.Equal(1, result);
            Assert.Contains("Usage:", output.ToString());
            Assert.Contains(AppMetadata.Name, output.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Theory]
    [InlineData("install")]
    [InlineData("INSTALL")]
    public void InstallCommandRunsInstallHandler(string command)
    {
        var calls = 0;
        var result = ProgramCommand.Run([command], () => ++calls, () => -2, () => -3, () => { });

        Assert.Equal(1, result);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("uninstall")]
    [InlineData("UNINSTALL")]
    public void UninstallCommandRunsUninstallHandler(string command)
    {
        var calls = 0;
        var result = ProgramCommand.Run([command], () => -2, () => ++calls, () => -3, () => { });

        Assert.Equal(1, result);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void EmptyArgumentsRunApplicationHandler()
    {
        var calls = 0;
        var result = ProgramCommand.Run([], () => -2, () => -3, () => ++calls, () => { });

        Assert.Equal(1, result);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void HostRegistersWorkerAndRuntimeServices()
    {
        using var host = Program.CreateHost([]);

        Assert.NotNull(host.Services.GetService(typeof(IDisplayRuntime)));
        Assert.NotNull(host.Services.GetService(typeof(IPollTimerFactory)));
        Assert.NotNull(host.Services.GetService(typeof(DisplayStatusState)));
        Assert.NotNull(host.Services.GetService(typeof(Microsoft.Extensions.Hosting.IHostedService)));
    }

    [Fact]
    public void HostAppliesDebugLoggingConfigurationWhenEnabled()
    {
        using var host = Program.CreateHost(["AppInfo:Debug=true"]);

        Assert.NotNull(host.Services.GetService(typeof(Microsoft.Extensions.Hosting.IHostedService)));
    }
}
