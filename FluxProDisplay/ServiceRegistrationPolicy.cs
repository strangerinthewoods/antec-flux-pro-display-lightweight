namespace FluxProDisplay;

internal static class ServiceRegistrationPolicy
{
    internal static string QuoteExecutablePath(string executablePath)
    {
        return "\"" + executablePath + "\"";
    }
}
