using FluxProDisplay.DTOs.AppSettings;
using System.ServiceProcess;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FluxProDisplay;

internal sealed class DisplayWorker(
    IConfiguration configuration,
    IHostApplicationLifetime lifetime,
    IHostLifetime hostLifetime,
    ILogger<DisplayWorker> logger,
    IDisplayRuntime runtime,
    IPollTimerFactory pollTimerFactory,
    DisplayStatusState statusState) : BackgroundService
{
    // Win32 ERROR_EXCEPTION_IN_SERVICE
    private const int ErrorExceptionInService = 1064;

    private IDisplayDevice? _device;
    private byte[]? _payload;
    private bool? _connected;
    private string? _lastTickError;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        try
        {
            var rootConfig = DisplayConfiguration.Load(configuration, out var configProblem);
            if (rootConfig == null)
            {
                Fail(configProblem!);
                return;
            }

            // check if iUnity is running to prevent conflicts before doing anything else
            if (runtime.IsIUnityRunning)
            {
                Fail("iUnity is running, please end the iUnity program and its related processes from task manager and try again.");
                return;
            }

            // check if PawnIO driver is installed.
            var pawnIoProblem = runtime.PawnIoProblem;
            if (pawnIoProblem != null)
            {
                Fail(pawnIoProblem + " Run \"FluxProDisplay.exe install\" from an administrator terminal to set it up.");
                return;
            }

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{Name} {Version} started", AppMetadata.Name, AppMetadata.Version);
            }

            using var monitor = runtime.CreateMonitor();
            await WriteToDisplay(monitor, rootConfig, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // service is stopping
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "{Name} stopped because of an unexpected error", AppMetadata.Name);
            Environment.ExitCode = 1;
            // report a failed stop to the service manager so its restart actions run;
            // the configuration and driver problems in Fail need a person, so those stop cleanly
            if (hostLifetime is ServiceBase service) service.ExitCode = ErrorExceptionInService;
            lifetime.StopApplication();
        }
        finally
        {
            _device?.Dispose();
            _device = null;
        }
    }

    private void Fail(string message)
    {
        logger.LogCritical("{Message}", message);
        Environment.ExitCode = 1;
        lifetime.StopApplication();
    }

    /// <summary>
    /// reads appsettings.json. Returns null and the reason when the update loop cannot run with it.
    /// These problems need a person to fix, so they stop the service cleanly instead of failing over and over.
    /// </summary>
    private async Task WriteToDisplay(ITemperatureMonitor monitor, RootConfig rootConfig, CancellationToken stoppingToken)
    {
        var debug = rootConfig.AppInfo.Debug;
        var vendorId = rootConfig.AppSettings.VendorIdInt;
        var productId = rootConfig.AppSettings.ProductIdInt;

        // interval is in ms, set in appsettings.json
        using var pollTimer = pollTimerFactory.Create(rootConfig.AppSettings.PollingInterval);

        do
        {
            try
            {
                // sample once per tick and reuse for both payload and debug output
                var cpuTemp = monitor.GetCpuTemperature();
                var gpuTemp = monitor.GetGpuTemperature();

                // drop a stale handle (unplug, sleep/resume) so we re-enumerate
                if (_device is { IsConnected: false })
                {
                    _device.Dispose();
                    _device = null;
                }

                if (_device == null)
                {
                    _device = runtime.FindDisplay(vendorId, productId);
                    _payload = null;
                }

                if (_device != null)
                {
                    var reportLength = _device.OutputReportByteLength;
                    if (_payload == null || _payload.Length != reportLength)
                    {
                        _payload = new byte[reportLength];
                        // constant report header; digits and checksum are rewritten each tick
                        _payload[0] = 0;
                        _payload[1] = 85;
                        _payload[2] = 170;
                        _payload[3] = 1;
                        _payload[4] = 1;
                        _payload[5] = 6;
                    }

                    try
                    {
                        DisplayProtocol.FillPayload(_payload, cpuTemp, gpuTemp);
                        // HidLibrary 3.3.40's WriteAsync implementation uses delegates unsupported by .NET 10.
                        // The synchronous call is retained for .NET 10 compatibility.
#pragma warning disable S6966
                        _device.Write(_payload);
#pragma warning restore S6966
                        ReportConnection(true);
                    }
                    catch
                    {
                        // write failed: drop the handle and fall through to reconnect next tick
                        _device.Dispose();
                        _device = null;
                        _payload = null;
                    }
                }

                if (_device == null)
                {
                    ReportConnection(false);
                }

                if (debug && logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug("CPU Temp: {Cpu}°C, GPU Temp: {Gpu}°C",
                        Math.Round(cpuTemp ?? 0, 1), Math.Round(gpuTemp ?? 0, 1));
                }

                _lastTickError = null;
            }
            catch (Exception ex)
            {
                // never let a single bad tick kill the update loop;
                // a repeating error is logged once so it cannot flood the event log
                var error = ex.GetType().FullName + ": " + ex.Message;
                if (error != _lastTickError)
                {
                    _lastTickError = error;
                    logger.LogError(ex, "Failed to update the display");
                }
            }
        } while (await pollTimer.WaitForNextTickAsync(stoppingToken));
    }

    private void ReportConnection(bool connected)
    {
        if (_connected == connected) return;
        _connected = connected;
        statusState.SetDisplayConnected(connected);

        if (connected) logger.LogInformation("Display: Connected");
        else logger.LogWarning("Display: Not Connected");
    }

    /// <summary>
    /// fills the temperature digits and checksum into a pre-allocated payload buffer.
    /// the constant report header (bytes 0-5) is written once at buffer creation.
    /// </summary>
}
