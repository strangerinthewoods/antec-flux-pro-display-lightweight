namespace FluxProDisplay;

internal static class ServiceInstaller
{
    public const string ServiceName = "FluxProDisplay";

    private static ServiceInstallWorkflow CreateWorkflow() => new(new WindowsServiceInstallPlatform());

    public static int RunInteractive(Action action) => CreateWorkflow().RunInteractive(action);
    public static void Install() => CreateWorkflow().Install();
    public static void Uninstall() => CreateWorkflow().Uninstall();
}
