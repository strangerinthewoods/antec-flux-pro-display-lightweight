using System.Security.AccessControl;
using Xunit;

namespace FluxProDisplay.Tests;

public class InstallLocationTests
{
    private const string AdminSid = "S-1-5-32-544";
    private const string UserSid = "S-1-5-21-1-2-3-1001";

    [Fact]
    public void FullAllowWithFullDenyIsBlocked()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessDenied, FileSystemRights.WriteData, UserSid),
            Ace(AceQualifier.AccessAllowed, FileSystemRights.WriteData, UserSid));

        Assert.Null(AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.WriteData, Trusted(AdminSid)));
    }

    [Fact]
    public void AllowBeforeDenyRemainsEffective()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessAllowed, FileSystemRights.WriteData, UserSid),
            Ace(AceQualifier.AccessDenied, FileSystemRights.WriteData, UserSid));

        Assert.Equal(AclAccessIssueKind.UntrustedWriteAccess,
            AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.WriteData, Trusted(AdminSid))?.Kind);
    }

    [Fact]
    public void FullAllowWithPartialDenyRetainsOtherRights()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessDenied, FileSystemRights.WriteData, UserSid),
            Ace(AceQualifier.AccessAllowed, FileSystemRights.Write, UserSid));

        var issue = AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid));

        Assert.Equal(AclAccessIssueKind.UntrustedWriteAccess, issue?.Kind);
        Assert.Equal(UserSid, issue?.Sid);
    }

    [Fact]
    public void DenyForDifferentSidDoesNotOverrideAllow()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessDenied, FileSystemRights.Write, "S-1-5-21-1-2-3-1002"),
            Ace(AceQualifier.AccessAllowed, FileSystemRights.WriteData, UserSid));

        Assert.Equal(AclAccessIssueKind.UntrustedWriteAccess,
            AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid))?.Kind);
    }

    [Fact]
    public void AllowOutsideRequestedRightsIsIgnored()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessAllowed, FileSystemRights.Read, UserSid));

        Assert.Null(AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid)));
    }

    [Fact]
    public void MissingAclIsReported()
    {
        var issue = AclAccessEvaluator.FindIssue(
            new AclDescriptor(false, AdminSid, []),
            FileSystemRights.Write,
            Trusted(AdminSid));

        Assert.Equal(AclAccessIssueKind.MissingAcl, issue?.Kind);
    }

    [Fact]
    public void UntrustedOwnerIsReported()
    {
        var descriptor = Descriptor(UserSid);

        var issue = AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid));

        Assert.Equal(AclAccessIssueKind.UntrustedOwner, issue?.Kind);
        Assert.Equal(UserSid, issue?.Sid);
    }

    [Fact]
    public void TrustedOwnerAndTrustedAllowDoNotReportIssue()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessAllowed, FileSystemRights.FullControl, AdminSid));

        Assert.Null(AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid)));
    }

    [Fact]
    public void InheritOnlyAllowIsIgnored()
    {
        var descriptor = Descriptor(AdminSid,
            new AclAccessEntry(AceQualifier.AccessAllowed, AceFlags.InheritOnly,
                (int)FileSystemRights.Write, UserSid));

        Assert.Null(AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid)));
    }

    [Fact]
    public void GenericAllGrantsAllRequestedRights()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessAllowed, (FileSystemRights)0x10000000, UserSid));

        Assert.Equal(AclAccessIssueKind.UntrustedWriteAccess,
            AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid))?.Kind);
    }

    [Fact]
    public void GenericWriteGrantsWriteDataRights()
    {
        var descriptor = Descriptor(AdminSid,
            Ace(AceQualifier.AccessAllowed, (FileSystemRights)0x40000000, UserSid));

        Assert.Equal(AclAccessIssueKind.UntrustedWriteAccess,
            AclAccessEvaluator.FindIssue(descriptor, FileSystemRights.Write, Trusted(AdminSid))?.Kind);
    }

    [Fact]
    public void EnsureProtectedChecksTemporaryInstallationTreeOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
        var directory = Path.Combine(Path.GetTempPath(), "FluxProDisplay.Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var executable = Path.Combine(directory, "FluxProDisplay.exe");

        try
        {
            File.WriteAllText(executable, "test");
            var exception = Record.Exception(() => InstallLocation.EnsureProtected(executable));

            Assert.True(exception == null || exception is InvalidOperationException,
                "Unexpected error reading the temporary installation ACL: " + exception);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static AclDescriptor Descriptor(string owner, params AclAccessEntry[] entries)
    {
        return new AclDescriptor(true, owner, entries);
    }

    private static AclAccessEntry Ace(AceQualifier qualifier, FileSystemRights rights, string sid)
    {
        return new AclAccessEntry(qualifier, AceFlags.None, (int)rights, sid);
    }

    private static HashSet<string> Trusted(params string[] sids) => new(sids, StringComparer.Ordinal);
}
