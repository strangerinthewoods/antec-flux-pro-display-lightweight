using System.IO.Pipes;
using System.Text.Json;
using FluxProDisplay.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FluxProDisplay.Tests;

public class DisplayStatusTests
{
    [Fact]
    public void StatusStartsUnknownAndTracksConnectionChanges()
    {
        var state = new DisplayStatusState();

        Assert.Null(state.Snapshot.DisplayConnected);
        Assert.False(string.IsNullOrWhiteSpace(state.Snapshot.ServiceVersion));

        state.SetDisplayConnected(true);
        Assert.True(state.Snapshot.DisplayConnected);

        state.SetDisplayConnected(false);
        Assert.False(state.Snapshot.DisplayConnected);
    }

    [Fact]
    public async Task PipePublishesCurrentServiceAndDisplayStatus()
    {
        var state = new DisplayStatusState();
        state.SetDisplayConnected(true);
        using var server = new DisplayStatusPipeServer(state, NullLogger<DisplayStatusPipeServer>.Instance);
        await server.StartAsync(CancellationToken.None);

        try
        {
            using var client = new NamedPipeClientStream(".", DisplayStatusProtocol.PipeName, PipeDirection.In,
                PipeOptions.Asynchronous);
            await client.ConnectAsync(3000);
            using var reader = new StreamReader(client);
            var json = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3));
            using var status = JsonDocument.Parse(json!);

            Assert.True(status.RootElement.GetProperty("DisplayConnected").GetBoolean());
            Assert.Equal(state.Snapshot.ServiceVersion,
                status.RootElement.GetProperty("ServiceVersion").GetString());
        }
        finally
        {
            await server.StopAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(true, "Connected")]
    [InlineData(false, "Disconnected")]
    [InlineData(null, "Waiting for first status")]
    public void PresentationIncludesServiceDisplayAndVersion(bool? connected, string expectedDisplay)
    {
        var json = JsonSerializer.Serialize(new DisplayStatusSnapshot("2.4.0", connected));

        var presentation = DisplayStatusProtocol.Parse(json, "1.2.0");

        Assert.Equal("Service: Running; display: " + expectedDisplay, presentation.StatusText);
        Assert.Equal("Tray 1.2.0; service 2.4.0", presentation.VersionText);
        Assert.Contains(expectedDisplay, presentation.TooltipText);
    }

    [Fact]
    public void UnavailablePresentationDoesNotInventServiceVersion()
    {
        var presentation = DisplayStatusProtocol.Unavailable("1.2.0");

        Assert.Equal("Service: stopped or not responding", presentation.StatusText);
        Assert.Equal("Tray 1.2.0; service version unavailable", presentation.VersionText);
    }

    [Fact]
    public void InvalidDisplayStatusIsRejected()
    {
        Assert.Throws<InvalidDataException>(() =>
            DisplayStatusProtocol.Parse("""{"ServiceVersion":"2.4.0","DisplayConnected":"yes"}""", "1.2.0"));
    }
}
