using FluxProDisplay.DTOs.AppSettings;
using Microsoft.Extensions.Configuration;

namespace FluxProDisplay;

internal static class DisplayConfiguration
{
    internal static RootConfig? Load(IConfiguration configuration, out string? problem)
    {
        const string invalidValue = "appsettings.json has an invalid value. ";
        problem = null;

        RootConfig? rootConfig;
        try
        {
            rootConfig = configuration.Get<RootConfig>();
        }
        catch (InvalidOperationException ex)
        {
            problem = invalidValue + ex.Message;
            return null;
        }

        if (rootConfig?.AppInfo == null || rootConfig.AppSettings == null)
        {
            problem = "appsettings.json is missing or malformed. Expected AppInfo and AppSettings sections.";
            return null;
        }

        if (rootConfig.AppSettings.PollingInterval <= 0)
        {
            problem = invalidValue + "PollingInterval must be a positive number of milliseconds.";
            return null;
        }

        try
        {
            _ = rootConfig.AppSettings.VendorIdInt;
            _ = rootConfig.AppSettings.ProductIdInt;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            problem = invalidValue + "VendorId and ProductId must be hexadecimal numbers such as 0x2022.";
            return null;
        }

        return rootConfig;
    }
}
