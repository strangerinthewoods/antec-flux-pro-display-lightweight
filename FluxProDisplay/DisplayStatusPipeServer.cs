using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FluxProDisplay.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FluxProDisplay;

internal sealed class DisplayStatusPipeServer(
    DisplayStatusState status,
    ILogger<DisplayStatusPipeServer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(
                DisplayStatusProtocol.PipeName,
                PipeDirection.Out,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous);
            try
            {
                await pipe.WaitForConnectionAsync(stoppingToken);
                await using var writer = new StreamWriter(pipe, Encoding.UTF8, leaveOpen: true);
                await writer.WriteLineAsync(JsonSerializer.Serialize(status.Snapshot).AsMemory(), stoppingToken);
                await writer.FlushAsync(stoppingToken);
            }
            catch (IOException ex)
            {
                logger.LogDebug(ex, "Tray status client disconnected before receiving its response");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
