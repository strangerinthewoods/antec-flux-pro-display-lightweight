using LibreHardwareMonitor.Hardware;

namespace FluxProDisplay;

internal sealed class LibreHardwareBackend : IHardwareBackend
{
    private readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true
    };

    public IReadOnlyList<IHardwareNode> Hardware =>
        _computer.Hardware.Select(hardware => (IHardwareNode)new HardwareNode(hardware)).ToArray();

    public void Open()
    {
        _computer.Open();
        _computer.Accept(new UpdateVisitor());
    }

    public void Dispose()
    {
        _computer.Close();
        GC.SuppressFinalize(this);
    }

    private sealed class HardwareNode(IHardware hardware) : IHardwareNode
    {
        public HardwareKind Kind => hardware.HardwareType switch
        {
            HardwareType.Cpu => HardwareKind.Cpu,
            HardwareType.GpuNvidia => HardwareKind.GpuNvidia,
            HardwareType.GpuAmd => HardwareKind.GpuAmd,
            HardwareType.GpuIntel => HardwareKind.GpuIntel,
            _ => HardwareKind.Other
        };

        public string Name => hardware.Name;
        public string Identifier => hardware.Identifier.ToString();

        public IReadOnlyList<ISensorNode> Sensors =>
            hardware.Sensors.Select(sensor => (ISensorNode)new SensorNode(sensor)).ToArray();

        public void Update() => hardware.Update();
    }

    private sealed class SensorNode(ISensor sensor) : ISensorNode
    {
        public SensorKind Kind => sensor.SensorType == SensorType.Temperature
            ? SensorKind.Temperature
            : SensorKind.Other;

        public string Name => sensor.Name;
        public float? Value => sensor.Value;
    }
}
