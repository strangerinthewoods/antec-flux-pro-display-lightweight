using System.Collections.Concurrent;
using FluxProDisplay.DTOs.AppSettings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FluxProDisplay.Tests;

public class DisplayWorkerRuntimeTests
{
    [Fact]
    public async Task InvalidConfigurationStopsWithoutOpeningRuntime()
    {
        var runtime = new FakeRuntime { IsIUnityRunning = true };
        var lifetime = new FakeApplicationLifetime();
        var worker = CreateWorker(Configuration(pollingInterval: "0"), runtime, lifetime, new FakeTimerFactory(false));
        var exitCode = Environment.ExitCode;

        try
        {
            await worker.StartAsync(CancellationToken.None);
            await worker.StopAsync(CancellationToken.None);

            Assert.True(lifetime.Stopped);
            Assert.Equal(0, runtime.MonitorCreates);
        }
        finally
        {
            Environment.ExitCode = exitCode;
        }
    }

    [Fact]
    public async Task IUnityConflictStopsBeforeCreatingMonitor()
    {
        var runtime = new FakeRuntime { IsIUnityRunning = true };
        var lifetime = new FakeApplicationLifetime();
        var worker = CreateWorker(Configuration(), runtime, lifetime, new FakeTimerFactory(false));
        var exitCode = Environment.ExitCode;

        try
        {
            await RunWorker(worker);

            Assert.True(lifetime.Stopped);
            Assert.Equal(0, runtime.MonitorCreates);
        }
        finally
        {
            Environment.ExitCode = exitCode;
        }
    }

    [Fact]
    public async Task PawnIoProblemStopsBeforeCreatingMonitor()
    {
        var runtime = new FakeRuntime { PawnIoProblem = "driver missing" };
        var lifetime = new FakeApplicationLifetime();
        var worker = CreateWorker(Configuration(), runtime, lifetime, new FakeTimerFactory(false));

        await RunWorker(worker);

        Assert.True(lifetime.Stopped);
        Assert.Equal(0, runtime.MonitorCreates);
    }

    [Fact]
    public async Task ConnectedDisplayReceivesPayloadAndMonitorIsDisposed()
    {
        var device = new FakeDevice();
        var monitor = new FakeMonitor { Cpu = 55.4f, Gpu = 61.8f };
        var runtime = new FakeRuntime { Monitor = monitor, Devices = [device] };
        var timerFactory = new FakeTimerFactory(false);
        var statusState = new DisplayStatusState();
        var worker = CreateWorker(Configuration(debug: "true"), runtime, new FakeApplicationLifetime(), timerFactory,
            statusState: statusState);

        await RunWorker(worker);

        Assert.Equal(1, runtime.FindCalls);
        Assert.Equal(1300, timerFactory.Interval);
        Assert.True(device.Disposed);
        Assert.Equal(55, device.Payload![6] * 10 + device.Payload[7]);
        Assert.Equal(6, device.Payload[9]);
        Assert.Equal(1, device.Writes);
        Assert.True(monitor.Disposed);
        Assert.True(statusState.Snapshot.DisplayConnected);
    }

    [Fact]
    public async Task MissingDeviceReportsDisconnectedAndLogsDebugTemperatures()
    {
        var logger = new RecordingLogger<DisplayWorker>();
        var runtime = new FakeRuntime { Monitor = new FakeMonitor { Cpu = 32.2f, Gpu = 42.8f } };
        var worker = CreateWorker(Configuration(debug: "true"), runtime, new FakeApplicationLifetime(),
            new FakeTimerFactory(false), logger);

        await RunWorker(worker);

        Assert.Contains(logger.Messages, entry => entry.Level == LogLevel.Warning &&
                                                  entry.Message.Contains("Not Connected"));
        Assert.Contains(logger.Messages, entry => entry.Level == LogLevel.Debug &&
                                                  entry.Message.Contains("CPU Temp"));
    }

    [Fact]
    public async Task DisconnectedDeviceIsDisposedAndRediscovered()
    {
        var stale = new FakeDevice { IsConnected = false };
        var replacement = new FakeDevice();
        var runtime = new FakeRuntime { Monitor = new FakeMonitor(), Devices = [stale, replacement] };
        var timerFactory = new FakeTimerFactory(true, false);
        var worker = CreateWorker(Configuration(), runtime, new FakeApplicationLifetime(), timerFactory);

        await worker.StartAsync(CancellationToken.None);
        await timerFactory.Completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await worker.StopAsync(CancellationToken.None);

        Assert.True(stale.Disposed);
        Assert.Equal(2, runtime.FindCalls);
        Assert.Equal(1, replacement.Writes);
    }

    [Fact]
    public async Task WriteFailureDisposesDeviceAndReportsDisconnected()
    {
        var device = new FakeDevice { WriteException = new IOException("write failed") };
        var logger = new RecordingLogger<DisplayWorker>();
        var runtime = new FakeRuntime { Monitor = new FakeMonitor(), Devices = [device] };
        var worker = CreateWorker(Configuration(), runtime, new FakeApplicationLifetime(), new FakeTimerFactory(false), logger);

        await RunWorker(worker);

        Assert.True(device.Disposed);
        Assert.Contains(logger.Messages, entry => entry.Level == LogLevel.Warning &&
                                                  entry.Message.Contains("Not Connected"));
    }

    [Fact]
    public async Task RepeatedTickErrorIsLoggedOnce()
    {
        var logger = new RecordingLogger<DisplayWorker>();
        var runtime = new FakeRuntime { Monitor = new FakeMonitor { CpuException = new InvalidOperationException("sensor") } };
        var worker = CreateWorker(Configuration(), runtime, new FakeApplicationLifetime(),
            new FakeTimerFactory(true, false), logger);

        await RunWorker(worker);

        Assert.Single(logger.Messages, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task UnexpectedStartupErrorStopsApplication()
    {
        var runtime = new FakeRuntime { CreateMonitorException = new InvalidOperationException("startup") };
        var lifetime = new FakeApplicationLifetime();
        var logger = new RecordingLogger<DisplayWorker>();
        var worker = CreateWorker(Configuration(), runtime, lifetime, new FakeTimerFactory(false), logger);
        var exitCode = Environment.ExitCode;

        try
        {
            await RunWorker(worker);

            Assert.True(lifetime.Stopped);
            Assert.Contains(logger.Messages, entry => entry.Level == LogLevel.Critical &&
                                                      entry.Message.Contains("unexpected error"));
        }
        finally
        {
            Environment.ExitCode = exitCode;
        }
    }

    [Fact]
    public async Task RequestedCancellationStopsWithoutLoggingFatalError()
    {
        var logger = new RecordingLogger<DisplayWorker>();
        var lifetime = new FakeApplicationLifetime();
        var timerFactory = new BlockingTimerFactory();
        var runtime = new FakeRuntime { Monitor = new FakeMonitor() };
        var worker = CreateWorker(Configuration(), runtime, lifetime, timerFactory, logger);
        using var cancellation = new CancellationTokenSource();

        await worker.StartAsync(cancellation.Token);
        await timerFactory.WaitStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();
        await worker.StopAsync(CancellationToken.None);

        Assert.False(lifetime.Stopped);
        Assert.DoesNotContain(logger.Messages, entry => entry.Level == LogLevel.Critical);
    }

    private static async Task RunWorker(DisplayWorker worker)
    {
        await worker.StartAsync(CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);
    }

    private static DisplayWorker CreateWorker(
        IConfiguration configuration,
        FakeRuntime runtime,
        FakeApplicationLifetime lifetime,
        IPollTimerFactory timerFactory,
        RecordingLogger<DisplayWorker>? logger = null,
        DisplayStatusState? statusState = null)
    {
        return new DisplayWorker(configuration, lifetime, new FakeHostLifetime(),
            logger ?? new RecordingLogger<DisplayWorker>(), runtime, timerFactory, statusState ?? new DisplayStatusState());
    }

    private static IConfiguration Configuration(string pollingInterval = "1300", string debug = "false")
    {
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AppInfo:Debug"] = debug,
            ["AppSettings:PollingInterval"] = pollingInterval,
            ["AppSettings:VendorId"] = "0x2022",
            ["AppSettings:ProductId"] = "0x2022"
        }).Build();
    }

    private sealed class FakeRuntime : IDisplayRuntime
    {
        public bool IsIUnityRunning { get; set; }
        public string? PawnIoProblem { get; set; }
        public FakeMonitor Monitor { get; set; } = new();
        public Exception? CreateMonitorException { get; set; }
        public FakeDevice[] Devices { get; set; } = [];
        public int MonitorCreates { get; private set; }
        public int FindCalls { get; private set; }

        public ITemperatureMonitor CreateMonitor()
        {
            MonitorCreates++;
            if (CreateMonitorException != null) throw CreateMonitorException;
            return Monitor;
        }

        public IDisplayDevice? FindDisplay(int vendorId, int productId)
        {
            var index = FindCalls++;
            return index < Devices.Length ? Devices[index] : null;
        }
    }

    private sealed class FakeMonitor : ITemperatureMonitor
    {
        public float? Cpu { get; set; }
        public float? Gpu { get; set; }
        public Exception? CpuException { get; set; }
        public bool Disposed { get; private set; }

        public float? GetCpuTemperature()
        {
            if (CpuException != null) throw CpuException;
            return Cpu;
        }

        public float? GetGpuTemperature() => Gpu;
        public void Dispose() => Disposed = true;
    }

    private sealed class FakeDevice : IDisplayDevice
    {
        public bool IsConnected { get; set; } = true;
        public int OutputReportByteLength { get; set; } = 13;
        public Exception? WriteException { get; set; }
        public int Writes { get; private set; }
        public bool Disposed { get; private set; }
        public byte[]? Payload { get; private set; }

        public void Write(byte[] payload)
        {
            if (WriteException != null) throw WriteException;
            Payload = payload.ToArray();
            Writes++;
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class FakeTimerFactory(params bool[] ticks) : IPollTimerFactory
    {
        public int Interval { get; private set; }
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IPollTimer Create(int intervalMilliseconds)
        {
            Interval = intervalMilliseconds;
            return new FakeTimer(ticks, () => Completed.TrySetResult());
        }
    }

    private sealed class FakeTimer(bool[] ticks, Action completed) : IPollTimer
    {
        private int _index;

        public ValueTask<bool> WaitForNextTickAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = _index < ticks.Length && ticks[_index++];
            if (!result) completed();
            return ValueTask.FromResult(result);
        }

        public void Dispose() { }
    }

    private sealed class BlockingTimerFactory : IPollTimerFactory
    {
        public TaskCompletionSource WaitStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IPollTimer Create(int intervalMilliseconds) => new BlockingTimer(WaitStarted);
    }

    private sealed class BlockingTimer(TaskCompletionSource waitStarted) : IPollTimer
    {
        public async ValueTask<bool> WaitForNextTickAsync(CancellationToken cancellationToken)
        {
            waitStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return false;
        }

        public void Dispose() { }
    }

    private sealed class FakeApplicationLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _stopping = new();
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public bool Stopped { get; private set; }

        public void StopApplication()
        {
            Stopped = true;
            _stopping.Cancel();
        }
    }

    private sealed class FakeHostLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Messages { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Enqueue((logLevel, formatter(state, exception)));
        }
    }
}
