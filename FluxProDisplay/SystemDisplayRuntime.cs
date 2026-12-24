using HidLibrary;

namespace FluxProDisplay;

internal sealed class SystemDisplayRuntime : IDisplayRuntime
{
    public bool IsIUnityRunning => PreflightChecks.IsIUnityRunning();
    public string? PawnIoProblem => PreflightChecks.GetPawnIoProblem();

    public ITemperatureMonitor CreateMonitor() => new TemperatureMonitor(new HardwareMonitor());

    public IDisplayDevice? FindDisplay(int vendorId, int productId)
    {
        var device = HidDevices.Enumerate(vendorId, productId).FirstOrDefault();
        return device == null ? null : new HidDisplayDevice(device);
    }

    private sealed class TemperatureMonitor(HardwareMonitor monitor) : ITemperatureMonitor
    {
        public float? GetCpuTemperature() => monitor.GetCpuTemperature();
        public float? GetGpuTemperature() => monitor.GetGpuTemperature();
        public void Dispose() => monitor.Dispose();
    }

    private sealed class HidDisplayDevice(HidDevice device) : IDisplayDevice
    {
        public bool IsConnected => device.IsConnected;
        public int OutputReportByteLength => device.Capabilities.OutputReportByteLength;
        public void Write(byte[] payload) => device.Write(payload);
        public void Dispose() => device.Dispose();
    }
}
