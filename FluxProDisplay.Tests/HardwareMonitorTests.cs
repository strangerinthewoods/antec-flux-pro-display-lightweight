using Xunit;

namespace FluxProDisplay.Tests;

public class HardwareMonitorTests
{
    [Fact]
    public void OpensBackendAndDisposesIt()
    {
        var backend = new FakeBackend();

        var monitor = new HardwareMonitor(backend);
        monitor.Dispose();

        Assert.True(backend.Opened);
        Assert.True(backend.Disposed);
    }

    [Fact]
    public void FindsPreferredCpuSensorAndCachesSelection()
    {
        var fallback = new FakeSensor(SensorKind.Temperature, "CPU", 40);
        var preferred = new FakeSensor(SensorKind.Temperature, "CPU Package", 71);
        var cpu = new FakeHardware(HardwareKind.Cpu, fallback, preferred);
        var backend = new FakeBackend(cpu);
        using var monitor = new HardwareMonitor(backend);

        Assert.Equal(71, monitor.GetCpuTemperature());
        Assert.Equal(71, monitor.GetCpuTemperature());
        Assert.Equal(1, backend.HardwareAccesses);
        Assert.Equal(3, cpu.Updates);
    }

    [Theory]
    [InlineData("Tctl/Tdie")]
    [InlineData("cpu package")]
    public void PreferredCpuNamesAreMatchedWithoutCaseSensitivity(string name)
    {
        var sensor = new FakeSensor(SensorKind.Temperature, name, 62);
        using var monitor = new HardwareMonitor(new FakeBackend(new FakeHardware(HardwareKind.Cpu, sensor)));

        Assert.Equal(62, monitor.GetCpuTemperature());
    }

    [Fact]
    public void FallsBackToFirstCpuTemperatureSensor()
    {
        var cpu = new FakeHardware(HardwareKind.Cpu,
            new FakeSensor(SensorKind.Other, "Voltage", 0.9f),
            new FakeSensor(SensorKind.Temperature, "Core", 54));
        using var monitor = new HardwareMonitor(new FakeBackend(cpu));

        Assert.Equal(54, monitor.GetCpuTemperature());
    }

    [Fact]
    public void SkipsNonCpuAndCpuWithoutTemperature()
    {
        var other = new FakeHardware(HardwareKind.Other, new FakeSensor(SensorKind.Temperature, "temp", 10));
        var cpuWithoutTemp = new FakeHardware(HardwareKind.Cpu, new FakeSensor(SensorKind.Other, "clock", 3));
        var cpu = new FakeHardware(HardwareKind.Cpu, new FakeSensor(SensorKind.Temperature, "Fallback", 57));
        using var monitor = new HardwareMonitor(new FakeBackend(other, cpuWithoutTemp, cpu));

        Assert.Equal(57, monitor.GetCpuTemperature());
        Assert.Equal(0, other.Updates);
        Assert.Equal(1, cpuWithoutTemp.Updates);
    }

    [Fact]
    public void ReturnsNullWhenNoCpuTemperatureExists()
    {
        var backend = new FakeBackend(new FakeHardware(HardwareKind.Cpu));
        using var monitor = new HardwareMonitor(backend);

        Assert.Null(monitor.GetCpuTemperature());
    }

    [Theory]
    [InlineData("GpuNvidia")]
    [InlineData("GpuAmd")]
    [InlineData("GpuIntel")]
    public void FindsGpuCoreSensorForSupportedGpu(string kindName)
    {
        var kind = Enum.Parse<HardwareKind>(kindName);
        var gpu = new FakeHardware(kind, new FakeSensor(SensorKind.Temperature, "GPU Core", 83));
        using var monitor = new HardwareMonitor(new FakeBackend(gpu));

        Assert.Equal(83, monitor.GetGpuTemperature());
        Assert.Equal(2, gpu.Updates);
    }

    [Fact]
    public void SkipsUnsupportedGpuAndUnmatchedSensors()
    {
        var unsupported = new FakeHardware(HardwareKind.Other,
            new FakeSensor(SensorKind.Temperature, "GPU Core", 20));
        var wrongName = new FakeHardware(HardwareKind.GpuAmd,
            new FakeSensor(SensorKind.Temperature, "GPU Hot Spot", 77));
        var core = new FakeHardware(HardwareKind.GpuIntel,
            new FakeSensor(SensorKind.Temperature, "GPU Core", 80));
        using var monitor = new HardwareMonitor(new FakeBackend(unsupported, wrongName, core));

        Assert.Equal(80, monitor.GetGpuTemperature());
        Assert.Equal(0, unsupported.Updates);
        Assert.Equal(1, wrongName.Updates);
    }

    [Fact]
    public void ReturnsNullWhenGpuCoreSensorIsMissing()
    {
        using var monitor = new HardwareMonitor(new FakeBackend(
            new FakeHardware(HardwareKind.GpuNvidia, new FakeSensor(SensorKind.Temperature, "GPU Hot Spot", 78))));

        Assert.Null(monitor.GetGpuTemperature());
    }

    [Fact]
    public void RefinesNvidiaCoreTemperatureWithHardwareIdentity()
    {
        var gpu = new FakeHardware(HardwareKind.GpuNvidia, new FakeSensor(SensorKind.Temperature, "GPU Core", 83))
        {
            Name = "NVIDIA GeForce RTX 4090",
            Identifier = "/gpu-nvidia/0"
        };
        var refiner = new FakeNvidiaTemperatureRefiner(83.4f);
        using var monitor = new HardwareMonitor(new FakeBackend(gpu), refiner);

        Assert.Equal(83.4f, monitor.GetGpuTemperature());
        Assert.Equal("NVIDIA GeForce RTX 4090", refiner.HardwareName);
        Assert.Equal("/gpu-nvidia/0", refiner.HardwareIdentifier);
    }

    private sealed class FakeBackend(params FakeHardware[] hardware) : IHardwareBackend
    {
        public bool Opened { get; private set; }
        public bool Disposed { get; private set; }
        public int HardwareAccesses { get; private set; }
        public IReadOnlyList<IHardwareNode> Hardware
        {
            get
            {
                HardwareAccesses++;
                return hardware;
            }
        }

        public void Open() => Opened = true;
        public void Dispose() => Disposed = true;
    }

    private sealed class FakeHardware(HardwareKind kind, params FakeSensor[] sensors) : IHardwareNode
    {
        public HardwareKind Kind => kind;
        public string Name { get; set; } = kind.ToString();
        public string Identifier { get; set; } = string.Empty;
        public IReadOnlyList<ISensorNode> Sensors => sensors;
        public int Updates { get; private set; }
        public void Update() => Updates++;
    }

    private sealed class FakeNvidiaTemperatureRefiner(float temperature) : INvidiaTemperatureRefiner
    {
        public string? HardwareName { get; private set; }
        public string? HardwareIdentifier { get; private set; }

        public float Refine(string hardwareName, string hardwareIdentifier, float lhmTemperature)
        {
            HardwareName = hardwareName;
            HardwareIdentifier = hardwareIdentifier;
            return temperature;
        }
    }

    private sealed class FakeSensor(SensorKind kind, string name, float? value) : ISensorNode
    {
        public SensorKind Kind => kind;
        public string Name => name;
        public float? Value => value;
    }
}
