using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace FluxProDisplay;

internal static class PawnIoDriverInstaller
{
    private static readonly SecurityIdentifier[] TrustedSids =
    [
        new(WellKnownSidType.BuiltinAdministratorsSid, null),
        new(WellKnownSidType.LocalSystemSid, null)
    ];

    internal static void Install()
    {
        var directory = new DirectoryInfo(Path.Combine(Path.GetTempPath(), "FluxProDisplay-" + Guid.NewGuid().ToString("N")));
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in TrustedSids)
        {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }
        directory.Create(security);

        var destination = Path.Combine(directory.FullName, "PawnIO_setup.exe");

        try
        {
            using (var resourceStream = typeof(PawnIoDriverInstaller).Assembly
                       .GetManifestResourceStream("FluxProDisplay.Assets.PawnIO_setup.exe"))
            {
                if (resourceStream == null)
                    throw new InvalidOperationException("Embedded installer not found.");

                using (var fileStream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    resourceStream.CopyTo(fileStream);
                }
            }

            RunSetup(destination, "-uninstall -silent");
            RunSetup(destination, "-install");
        }
        finally
        {
            try
            {
                directory.Delete(recursive: true);
            }
            catch (IOException)
            {
                // A failed driver installer may keep a handle to the extracted executable.
            }
            catch (UnauthorizedAccessException)
            {
                // A failed driver installer may keep a handle to the extracted executable.
            }
        }
    }

    private static void RunSetup(string executable, string arguments)
    {
        var process = Process.Start(new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = true
        });
        process?.WaitForExit();
    }
}
