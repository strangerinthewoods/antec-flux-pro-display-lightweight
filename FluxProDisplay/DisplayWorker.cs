using FluxProDisplay.DTOs.AppSettings;
using HidLibrary;
using System.ServiceProcess;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FluxProDisplay;

public class DisplayWorker(
    IConfiguration configuration,
    IHostApplicationLifetime lifetime,
    IHostLifetime hostLifetime,
    ILogger<DisplayWorker> logger) : BackgroundService
{
    // Win32 ERROR_EXCEPTION_IN_SERVICE
    private const int ErrorExceptionInService = 1064;

    private HidDevice? _device;
    private byte[]? _payload;
    private bool? _connected;
    private string? _lastTickError;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();

        try
        {
            var rootConfig = LoadConfig(configuration, out var configProblem);
            if (rootConfig == null)
            {
                Fail(configProblem!);
                return;
            }

            // check if iUnity is running to prevent conflicts before doing anything else
            if (PreflightChecks.IsIUnityRunning())
            {
                Fail("iUnity is running, please end the iUnity program and its related processes from task manager and try again.");
                return;
            }

            // check if PawnIO driver is installed.
            var pawnIoProblem = PreflightChecks.GetPawnIoProblem();
            if (pawnIoProblem != null)
            {
                Fail(pawnIoProblem + " Run \"FluxProDisplay.exe install\" from an administrator terminal to set it up.");
                return;
            }

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{Name} {Version} started", AppMetadata.Name, AppMetadata.Version);
            }

            using var monitor = new HardwareMonitor();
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
    internal static RootConfig? LoadConfig(IConfiguration configuration, out string? problem)
    {
        const string invalidValue = "appsettings.json has an invalid value. ";
        problem = null;

        RootConfig? rootConfig;
        try
        {
            rootConfig = configuration.Get<RootConfig>();
        }
        catch (InvalidOperationException ex)
        {
            // a value of the wrong type, e.g. text where a number is expected
            problem = invalidValue + ex.Message;
            return null;
        }

        if (rootConfig?.AppInfo == null || rootConfig.AppSettings == null)
        {
            problem = "appsettings.json is missing or malformed. Expected AppInfo and AppSettings sections.";
            return null;
        }

        if (rootConfig.AppSettings.PollingInterval <= 0)
        {
            problem = invalidValue + "PollingInterval must be a positive number of milliseconds.";
            return null;
        }

        try
        {
            _ = rootConfig.AppSettings.VendorIdInt;
            _ = rootConfig.AppSettings.ProductIdInt;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            problem = invalidValue + "VendorId and ProductId must be hexadecimal numbers such as 0x2022.";
            return null;
        }

        return rootConfig;
    }

    private async Task WriteToDisplay(HardwareMonitor monitor, RootConfig rootConfig, CancellationToken stoppingToken)
    {
        var debug = rootConfig.AppInfo.Debug;
        var vendorId = rootConfig.AppSettings.VendorIdInt;
        var productId = rootConfig.AppSettings.ProductIdInt;

        // interval is in ms, set in appsettings.json
        using var pollTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(rootConfig.AppSettings.PollingInterval));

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
                    _device = HidDevices.Enumerate(vendorId, productId).FirstOrDefault();
                    _payload = null;
                }

                if (_device != null)
                {
                    var reportLength = _device.Capabilities.OutputReportByteLength;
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
                        FillPayload(_payload, cpuTemp, gpuTemp);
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

        if (connected) logger.LogInformation("Display: Connected");
        else logger.LogWarning("Display: Not Connected");
    }

    /// <summary>
    /// fills the temperature digits and checksum into a pre-allocated payload buffer.
    /// the constant report header (bytes 0-5) is written once at buffer creation.
    /// </summary>
    internal static void FillPayload(byte[] payload, float? cpuTemperature, float? gpuTemperature)
    {
        var roundedCpuTemp = Math.Round(cpuTemperature ?? 0, 1);
        var roundedGpuTemp = Math.Round(gpuTemperature ?? 0, 1);

        var wholeNumCpuTemp = (int)roundedCpuTemp;
        var tensPlaceCpuTemp = wholeNumCpuTemp / 10;
        var onesPlaceCpuTemp = wholeNumCpuTemp % 10;
        var tenthsPlaceCpuTemp = (int)((roundedCpuTemp - wholeNumCpuTemp) * 10);

        var wholeNumGpuTemp = (int)roundedGpuTemp;
        var tensPlaceGpuTemp = wholeNumGpuTemp / 10;
        var onesPlaceGpuTemp = wholeNumGpuTemp % 10;
        var tenthsPlaceGpuTemp = (int)((roundedGpuTemp - wholeNumGpuTemp) * 10);

        payload[6] = (byte)tensPlaceCpuTemp;
        payload[7] = (byte)onesPlaceCpuTemp;
        payload[8] = (byte)tenthsPlaceCpuTemp;

        payload[9] = (byte)tensPlaceGpuTemp;
        payload[10] = (byte)onesPlaceGpuTemp;
        payload[11] = (byte)tenthsPlaceGpuTemp;

        byte checksum = 0;
        for (var i = 0; i < 12; i++) checksum += payload[i];
        payload[12] = checksum;
    }
}
