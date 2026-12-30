using Island.Core.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Island.Infrastructure.Startup;

/// <summary>
/// Configures automatic startup for the current user via HKCU Run without requiring elevation.
/// </summary>
public sealed class RegistryStartupService : IStartupService
{
    private const string DefaultRunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ISLAND";

    private readonly string _subKeyPath;
    private readonly ILogger<RegistryStartupService> _logger;

    public bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath, writable: false);
                return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
            }
            catch
            {
                return false;
            }
        }
    }

    public RegistryStartupService(ILogger<RegistryStartupService> logger, string? subKeyPath = null)
    {
        _logger = logger;
        _subKeyPath = string.IsNullOrWhiteSpace(subKeyPath) ? DefaultRunSubKey : subKeyPath;
    }

    public (bool Success, string? ErrorMessage) SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_subKeyPath, writable: true);
            if (key is null)
            {
                return (false, "Unable to open user startup registry key.");
            }

            if (enabled)
            {
                var command = BuildLaunchCommand();
                key.SetValue(ValueName, command, RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to update Windows startup registration.");
            return (false, ex.Message);
        }
    }

    public static string BuildLaunchCommand()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
        {
            return "\"ISLAND.exe\"";
        }

        if (processPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            var entryDll = Environment.GetCommandLineArgs().FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(entryDll) && entryDll.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                return $"\"{processPath}\" \"{entryDll}\"";
            }
        }

        return $"\"{processPath}\"";
    }
}
