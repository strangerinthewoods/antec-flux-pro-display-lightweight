namespace FluxProDisplay;

internal interface INvidiaTemperatureRefiner
{
    float Refine(string hardwareName, string hardwareIdentifier, float lhmTemperature);
}

internal sealed class NvidiaThermal : INvidiaTemperatureRefiner
{
    private const float MaxDifference = 3f;
    private readonly Func<string, float?> _readCoreTemperature;

    public NvidiaThermal() : this(new NvApiThermalReader().ReadCoreTemperature) { }

    internal NvidiaThermal(Func<string, float?> readCoreTemperature)
    {
        _readCoreTemperature = readCoreTemperature;
    }

    public float Refine(string hardwareName, string hardwareIdentifier, float lhmTemperature)
    {
        if (HasFineLhmReading(hardwareName)) return lhmTemperature;

        var refinedTemperature = _readCoreTemperature(hardwareIdentifier);
        return refinedTemperature != null &&
               Math.Abs(refinedTemperature.Value - lhmTemperature) <= MaxDifference
            ? refinedTemperature.Value
            : lhmTemperature;
    }

    private static bool HasFineLhmReading(string name) =>
        name.StartsWith("NVIDIA GeForce RTX 50", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Blackwell", StringComparison.OrdinalIgnoreCase);
}
