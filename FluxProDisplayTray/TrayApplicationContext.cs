using System.IO.Pipes;
using System.Reflection;
using FluxProDisplay.Contracts;

namespace FluxProDisplayTray;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _versionItem;
    private readonly System.Windows.Forms.Timer _timer;
    private bool _refreshing;
    private bool _exiting;

    internal TrayApplicationContext()
    {
        _statusItem = new ToolStripMenuItem("Service: checking...") { Enabled = false };
        _versionItem = new ToolStripMenuItem("Versions: checking...") { Enabled = false };
        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(_versionItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Flux Pro Display",
            ContextMenuStrip = menu,
            Visible = true
        };
        _timer = new System.Windows.Forms.Timer { Interval = 2000 };
        _timer.Tick += async (_, _) => await RefreshStatusAsync();
        _timer.Start();
        _ = RefreshStatusAsync();
    }

    protected override void ExitThreadCore()
    {
        _exiting = true;
        _timer.Stop();
        _timer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        base.ExitThreadCore();
    }

    private async Task RefreshStatusAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        _timer.Stop();

        try
        {
            using var pipe = new NamedPipeClientStream(".", DisplayStatusProtocol.PipeName, PipeDirection.In,
                PipeOptions.Asynchronous);
            await pipe.ConnectAsync(1000);
            using var reader = new StreamReader(pipe);
            var line = await reader.ReadLineAsync();
            if (line == null) throw new IOException("The service returned an empty status response.");

            var presentation = DisplayStatusProtocol.Parse(line, ResolveTrayVersion());
            _statusItem.Text = presentation.StatusText;
            _versionItem.Text = presentation.VersionText;
            _icon.Text = presentation.TooltipText;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or
                                   System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException)
        {
            var presentation = DisplayStatusProtocol.Unavailable(ResolveTrayVersion());
            _statusItem.Text = presentation.StatusText;
            _versionItem.Text = presentation.VersionText;
            _icon.Text = presentation.TooltipText;
        }
        finally
        {
            _refreshing = false;
            if (!_exiting) _timer.Start();
        }
    }

    private static string ResolveTrayVersion()
    {
        return Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                   ?.InformationalVersion.Split('+')[0] ?? "unknown";
    }
}
