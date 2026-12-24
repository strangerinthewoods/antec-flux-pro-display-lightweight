namespace FluxProDisplay;

internal enum HardwareKind
{
    Other,
    Cpu,
    GpuNvidia,
    GpuAmd,
    GpuIntel
}

internal enum SensorKind
{
    Other,
    Temperature
}

internal interface IHardwareNode
{
    HardwareKind Kind { get; }
    string Name { get; }
    string Identifier { get; }
    IReadOnlyList<ISensorNode> Sensors { get; }
    void Update();
}

internal interface ISensorNode
{
    SensorKind Kind { get; }
    string Name { get; }
    float? Value { get; }
}

internal interface IHardwareBackend : IDisposable
{
    IReadOnlyList<IHardwareNode> Hardware { get; }
    void Open();
}

internal sealed class HardwareMonitor : ITemperatureMonitor
{
    private readonly IHardwareBackend _backend;
    private readonly INvidiaTemperatureRefiner _nvidiaTemperatureRefiner;
    private IHardwareNode? _cpuHardware;
    private ISensorNode? _cpuSensor;
    private IHardwareNode? _gpuHardware;
    private ISensorNode? _gpuSensor;

    public HardwareMonitor() : this(new LibreHardwareBackend(), new NvidiaThermal()) { }

    internal HardwareMonitor(IHardwareBackend backend) : this(backend, new NvidiaThermal()) { }

    internal HardwareMonitor(IHardwareBackend backend, INvidiaTemperatureRefiner nvidiaTemperatureRefiner)
    {
        _backend = backend;
        _nvidiaTemperatureRefiner = nvidiaTemperatureRefiner;
        _backend.Open();
    }

    public void Dispose()
    {
        _backend.Dispose();
        GC.SuppressFinalize(this);
    }

    public float? GetCpuTemperature()
    {
        if (_cpuSensor == null) ResolveCpuSensor();
        if (_cpuSensor == null) return null;

        _cpuHardware!.Update();
        return _cpuSensor.Value;
    }

    public float? GetGpuTemperature()
    {
        if (_gpuSensor == null) ResolveGpuSensor();
        if (_gpuSensor == null) return null;

        _gpuHardware!.Update();
        var temperature = _gpuSensor.Value;
        if (temperature == null ||
            _gpuHardware.Kind != HardwareKind.GpuNvidia ||
            !_gpuSensor.Name.Equals("GPU Core", StringComparison.OrdinalIgnoreCase))
        {
            return temperature;
        }

        return _nvidiaTemperatureRefiner.Refine(
            _gpuHardware.Name,
            _gpuHardware.Identifier,
            temperature.Value);
    }

    private void ResolveCpuSensor()
    {
        foreach (var hardware in _backend.Hardware)
        {
            if (hardware.Kind != HardwareKind.Cpu) continue;

            hardware.Update();

            ISensorNode? firstTempSensor = null;
            foreach (var sensor in hardware.Sensors)
            {
                if (sensor.Kind != SensorKind.Temperature) continue;

                if (sensor.Name.Contains("Tctl/Tdie", StringComparison.OrdinalIgnoreCase) ||
                    sensor.Name.Contains("CPU Package", StringComparison.OrdinalIgnoreCase))
                {
                    _cpuHardware = hardware;
                    _cpuSensor = sensor;
                    return;
                }

                firstTempSensor ??= sensor;
            }

            if (firstTempSensor != null)
            {
                _cpuHardware = hardware;
                _cpuSensor = firstTempSensor;
                return;
            }
        }
    }

    private void ResolveGpuSensor()
    {
        foreach (var hardware in _backend.Hardware)
        {
            if (hardware.Kind is not (HardwareKind.GpuNvidia or HardwareKind.GpuAmd or HardwareKind.GpuIntel))
                continue;

            hardware.Update();

            foreach (var sensor in hardware.Sensors)
            {
                if (sensor.Kind == SensorKind.Temperature &&
                    sensor.Name.Contains("GPU Core", StringComparison.OrdinalIgnoreCase))
                {
                    _gpuHardware = hardware;
                    _gpuSensor = sensor;
                    return;
                }
            }
        }
    }
}
