using System.IO;
using System.Text.Json;
using Island.Core.Interfaces;
using Island.Core.Models;

namespace Island.Themes;

/// <summary>
/// Manages local JSON community themes under %LocalAppData%\ISLAND\Themes.
/// </summary>
public sealed class CommunityThemeService : ICommunityThemeService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public string ThemesDirectory { get; }

    public CommunityThemeService(string? themesDirectory = null)
    {
        ThemesDirectory = themesDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ISLAND",
            "Themes");
    }

    public IReadOnlyList<ThemeDefinition> GetAvailableThemes()
    {
        if (!Directory.Exists(ThemesDirectory))
        {
            return [];
        }

        var list = new List<ThemeDefinition>();
        foreach (var file in Directory.EnumerateFiles(ThemesDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var json = File.ReadAllText(file);
                var def = JsonSerializer.Deserialize<ThemeDefinition>(json, JsonOptions);
                if (def is not null && !string.IsNullOrWhiteSpace(def.Name))
                {
                    list.Add(def);
                }
            }
            catch
            {
                // Skip invalid or corrupted community theme files safely.
            }
        }

        return list.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public ThemeDefinition? FindByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return GetAvailableThemes()
            .FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public async Task<ThemeDefinition> ImportThemeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        await using var stream = File.OpenRead(filePath);
        var loaded = await JsonSerializer.DeserializeAsync<ThemeDefinition>(stream, JsonOptions, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidDataException("Theme JSON file could not be parsed.");

        if (string.IsNullOrWhiteSpace(loaded.Name))
        {
            loaded.Name = Path.GetFileNameWithoutExtension(filePath);
        }

        await ExportThemeAsync(loaded, cancellationToken).ConfigureAwait(false);
        return loaded;
    }

    public async Task<string> ExportThemeAsync(ThemeDefinition theme, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(theme);
        Directory.CreateDirectory(ThemesDirectory);

        var safeFile = string.Concat(theme.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        if (string.IsNullOrWhiteSpace(safeFile))
        {
            safeFile = "custom-theme";
        }

        var path = Path.Combine(ThemesDirectory, $"{safeFile}.json");
        await using var fs = File.Create(path);
        await JsonSerializer.SerializeAsync(fs, theme, JsonOptions, cancellationToken).ConfigureAwait(false);
        return path;
    }
}
