using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;

namespace FluxProDisplay;

/// <summary>
/// registers and removes the Windows service. Driver prompts happen here because
/// a service has no desktop to show them on.
/// </summary>
internal static partial class ServiceInstaller
{
    public const string ServiceName = "FluxProDisplay";

    // scheduled task the old tray app registered for "Start with Windows"
    private const string LegacyStartupTaskName = "FluxProDisplayElevatedTask";

    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);
    private static readonly uint[] ConsoleProcessList = new uint[2];

    public static int RunInteractive(Action action)
    {
        var exitCode = 0;
        try
        {
            if (!IsAdministrator())
                throw new InvalidOperationException("Administrator privileges are required.");

            action();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            exitCode = 1;
        }

        // elevation through UAC opens a console of its own that would close before it can be read
        if (OwnsConsole() && !Console.IsInputRedirected)
        {
            Console.WriteLine("Press any key to close this window.");
            Console.ReadKey(intercept: true);
        }

        return exitCode;
    }

    public static void Install()
    {
        var exePath = Environment.ProcessPath
                      ?? throw new InvalidOperationException("Could not determine the path of FluxProDisplay.exe.");

        if (PreflightChecks.IsIUnityRunning())
            throw new InvalidOperationException(
                "iUnity is running, please end the iUnity program and its related processes from task manager and try again.");

        // checked before the driver prompt so a refused install changes nothing
        InstallLocation.EnsureProtected(exePath);
        EnsurePawnIoDriver();
        RemoveLegacyStartupTask();

        // quoted so a path with spaces cannot be resolved to a different executable
        var binPath = "\"" + exePath + "\"";

        if (ServiceExists())
        {
            StopService();
            Sc("config", ServiceName, "binPath=", binPath, "start=", "auto", "obj=", "LocalSystem",
                "DisplayName=", AppMetadata.Name);
        }
        else
        {
            Sc("create", ServiceName, "binPath=", binPath, "start=", "auto", "obj=", "LocalSystem",
                "DisplayName=", AppMetadata.Name);
        }

        Sc("description", ServiceName,
            "Shows CPU and GPU temperature on the Antec Flux Pro display.");
        Sc("failure", ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/60000");
        Sc("failureflag", ServiceName, "1");

        using (var service = new ServiceController(ServiceName))
        {
            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, ServiceTimeout);
        }

        Console.WriteLine(AppMetadata.Name + " is installed and running. It starts automatically with Windows.");
    }

    public static void Uninstall()
    {
        RemoveLegacyStartupTask();

        if (!ServiceExists())
        {
            Console.WriteLine(AppMetadata.Name + " is not installed.");
            return;
        }

        StopService();
        Sc("delete", ServiceName);
        Console.WriteLine(AppMetadata.Name + " has been removed.");
    }

    private static void EnsurePawnIoDriver()
    {
        var problem = PreflightChecks.GetPawnIoProblem();
        if (problem == null) return;

        var question = problem.StartsWith("PawnIO driver is outdated", StringComparison.Ordinal)
            ? "PawnIO driver is outdated, do you want to update it? [Y/n] "
            : "PawnIO driver is not installed, do you want to install it? [Y/n] ";
        Console.Write(question);

        var answer = Console.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(answer) && !answer.StartsWith("y", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The PawnIO driver is required.");

        PreflightChecks.InstallPawnIoDriver();

        problem = PreflightChecks.GetPawnIoProblem();
        if (problem != null)
            throw new InvalidOperationException(problem + " The PawnIO setup did not complete.");
    }

    private static void RemoveLegacyStartupTask()
    {
        // fails when the task does not exist, which is the normal case
        Run("schtasks.exe", ["/Delete", "/TN", LegacyStartupTaskName, "/F"]);
    }

    private static bool ServiceExists()
    {
        return ServiceController.GetServices().Any(s =>
            string.Equals(s.ServiceName, ServiceName, StringComparison.OrdinalIgnoreCase));
    }

    private static void StopService()
    {
        using var service = new ServiceController(ServiceName);
        if (service.Status == ServiceControllerStatus.Stopped) return;

        if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, ServiceTimeout);
    }

    private static void Sc(params string[] arguments)
    {
        var (exitCode, output) = Run("sc.exe", arguments);
        if (exitCode != 0)
            throw new Win32Exception(exitCode, "sc.exe " + arguments[0] + " failed: " + output.Trim());
    }

    private static (int ExitCode, string Output) Run(string systemTool, string[] arguments)
    {
        // full path so a same-named file elsewhere on PATH is never picked up
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, systemTool))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException("Could not start " + systemTool + ".");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool OwnsConsole()
    {
        try
        {
            return GetConsoleProcessList(ConsoleProcessList, 2) == 1;
        }
        catch
        {
            return false;
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint GetConsoleProcessList([In, Out, MarshalAs(UnmanagedType.LPArray)] uint[] processList,
        uint processCount);
}
