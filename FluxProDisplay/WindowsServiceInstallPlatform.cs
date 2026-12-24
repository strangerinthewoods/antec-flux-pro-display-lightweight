using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;

namespace FluxProDisplay;

internal sealed partial class WindowsServiceInstallPlatform : IServiceInstallPlatform
{
    private const string LegacyStartupTaskName = "FluxProDisplayElevatedTask";
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);
    private static readonly uint[] ConsoleProcessList = new uint[2];

    public string? ProcessPath => Environment.ProcessPath;
    public bool IsAdministrator
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public bool OwnsConsole
    {
        get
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
    }

    public bool ConsoleInputRedirected => Console.IsInputRedirected;
    public bool IUnityRunning => PreflightChecks.IsIUnityRunning();
    public string? PawnIoProblem => PreflightChecks.GetPawnIoProblem();
    public bool ServiceExists => ServiceController.GetServices().Any(service =>
        string.Equals(service.ServiceName, ServiceInstaller.ServiceName, StringComparison.OrdinalIgnoreCase));

    public string? ReadLine() => Console.ReadLine();
    public void Write(string text) => Console.Write(text);
    public void WriteLine(string text) => Console.WriteLine(text);
    public void WriteError(string text) => Console.Error.WriteLine(text);
    public void WaitForKey() => Console.ReadKey(intercept: true);
    public void EnsureProtected(string path) => InstallLocation.EnsureProtected(path);
    public void InstallPawnIoDriver() => PreflightChecks.InstallPawnIoDriver();

    public void RemoveLegacyStartupTask()
    {
        Run("schtasks.exe", ["/Delete", "/TN", LegacyStartupTaskName, "/F"]);
    }

    public void StopService()
    {
        using var service = new ServiceController(ServiceInstaller.ServiceName);
        if (service.Status == ServiceControllerStatus.Stopped) return;

        if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, ServiceTimeout);
    }

    public void ConfigureExistingService(string binPath)
    {
        Sc("config", ServiceInstaller.ServiceName, "binPath=", binPath, "start=", "auto", "obj=", "LocalSystem",
            "DisplayName=", AppMetadata.Name);
    }

    public void CreateService(string binPath)
    {
        Sc("create", ServiceInstaller.ServiceName, "binPath=", binPath, "start=", "auto", "obj=", "LocalSystem",
            "DisplayName=", AppMetadata.Name);
    }

    public void SetDescription()
    {
        Sc("description", ServiceInstaller.ServiceName,
            "Shows CPU and GPU temperature on the Antec Flux Pro display.");
    }

    public void SetRecoveryActions()
    {
        Sc("failure", ServiceInstaller.ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/5000/restart/60000");
        Sc("failureflag", ServiceInstaller.ServiceName, "1");
    }

    public void StartService()
    {
        using var service = new ServiceController(ServiceInstaller.ServiceName);
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, ServiceTimeout);
    }

    public void DeleteService() => Sc("delete", ServiceInstaller.ServiceName);

    private static void Sc(params string[] arguments)
    {
        var (exitCode, output) = Run("sc.exe", arguments);
        if (exitCode != 0)
            throw new Win32Exception(exitCode, "sc.exe " + arguments[0] + " failed: " + output.Trim());
    }

    private static (int ExitCode, string Output) Run(string systemTool, string[] arguments)
    {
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

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint GetConsoleProcessList([In, Out, MarshalAs(UnmanagedType.LPArray)] uint[] processList,
        uint processCount);
}
