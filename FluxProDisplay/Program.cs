using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;

namespace FluxProDisplay;

internal static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    ///  With no arguments it runs the display loop, either under the Windows
    ///  Service Control Manager or in the foreground when started from a console.
    /// </summary>
    internal static int Main(string[] args)
    {
        return ProgramCommand.Run(
            args,
            () => ServiceInstaller.RunInteractive(ServiceInstaller.Install),
            () => ServiceInstaller.RunInteractive(ServiceInstaller.Uninstall),
            () =>
            {
                using var host = CreateHost(args);
                host.Run();
                return Environment.ExitCode;
            },
            () =>
            {
                Console.WriteLine(AppMetadata.Name + " " + AppMetadata.Version);
                Console.WriteLine("Usage:");
                Console.WriteLine("  FluxProDisplay.exe install     install and start the Windows service");
                Console.WriteLine("  FluxProDisplay.exe uninstall   stop and remove the Windows service");
                Console.WriteLine("  FluxProDisplay.exe             run in the foreground (Ctrl+C to stop)");
            });
    }

    internal static IHost CreateHost(string[] args)
    {
        // appsettings.json lives next to the executable, not in the service's working directory
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Services.AddWindowsService(options => options.ServiceName = ServiceInstaller.ServiceName);
        builder.Services.AddSingleton<IDisplayRuntime, SystemDisplayRuntime>();
        builder.Services.AddSingleton<IPollTimerFactory, PeriodicPollTimerFactory>();
        builder.Services.AddSingleton<DisplayStatusState>();
        builder.Services.AddHostedService<DisplayStatusPipeServer>();
        builder.Services.AddHostedService<DisplayWorker>();

        // connection changes and startup failures go to the Windows Event Log (Application)
        builder.Logging.AddFilter<EventLogLoggerProvider>(nameof(FluxProDisplay), LogLevel.Information);
        if (builder.Configuration.GetValue<bool>("AppInfo:Debug"))
        {
            builder.Logging.AddFilter(nameof(FluxProDisplay), LogLevel.Debug);
        }

        return builder.Build();
    }
}
