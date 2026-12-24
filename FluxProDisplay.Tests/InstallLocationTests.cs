using System.Security.AccessControl;
using Xunit;

namespace FluxProDisplay.Tests;

public class InstallLocationTests
{
    [Fact]
    public void FullAllowWithFullDenyIsBlocked()
    {
        var effective = InstallLocation.GetEffectiveAllowedMask(
            FileSystemRights.Write,
            FileSystemRights.Write,
            FileSystemRights.Write);

        Assert.Equal((FileSystemRights)0, effective);
    }

    [Fact]
    public void FullAllowWithPartialDenyRetainsOtherRights()
    {
        var effective = InstallLocation.GetEffectiveAllowedMask(
            FileSystemRights.Write,
            FileSystemRights.Write,
            FileSystemRights.WriteData);

        Assert.NotEqual((FileSystemRights)0, effective);
    }

    [Fact]
    public void DenyOutsideRequestedRightsDoesNotBlockAllow()
    {
        var effective = InstallLocation.GetEffectiveAllowedMask(
            FileSystemRights.FullControl,
            FileSystemRights.Write,
            FileSystemRights.Read);

        Assert.NotEqual((FileSystemRights)0, effective);
    }

    [Fact]
    public void AllowOutsideRequestedRightsIsIgnored()
    {
        var effective = InstallLocation.GetEffectiveAllowedMask(
            FileSystemRights.Read,
            FileSystemRights.Write,
            (FileSystemRights)0);

        Assert.Equal((FileSystemRights)0, effective);
    }
}
