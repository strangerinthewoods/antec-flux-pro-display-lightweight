namespace FluxProDisplay;

internal static class PreflightPolicy
{
    private static readonly Version MinimumPawnIoVersion = new("2.1.0.0");

    internal static string? GetPawnIoProblem(Version? version)
    {
        if (version == null) return "PawnIO driver is not installed.";
        if (version < MinimumPawnIoVersion) return "PawnIO driver is outdated.";
        return null;
    }

    internal static bool IsIUnityRunning(bool iUnityFound, bool serviceFound)
    {
        return iUnityFound || serviceFound;
    }
}
