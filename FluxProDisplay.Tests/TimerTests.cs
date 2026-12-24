using Xunit;

namespace FluxProDisplay.Tests;

public class TimerTests
{
    [Fact]
    public async Task PeriodicTimerProducesTicksAndStopsWhenDisposed()
    {
        using var timer = new PeriodicPollTimerFactory().Create(10);

        Assert.True(await timer.WaitForNextTickAsync(CancellationToken.None));

        timer.Dispose();
        Assert.False(await timer.WaitForNextTickAsync(CancellationToken.None));
    }

    [Fact]
    public async Task PeriodicTimerHonorsCancellation()
    {
        using var timer = new PeriodicPollTimerFactory().Create(60_000);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await timer.WaitForNextTickAsync(cancellation.Token));
    }
}
