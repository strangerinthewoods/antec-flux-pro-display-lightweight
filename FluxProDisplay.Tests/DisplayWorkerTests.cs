using Xunit;
using Microsoft.Extensions.Configuration;
using FluxProDisplay.DTOs.AppSettings;

namespace FluxProDisplay.Tests;

public class DisplayWorkerTests
{
    [Fact]
    public void FillPayloadWritesDigitsAndChecksum()
    {
        var payload = new byte[13];

        DisplayProtocol.FillPayload(payload, 55.4f, 61.8f);

        Assert.Equal(5, payload[6]);
        Assert.Equal(5, payload[7]);
        Assert.Equal(4, payload[8]);
        Assert.Equal(6, payload[9]);
        Assert.Equal(1, payload[10]);
        Assert.Equal(8, payload[11]);
        var checksum = payload.Take(12).Aggregate((byte)0, (sum, value) => (byte)(sum + value));
        Assert.Equal(checksum, payload[12]);
    }

    [Fact]
    public void FillPayloadUsesZeroForMissingTemperatures()
    {
        var payload = new byte[13];

        DisplayProtocol.FillPayload(payload, null, null);

        Assert.All(payload[..12], value => Assert.Equal(0, value));
        Assert.Equal(0, payload[12]);
    }

    [Fact]
    public void FillPayloadHandlesRoundedTenths()
    {
        var payload = new byte[13];

        DisplayProtocol.FillPayload(payload, 9.99f, 100.01f);

        Assert.Equal(1, payload[6]);
        Assert.Equal(0, payload[7]);
        Assert.Equal(0, payload[8]);
        Assert.Equal(10, payload[9]);
        Assert.Equal(0, payload[10]);
        Assert.Equal(0, payload[11]);
    }

    [Fact]
    public void LoadConfigAcceptsValidSettings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppInfo:Debug"] = "true",
                ["AppSettings:PollingInterval"] = "1300",
                ["AppSettings:VendorId"] = "0x2022",
                ["AppSettings:ProductId"] = "0x2022"
            })
            .Build();

        var config = DisplayConfiguration.Load(configuration, out var problem);

        Assert.Null(problem);
        Assert.NotNull(config);
        Assert.True(config!.AppInfo.Debug);
        Assert.Equal(1300, config.AppSettings.PollingInterval);
        Assert.Equal(0x2022, config.AppSettings.VendorIdInt);
    }

    [Fact]
    public void LoadConfigRejectsMissingSections()
    {
        var configuration = new ConfigurationBuilder().Build();

        var config = DisplayConfiguration.Load(configuration, out var problem);

        Assert.Null(config);
        Assert.Contains("missing or malformed", problem);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void LoadConfigRejectsNonPositivePollingInterval(string pollingInterval)
    {
        var configuration = ValidConfiguration(pollingInterval);

        var config = DisplayConfiguration.Load(configuration, out var problem);

        Assert.Null(config);
        Assert.Contains("PollingInterval", problem);
    }

    [Fact]
    public void LoadConfigRejectsInvalidHexIds()
    {
        var configuration = ValidConfiguration("1300");
        configuration = new ConfigurationBuilder()
            .AddConfiguration(configuration)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppSettings:VendorId"] = "not-hex"
            })
            .Build();

        var config = DisplayConfiguration.Load(configuration, out var problem);

        Assert.Null(config);
        Assert.Contains("hexadecimal", problem);
    }

    [Fact]
    public void LoadConfigRejectsWrongTypedPollingInterval()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppInfo:Debug"] = "false",
                ["AppSettings:PollingInterval"] = "text",
                ["AppSettings:VendorId"] = "0x2022",
                ["AppSettings:ProductId"] = "0x2022"
            })
            .Build();

        var config = DisplayConfiguration.Load(configuration, out var problem);

        Assert.Null(config);
        Assert.Contains("invalid value", problem);
    }

    private static IConfiguration ValidConfiguration(string pollingInterval)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppInfo:Debug"] = "false",
                ["AppSettings:PollingInterval"] = pollingInterval,
                ["AppSettings:VendorId"] = "0x2022",
                ["AppSettings:ProductId"] = "0x2022"
            })
            .Build();
    }
}
