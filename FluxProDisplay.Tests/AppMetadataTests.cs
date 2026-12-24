using Xunit;

namespace FluxProDisplay.Tests;

public class AppMetadataTests
{
    [Fact]
    public void NameIsNotEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppMetadata.Name));
    }

    [Fact]
    public void VersionIsNotEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppMetadata.Version));
    }
}
