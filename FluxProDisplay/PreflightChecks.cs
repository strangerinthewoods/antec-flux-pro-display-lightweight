using System.Diagnostics;
using Microsoft.Win32;

namespace FluxProDisplay;

public static class PreflightChecks
{
    // minimum version needed for pawnIO so it runs fine.
    private const string PawnIoUninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
    private static readonly RegistryView[] PawnIoRegistryViews = [RegistryView.Default, RegistryView.Registry64];

    /// <summary>
    /// check if IUnity is running on the user's system.
    /// </summary>
    public static bool IsIUnityRunning()
    {
        return PreflightPolicy.IsIUnityRunning(
            Process.GetProcessesByName("iunity").Length > 0,
            Process.GetProcessesByName("AntecHardwareMonitorWindowsService").Length > 0);
    }

    /// <summary>
    ///  checks for the PawnIO driver. Returns null when it is installed and recent enough.
    /// </summary>
    public static string? GetPawnIoProblem()
    {
        var version = GetPawnIoVersion();
        return PreflightPolicy.GetPawnIoProblem(version);
    }

    /// <summary>
    /// reads the installed PawnIO version from the registry on every call.
    /// LibreHardwareMonitor's PawnIo.Version is cached at first use, so it is stale right after setup runs.
    /// </summary>
    private static Version? GetPawnIoVersion()
    {
        foreach (var view in PawnIoRegistryViews)
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = baseKey.OpenSubKey(PawnIoUninstallKey);
            if (Version.TryParse(key?.GetValue("DisplayVersion") as string, out var version)) return version;
        }

        return null;
    }

    /// <summary>
    /// installs the PawnIO driver.
    /// </summary>
    /// <exception cref="Exception"></exception>
    public static void InstallPawnIoDriver()
    {
        PawnIoDriverInstaller.Install();
    }
}
