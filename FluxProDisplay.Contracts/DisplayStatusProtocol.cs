using System.Text.Json;

namespace FluxProDisplay.Contracts;

public sealed record DisplayStatusSnapshot(string ServiceVersion, bool? DisplayConnected);

public sealed record DisplayStatusPresentation(string StatusText, string VersionText, string TooltipText);

public static class DisplayStatusProtocol
{
    public const string PipeName = "FluxProDisplay.Status";

    public static DisplayStatusPresentation Parse(string json, string trayVersion)
    {
        using var status = JsonDocument.Parse(json);
        var root = status.RootElement;
        var serviceVersion = root.GetProperty("ServiceVersion").GetString()
                             ?? throw new InvalidDataException("ServiceVersion must be a string.");
        var connection = root.GetProperty("DisplayConnected");
        var displayStatus = connection.ValueKind switch
        {
            JsonValueKind.True => "Connected",
            JsonValueKind.False => "Disconnected",
            JsonValueKind.Null => "Waiting for first status",
            _ => throw new InvalidDataException("DisplayConnected must be a boolean or null.")
        };

        return new DisplayStatusPresentation(
            "Service: Running; display: " + displayStatus,
            "Tray " + trayVersion + "; service " + serviceVersion,
            "Flux Pro: running; display " + displayStatus);
    }

    public static DisplayStatusPresentation Unavailable(string trayVersion)
    {
        return new DisplayStatusPresentation(
            "Service: stopped or not responding",
            "Tray " + trayVersion + "; service version unavailable",
            "Flux Pro Display: service unavailable");
    }
}
