using FluxProDisplay.Contracts;

namespace FluxProDisplay;

internal sealed class DisplayStatusState
{
    private DisplayStatusSnapshot _snapshot = new(AppMetadata.Version, null);

    internal DisplayStatusSnapshot Snapshot => Volatile.Read(ref _snapshot);

    internal void SetDisplayConnected(bool connected)
    {
        Volatile.Write(ref _snapshot, new DisplayStatusSnapshot(AppMetadata.Version, connected));
    }
}
