namespace FluxProDisplay;

internal interface IDisplayRuntime
{
    bool IsIUnityRunning { get; }
    string? PawnIoProblem { get; }
    ITemperatureMonitor CreateMonitor();
    IDisplayDevice? FindDisplay(int vendorId, int productId);
}

internal interface ITemperatureMonitor : IDisposable
{
    float? GetCpuTemperature();
    float? GetGpuTemperature();
}

internal interface IDisplayDevice : IDisposable
{
    bool IsConnected { get; }
    int OutputReportByteLength { get; }
    void Write(byte[] payload);
}

internal interface IPollTimer : IDisposable
{
    ValueTask<bool> WaitForNextTickAsync(CancellationToken cancellationToken);
}

internal interface IPollTimerFactory
{
    IPollTimer Create(int intervalMilliseconds);
}

internal sealed class PeriodicPollTimerFactory : IPollTimerFactory
{
    public IPollTimer Create(int intervalMilliseconds)
    {
        return new PeriodicPollTimer(new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMilliseconds)));
    }

    private sealed class PeriodicPollTimer(PeriodicTimer timer) : IPollTimer
    {
        public ValueTask<bool> WaitForNextTickAsync(CancellationToken cancellationToken) =>
            timer.WaitForNextTickAsync(cancellationToken);

        public void Dispose() => timer.Dispose();
    }
}
