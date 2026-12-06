using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;

namespace FluxProDisplay;

/// <summary>
/// registers and removes the Windows service. Driver prompts happen here because
/// a service has no desktop to show them on.
/// </summary>
internal static class ServiceInstaller
{
    public const string ServiceName = "FluxProDisplay";

    // scheduled task the old tray app registered for "Start with Windows"
    private const string LegacyStartupTaskName = "FluxProDisplayElevatedTask";

    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);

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
        EnsureLocationIsProtected(exePath);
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

    /// <summary>
    /// the service runs as LocalSystem, so anyone who can replace its files gets full control of the machine.
    /// Refuses to install unless only Administrators, SYSTEM and TrustedInstaller can change them.
    /// </summary>
    private static void EnsureLocationIsProtected(string exePath)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(exePath))!);
        var trusted = GetTrustedAccounts();

        var problem = FindUntrustedAccess(directory, ReplaceRights | AddRights, trusted);

        // a parent folder that can be renamed or emptied lets the whole folder be swapped
        for (var parent = directory.Parent; problem == null && parent != null; parent = parent.Parent)
        {
            problem = FindUntrustedAccess(parent, ReplaceRights, trusted);
        }

        if (problem == null)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.None,
                IgnoreInaccessible = false
            };
            foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
            {
                problem = FindUntrustedAccess(entry, ReplaceRights | AddRights, trusted);
                if (problem != null) break;
            }
        }

        if (problem == null) return;

        throw new InvalidOperationException(
            problem + Environment.NewLine +
            "The service runs with SYSTEM privileges, so only Administrators and SYSTEM may be able to change its files." +
            Environment.NewLine +
            "Copy the folder into " + Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) +
            " (copy, not move, so it gets that folder's permissions) and run install again.");
    }

    // WRITE_DAC, WRITE_OWNER, DELETE, FILE_DELETE_CHILD, GENERIC_ALL, GENERIC_WRITE
    private const int ReplaceRights = 0x00040000 | 0x00080000 | 0x00010000 | 0x00000040 | 0x10000000 | 0x40000000;

    // FILE_WRITE_DATA / FILE_ADD_FILE, FILE_APPEND_DATA / FILE_ADD_SUBDIRECTORY
    private const int AddRights = 0x00000002 | 0x00000004;

    private const int TokenElevationTypeClass = 18;
    private const int TokenElevationTypeDefault = 1;

    private static List<SecurityIdentifier> GetTrustedAccounts()
    {
        var trusted = new List<SecurityIdentifier>
        {
            new(WellKnownSidType.BuiltinAdministratorsSid, null),
            new(WellKnownSidType.LocalSystemSid, null),
            // TrustedInstaller service account
            new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464")
        };

        // an administrator without a UAC split token (built-in Administrator, UAC turned off) has
        // full rights in every process, so files that account can change are no extra exposure.
        // With UAC the same account also runs unelevated programs, so it is not trusted.
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User != null &&
            GetTokenInformation(identity.Token, TokenElevationTypeClass, out var elevationType, sizeof(int), out _) &&
            elevationType == TokenElevationTypeDefault)
        {
            trusted.Add(identity.User);
        }

        return trusted;
    }

    /// <summary>
    /// returns a description of the first account outside the trusted ones that owns the item
    /// or is allowed any of the given rights on it, or null when there is none.
    /// </summary>
    private static string? FindUntrustedAccess(FileSystemInfo item, int rights, List<SecurityIdentifier> trusted)
    {
        const AccessControlSections sections = AccessControlSections.Owner | AccessControlSections.Access;
        FileSystemSecurity security = item is DirectoryInfo directory
            ? directory.GetAccessControl(sections)
            : ((FileInfo)item).GetAccessControl(sections);
        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);

        if (descriptor.DiscretionaryAcl == null)
            return item.FullName + " has no access control list, so everyone can modify it.";

        if (descriptor.Owner != null && !trusted.Contains(descriptor.Owner))
            return item.FullName + " is owned by " + AccountName(descriptor.Owner) + ", who can change its permissions.";

        foreach (var entry in descriptor.DiscretionaryAcl)
        {
            if (entry is not QualifiedAce { AceQualifier: AceQualifier.AccessAllowed } ace) continue;
            // inherit-only entries apply to children, which are checked on their own
            if ((ace.AceFlags & AceFlags.InheritOnly) != 0) continue;
            if ((ace.AccessMask & rights) == 0) continue;
            if (trusted.Contains(ace.SecurityIdentifier)) continue;

            return item.FullName + " can be modified by " + AccountName(ace.SecurityIdentifier) + ".";
        }

        return null;
    }

    private static string AccountName(SecurityIdentifier sid)
    {
        try
        {
            return sid.Translate(typeof(NTAccount)).Value;
        }
        catch (Exception)
        {
            return sid.Value;
        }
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
            return GetConsoleProcessList(new uint[2], 2) == 1;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetConsoleProcessList(uint[] processList, uint processCount);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(IntPtr token, int informationClass, out int information,
        int informationLength, out int returnLength);
}
