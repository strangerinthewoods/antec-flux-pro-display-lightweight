namespace FluxProDisplay;

internal static class ProgramCommand
{
    internal static int Run(
        string[] args,
        Func<int> install,
        Func<int> uninstall,
        Func<int> runApplication,
        Action writeUsage)
    {
        switch (args.FirstOrDefault()?.ToLowerInvariant())
        {
            case null:
                return runApplication();
            case "install":
                return install();
            case "uninstall":
                return uninstall();
            default:
                writeUsage();
                return 1;
        }
    }
}
