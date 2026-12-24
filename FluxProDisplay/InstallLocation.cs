using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace FluxProDisplay;

/// <summary>
/// the service runs as LocalSystem, so anyone who can replace its files gets full control of the machine.
/// This checks that only Administrators, SYSTEM and TrustedInstaller can change them.
/// </summary>
internal static partial class InstallLocation
{
    private const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    private const FileSystemRights GenericAll = (FileSystemRights)0x10000000;
    private const FileSystemRights GenericWrite = (FileSystemRights)0x40000000;

    // enough to rename, delete or take over an item
    private const FileSystemRights ReplaceRights =
        FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
        FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | GenericAll | GenericWrite;

    // enough to change a file's content or add files to a folder
    private const FileSystemRights WriteRights =
        ReplaceRights | FileSystemRights.WriteData | FileSystemRights.AppendData;

    private const int TokenElevationTypeClass = 18;
    private const int TokenElevationTypeDefault = 1;

    /// <summary>
    /// throws when the folder of the executable, anything in it, or a parent folder
    /// can be changed by an account that is not an administrator.
    /// </summary>
    public static void EnsureProtected(string exePath)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(exePath))!);
        var trusted = GetTrustedAccounts();

        var problem = ItemsToCheck(directory)
            .Select(check => FindUntrustedAccess(check.Item, check.Rights, trusted))
            .FirstOrDefault(found => found != null);
        if (problem == null) return;

        throw new InvalidOperationException(
            problem + Environment.NewLine +
            "The service runs with SYSTEM privileges, so only Administrators and SYSTEM may be able to change its files." +
            Environment.NewLine +
            "Copy the folder into " + Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) +
            " (copy, not move, so it gets that folder's permissions) and run install again.");
    }

    private static IEnumerable<(FileSystemInfo Item, FileSystemRights Rights)> ItemsToCheck(DirectoryInfo directory)
    {
        yield return (directory, WriteRights);

        // a parent folder that can be renamed or emptied lets the whole folder be swapped
        for (var parent = directory.Parent; parent != null; parent = parent.Parent)
        {
            yield return (parent, ReplaceRights);
        }

        var everything = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.None,
            IgnoreInaccessible = false
        };
        foreach (var entry in directory.EnumerateFileSystemInfos("*", everything))
        {
            yield return (entry, WriteRights);
        }
    }

    private static HashSet<SecurityIdentifier> GetTrustedAccounts()
    {
        var trusted = new HashSet<SecurityIdentifier>
        {
            new(WellKnownSidType.BuiltinAdministratorsSid, null),
            new(WellKnownSidType.LocalSystemSid, null),
            new(TrustedInstallerSid)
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
    private static string? FindUntrustedAccess(FileSystemInfo item, FileSystemRights rights,
        HashSet<SecurityIdentifier> trusted)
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

        var denyMasks = new Dictionary<SecurityIdentifier, FileSystemRights>();
        foreach (var entry in descriptor.DiscretionaryAcl)
        {
            if (entry is not QualifiedAce
                {
                    AceQualifier: AceQualifier.AccessDenied
                } deny ||
                deny.AceFlags.HasFlag(AceFlags.InheritOnly))
            {
                continue;
            }

            denyMasks.TryGetValue(deny.SecurityIdentifier, out var denied);
            denyMasks[deny.SecurityIdentifier] = denied | ExpandModificationRights((FileSystemRights)deny.AccessMask, rights);
        }

        foreach (var entry in descriptor.DiscretionaryAcl)
        {
            if (entry is not QualifiedAce { AceQualifier: AceQualifier.AccessAllowed } ace) continue;
            // inherit-only entries apply to children, which are checked on their own
            if (ace.AceFlags.HasFlag(AceFlags.InheritOnly)) continue;
            if (trusted.Contains(ace.SecurityIdentifier)) continue;

            var allowed = ExpandModificationRights((FileSystemRights)ace.AccessMask, rights) & rights;
            denyMasks.TryGetValue(ace.SecurityIdentifier, out var denied);
            allowed &= ~denied;
            if (allowed == 0) continue;

            return item.FullName + " can be modified by " + AccountName(ace.SecurityIdentifier) + ".";
        }

        return null;
    }

    private static FileSystemRights ExpandModificationRights(FileSystemRights mask, FileSystemRights modificationRights)
    {
        var expanded = mask & modificationRights;
        if ((mask & GenericAll) != 0)
            expanded |= modificationRights;
        if ((mask & GenericWrite) != 0)
        {
            expanded |= FileSystemRights.WriteData |
                        FileSystemRights.AppendData |
                        FileSystemRights.WriteAttributes |
                        FileSystemRights.WriteExtendedAttributes;
        }
        return expanded;
    }

    internal static FileSystemRights GetEffectiveAllowedMask(
        FileSystemRights allowedMask,
        FileSystemRights requestedRights,
        FileSystemRights deniedMask)
    {
        allowedMask &= requestedRights;
        if (allowedMask == 0) return 0;
        return allowedMask & ~deniedMask;
    }

    private static string AccountName(SecurityIdentifier sid)
    {
        try
        {
            return sid.Translate(typeof(NTAccount)).Value;
        }
        catch (SystemException)
        {
            // a deleted account, or a domain that cannot be reached, has no name to show
            return sid.Value;
        }
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(IntPtr token, int informationClass, out int information,
        int informationLength, out int returnLength);
}
