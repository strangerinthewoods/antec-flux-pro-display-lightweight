namespace FluxProDisplay;

internal interface IServiceInstallPlatform
{
    string? ProcessPath { get; }
    bool IsAdministrator { get; }
    bool OwnsConsole { get; }
    bool ConsoleInputRedirected { get; }
    bool IUnityRunning { get; }
    string? PawnIoProblem { get; }
    bool ServiceExists { get; }
    string? ReadLine();
    void Write(string text);
    void WriteLine(string text);
    void WriteError(string text);
    void WaitForKey();
    void EnsureProtected(string path);
    void InstallPawnIoDriver();
    void RemoveLegacyStartupTask();
    void StopService();
    void ConfigureExistingService(string binPath);
    void CreateService(string binPath);
    void SetDescription();
    void SetRecoveryActions();
    void StartService();
    void DeleteService();
}

internal sealed class ServiceInstallWorkflow(IServiceInstallPlatform platform)
{
    internal int RunInteractive(Action action)
    {
        var exitCode = 0;
        try
        {
            if (!platform.IsAdministrator)
                throw new InvalidOperationException("Administrator privileges are required.");

            action();
        }
        catch (Exception ex)
        {
            platform.WriteError("Error: " + ex.Message);
            exitCode = 1;
        }

        if (platform.OwnsConsole && !platform.ConsoleInputRedirected)
        {
            platform.WriteLine("Press any key to close this window.");
            platform.WaitForKey();
        }

        return exitCode;
    }

    internal void Install()
    {
        var exePath = platform.ProcessPath
                      ?? throw new InvalidOperationException("Could not determine the path of FluxProDisplay.exe.");

        if (platform.IUnityRunning)
            throw new InvalidOperationException(
                "iUnity is running, please end the iUnity program and its related processes from task manager and try again.");

        platform.EnsureProtected(exePath);
        EnsurePawnIoDriver();
        platform.RemoveLegacyStartupTask();

        var binPath = ServiceRegistrationPolicy.QuoteExecutablePath(exePath);
        if (platform.ServiceExists)
        {
            platform.StopService();
            platform.ConfigureExistingService(binPath);
        }
        else
        {
            platform.CreateService(binPath);
        }

        platform.SetDescription();
        platform.SetRecoveryActions();
        platform.StartService();
        platform.WriteLine(AppMetadata.Name + " is installed and running. It starts automatically with Windows.");
    }

    internal void Uninstall()
    {
        platform.RemoveLegacyStartupTask();
        if (!platform.ServiceExists)
        {
            platform.WriteLine(AppMetadata.Name + " is not installed.");
            return;
        }

        platform.StopService();
        platform.DeleteService();
        platform.WriteLine(AppMetadata.Name + " has been removed.");
    }

    private void EnsurePawnIoDriver()
    {
        var problem = platform.PawnIoProblem;
        if (problem == null) return;

        var question = problem.StartsWith("PawnIO driver is outdated", StringComparison.Ordinal)
            ? "PawnIO driver is outdated, do you want to update it? [Y/n] "
            : "PawnIO driver is not installed, do you want to install it? [Y/n] ";
        platform.Write(question);

        var answer = platform.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(answer) && !answer.StartsWith("y", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The PawnIO driver is required.");

        platform.InstallPawnIoDriver();

        problem = platform.PawnIoProblem;
        if (problem != null)
            throw new InvalidOperationException(problem + " The PawnIO setup did not complete.");
    }
}
