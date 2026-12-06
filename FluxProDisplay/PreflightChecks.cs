using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using LibreHardwareMonitor.PawnIo;

namespace FluxProDisplay;

public static class PreflightChecks
{
    // minimum version needed for pawnIO so it runs fine.
    private const string PawnIoLatestVersion = "2.1.0.0";

    /// <summary>
    /// check if IUnity is running on the user's system.
    /// </summary>
    public static bool IsIUnityRunning()
    {
        return Process.GetProcessesByName("iunity").Length > 0 ||
               Process.GetProcessesByName("AntecHardwareMonitorWindowsService").Length > 0;
    }

    /// <summary>
    ///  checks for the PawnIO driver. Returns null when it is installed and recent enough.
    /// </summary>
    public static string? GetPawnIoProblem()
    {
        if (!PawnIo.IsInstalled) return "PawnIO driver is not installed.";
        if (PawnIo.Version < new Version(PawnIoLatestVersion)) return "PawnIO driver is outdated.";
        return null;
    }

    /// <summary>
    /// installs the PawnIO driver.
    /// </summary>
    /// <exception cref="Exception"></exception>
    public static void InstallPawnIoDriver()
    {
        // the installer runs elevated, so it is extracted to a new directory only
        // administrators and SYSTEM can write to; nothing can swap it or plant a DLL beside it
        var directory = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "FluxProDisplay-" + Guid.NewGuid().ToString("N")));
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid, null),
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }
        directory.Create(security);

        var destination = Path.Combine(directory.FullName, "PawnIO_setup.exe");

        try
        {
            using (var resourceStream = typeof(PreflightChecks).Assembly
                       .GetManifestResourceStream("FluxProDisplay.Assets.PawnIO_setup.exe"))
            {
                if (resourceStream == null)
                    throw new Exception("Embedded installer not found");

                using (var fileStream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    resourceStream.CopyTo(fileStream);
                }
            }

            // run uninstaller, always uninstall if an install is needed.
            var uninstallProcess = Process.Start(new ProcessStartInfo
            {
                FileName = destination,
                Arguments = "-uninstall -silent",
                UseShellExecute = true
            });

            uninstallProcess?.WaitForExit();

            // run installer
            var installProcess = Process.Start(new ProcessStartInfo
            {
                FileName = destination,
                Arguments = "-install",
                UseShellExecute = true
            });

            installProcess?.WaitForExit();
        }
        finally
        {
            try
            {
                directory.Delete(recursive: true);
            }
            catch
            {
                // leftover installer copy is harmless
            }
        }
    }
}
