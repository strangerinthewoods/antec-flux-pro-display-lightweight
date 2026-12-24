using Xunit;

namespace FluxProDisplay.Tests;

public class NvidiaThermalTests
{
    [Fact]
    public void UsesNVApiReadingForRTX40WhenItIsCloseToLibreHardwareMonitor()
    {
        var readIdentifiers = new List<string>();
        var refiner = new NvidiaThermal(identifier =>
        {
            readIdentifiers.Add(identifier);
            return 65.4f;
        });

        var result = refiner.Refine("NVIDIA GeForce RTX 4090", "/gpu-nvidia/0", 65f);

        Assert.Equal(65.4f, result);
        Assert.Equal(["/gpu-nvidia/0"], readIdentifiers);
    }

    [Fact]
    public void KeepsLibreHardwareMonitorReadingWhenNVApiIsUnavailableOrFarAway()
    {
        var unavailable = new NvidiaThermal(_ => null);
        var inconsistent = new NvidiaThermal(_ => 70f);

        Assert.Equal(65f, unavailable.Refine("NVIDIA GeForce RTX 4090", "/gpu-nvidia/0", 65f));
        Assert.Equal(65f, inconsistent.Refine("NVIDIA GeForce RTX 4090", "/gpu-nvidia/0", 65f));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 5090")]
    [InlineData("NVIDIA RTX PRO Blackwell")]
    public void UsesLibreHardwareMonitorForBlackwellCards(string name)
    {
        var readCalled = false;
        var refiner = new NvidiaThermal(_ =>
        {
            readCalled = true;
            return 65.4f;
        });

        Assert.Equal(65f, refiner.Refine(name, "/gpu-nvidia/0", 65f));
        Assert.False(readCalled);
    }
}
