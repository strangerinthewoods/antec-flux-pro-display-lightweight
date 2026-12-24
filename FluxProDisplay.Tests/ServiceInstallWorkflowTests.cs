using Xunit;

namespace FluxProDisplay.Tests;

public class ServiceInstallWorkflowTests
{
    [Fact]
    public void InteractiveCommandRequiresAdministrator()
    {
        var platform = new FakePlatform { IsAdministrator = false };
        var invoked = false;

        var result = new ServiceInstallWorkflow(platform).RunInteractive(() => invoked = true);

        Assert.Equal(1, result);
        Assert.False(invoked);
        Assert.Contains(platform.Errors, message => message.Contains("Administrator privileges"));
    }

    [Fact]
    public void InteractiveCommandRunsAndWaitsForKeyOnlyForOwnedInteractiveConsole()
    {
        var platform = new FakePlatform { OwnsConsole = true, ConsoleInputRedirected = false };

        var result = new ServiceInstallWorkflow(platform).RunInteractive(() => platform.Calls.Add("action"));

        Assert.Equal(0, result);
        Assert.Contains("action", platform.Calls);
        Assert.Contains("wait-key", platform.Calls);
    }

    [Fact]
    public void InteractiveCommandReportsActionExceptions()
    {
        var platform = new FakePlatform();

        var result = new ServiceInstallWorkflow(platform).RunInteractive(
            () => throw new InvalidOperationException("setup failed"));

        Assert.Equal(1, result);
        Assert.Contains(platform.Errors, message => message.Contains("setup failed"));
    }

    [Fact]
    public void InstallStopsWhenExecutablePathIsUnavailable()
    {
        var platform = new FakePlatform { ProcessPath = null };

        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceInstallWorkflow(platform).Install());

        Assert.Contains("Could not determine", exception.Message);
        Assert.Empty(platform.Calls);
    }

    [Fact]
    public void InstallStopsWhenConflictingApplicationIsRunning()
    {
        var platform = new FakePlatform { IUnityRunning = true };

        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceInstallWorkflow(platform).Install());

        Assert.Contains("iUnity is running", exception.Message);
        Assert.Contains("is-unity-running", platform.Calls);
        Assert.DoesNotContain("protect", platform.Calls);
    }

    [Fact]
    public void InstallProtectsPathBeforePromptingOrChangingService()
    {
        var platform = new FakePlatform { ProtectException = new InvalidOperationException("unsafe folder") };

        Assert.Throws<InvalidOperationException>(() => new ServiceInstallWorkflow(platform).Install());

        Assert.Contains("protect", platform.Calls);
        Assert.DoesNotContain("driver-problem", platform.Calls);
        Assert.DoesNotContain("create-service", platform.Calls);
    }

    [Fact]
    public void InstallCanCreateNewServiceAndInstallMissingDriver()
    {
        var platform = new FakePlatform
        {
            PawnIoProblems = ["PawnIO driver is not installed.", null],
            Answers = ["y"]
        };

        new ServiceInstallWorkflow(platform).Install();

        Assert.Equal("\"C:\\Program Files\\FluxProDisplay.exe\"", platform.ConfiguredPath);
        Assert.Contains("install-driver", platform.Calls);
        Assert.Contains("create-service", platform.Calls);
        Assert.DoesNotContain("configure-service", platform.Calls);
        Assert.True(platform.Calls.IndexOf("protect") < platform.Calls.IndexOf("install-driver"));
        Assert.True(platform.Calls.IndexOf("remove-task") < platform.Calls.IndexOf("create-service"));
        Assert.Contains(platform.Output, line => line.Contains("installed and running"));
    }

    [Fact]
    public void InstallUpdatesExistingServiceWithoutRecreatingIt()
    {
        var platform = new FakePlatform { ServiceExists = true };

        new ServiceInstallWorkflow(platform).Install();

        Assert.Contains("stop-service", platform.Calls);
        Assert.Contains("configure-service", platform.Calls);
        Assert.DoesNotContain("create-service", platform.Calls);
        Assert.Contains("set-description", platform.Calls);
        Assert.Contains("set-recovery", platform.Calls);
        Assert.Contains("start-service", platform.Calls);
    }

    [Theory]
    [InlineData("n")]
    [InlineData("no")]
    public void InstallRefusesWhenDriverPromptIsDeclined(string answer)
    {
        var platform = new FakePlatform
        {
            PawnIoProblems = ["PawnIO driver is outdated."],
            Answers = [answer]
        };

        Assert.Throws<InvalidOperationException>(() => new ServiceInstallWorkflow(platform).Install());

        Assert.Contains(platform.Output, line => line.Contains("outdated"));
        Assert.DoesNotContain("install-driver", platform.Calls);
    }

    [Fact]
    public void InstallFailsIfDriverSetupDoesNotResolveProblem()
    {
        var platform = new FakePlatform
        {
            PawnIoProblems = ["PawnIO driver is not installed.", "PawnIO driver is outdated."],
            Answers = [""]
        };

        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceInstallWorkflow(platform).Install());

        Assert.Contains("did not complete", exception.Message);
    }

    [Fact]
    public void UninstallRemovesExistingService()
    {
        var platform = new FakePlatform { ServiceExists = true };

        new ServiceInstallWorkflow(platform).Uninstall();

        Assert.Contains("remove-task", platform.Calls);
        Assert.Contains("stop-service", platform.Calls);
        Assert.Contains("delete-service", platform.Calls);
        Assert.Contains(platform.Output, line => line.Contains("has been removed"));
    }

    [Fact]
    public void UninstallWithoutInstalledServiceOnlyReportsStatus()
    {
        var platform = new FakePlatform();

        new ServiceInstallWorkflow(platform).Uninstall();

        Assert.Contains("remove-task", platform.Calls);
        Assert.DoesNotContain("stop-service", platform.Calls);
        Assert.DoesNotContain("delete-service", platform.Calls);
        Assert.Contains(platform.Output, line => line.Contains("is not installed"));
    }

    private sealed class FakePlatform : IServiceInstallPlatform
    {
        private int _problemIndex;
        private int _answerIndex;
        private bool _iUnityRunning;
        public string? ProcessPath { get; set; } = @"C:\Program Files\FluxProDisplay.exe";
        public bool IsAdministrator { get; set; } = true;
        public bool OwnsConsole { get; set; }
        public bool ConsoleInputRedirected { get; set; }
        public bool IUnityRunning
        {
            get
            {
                Calls.Add("is-unity-running");
                return _iUnityRunning;
            }
            set => _iUnityRunning = value;
        }
        public string?[] PawnIoProblems { get; set; } = [null];
        public string? PawnIoProblem
        {
            get
            {
                Calls.Add("driver-problem");
                return PawnIoProblems[Math.Min(_problemIndex++, PawnIoProblems.Length - 1)];
            }
        }
        public bool ServiceExists { get; set; }
        public string?[] Answers { get; set; } = [];
        public Exception? ProtectException { get; set; }
        public string? ConfiguredPath { get; private set; }
        public List<string> Calls { get; } = [];
        public List<string> Output { get; } = [];
        public List<string> Errors { get; } = [];

        public string? ReadLine()
        {
            return _answerIndex < Answers.Length ? Answers[_answerIndex++] : null;
        }

        public void Write(string text) => Output.Add(text);
        public void WriteLine(string text) => Output.Add(text);
        public void WriteError(string text) => Errors.Add(text);
        public void WaitForKey() => Calls.Add("wait-key");

        public void EnsureProtected(string path)
        {
            Calls.Add("protect");
            if (ProtectException != null) throw ProtectException;
        }

        public void InstallPawnIoDriver() => Calls.Add("install-driver");
        public void RemoveLegacyStartupTask() => Calls.Add("remove-task");
        public void StopService() => Calls.Add("stop-service");
        public void ConfigureExistingService(string binPath)
        {
            ConfiguredPath = binPath;
            Calls.Add("configure-service");
        }
        public void CreateService(string binPath)
        {
            ConfiguredPath = binPath;
            Calls.Add("create-service");
        }
        public void SetDescription() => Calls.Add("set-description");
        public void SetRecoveryActions() => Calls.Add("set-recovery");
        public void StartService() => Calls.Add("start-service");
        public void DeleteService() => Calls.Add("delete-service");
    }
}
