using System.Security.AccessControl;

namespace FluxProDisplay;

internal enum AclAccessIssueKind
{
    MissingAcl,
    UntrustedOwner,
    UntrustedWriteAccess
}

internal sealed record AclAccessEntry(AceQualifier Qualifier, AceFlags Flags, int AccessMask, string Sid);

internal sealed record AclDescriptor(bool HasDiscretionaryAcl, string? OwnerSid, IReadOnlyList<AclAccessEntry> Entries);

internal sealed record AclAccessIssue(AclAccessIssueKind Kind, string? Sid);

internal static class AclAccessEvaluator
{
    private const FileSystemRights GenericAll = (FileSystemRights)0x10000000;
    private const FileSystemRights GenericWrite = (FileSystemRights)0x40000000;

    internal static AclAccessIssue? FindIssue(
        AclDescriptor descriptor,
        FileSystemRights requestedRights,
        HashSet<string> trustedSids)
    {
        if (!descriptor.HasDiscretionaryAcl)
            return new AclAccessIssue(AclAccessIssueKind.MissingAcl, null);

        if (descriptor.OwnerSid != null && !trustedSids.Contains(descriptor.OwnerSid))
            return new AclAccessIssue(AclAccessIssueKind.UntrustedOwner, descriptor.OwnerSid);

        var deniedMasks = new Dictionary<string, FileSystemRights>(StringComparer.Ordinal);
        foreach (var entry in descriptor.Entries)
        {
            if (entry.Flags.HasFlag(AceFlags.InheritOnly) ||
                trustedSids.Contains(entry.Sid) ||
                entry.Qualifier is not (AceQualifier.AccessDenied or AceQualifier.AccessAllowed))
                continue;

            var rights = ExpandModificationRights((FileSystemRights)entry.AccessMask, requestedRights) &
                         requestedRights;
            if (entry.Qualifier == AceQualifier.AccessDenied)
            {
                deniedMasks.TryGetValue(entry.Sid, out var denied);
                deniedMasks[entry.Sid] = denied | rights;
                continue;
            }

            deniedMasks.TryGetValue(entry.Sid, out var deniedRights);
            if ((rights & ~deniedRights) != 0)
                return new AclAccessIssue(AclAccessIssueKind.UntrustedWriteAccess, entry.Sid);
        }

        return null;
    }

    private static FileSystemRights ExpandModificationRights(
        FileSystemRights mask,
        FileSystemRights modificationRights)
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
}
