using FluxProDisplay.DTOs.AppSettings;
using Xunit;

namespace FluxProDisplay.Tests;

public class AppSettingsTests
{
    [Theory]
    [InlineData("2022", 0x2022)]
    [InlineData("0x2022", 0x2022)]
    [InlineData("0X2022", 0x2022)]
    [InlineData("", 0)]
    public void HexIdsAreParsed(string value, int expected)
    {
        var settings = new AppSettings
        {
            VendorId = value
        };

        Assert.Equal(expected, settings.VendorIdInt);
    }

    [Theory]
    [InlineData("2022")]
    [InlineData("0x2022")]
    public void ProductIdIsParsed(string value)
    {
        var settings = new AppSettings { ProductId = value };

        Assert.Equal(0x2022, settings.ProductIdInt);
    }

    [Fact]
    public void InvalidHexIdsThrow()
    {
        var settings = new AppSettings { VendorId = "not-hex" };

        Assert.Throws<FormatException>(() => settings.VendorIdInt);
    }
}
