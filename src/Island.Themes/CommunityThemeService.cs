using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Island.Core.Interfaces;
using Island.Core.Models;

namespace Island.Themes;

/// <summary>
/// Manages local JSON community themes under %LocalAppData%\ISLAND\Themes, including built-in climate packs.
/// </summary>
public sealed class CommunityThemeService : ICommunityThemeService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string ThemesDirectory { get; }

    public CommunityThemeService(string? themesDirectory = null)
    {
        ThemesDirectory = themesDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ISLAND",
            "Themes");
    }

    public void EnsureDefaultCommunityPacks()
    {
        try
        {
            Directory.CreateDirectory(ThemesDirectory);
            EnsurePackFile(
                SeasonalClimateThemeFactory.DefaultPackName,
                SeasonalClimateThemeFactory.CurrentPackVersion,
                SeasonalClimateThemeFactory.BuildDefaultPack,
                requireBaseThemeMatch: false);

            foreach (var materialPack in MaterialThemePackFactory.BuildDefaultMaterialPacks())
            {
                EnsurePackFile(
                    materialPack.Name,
                    materialPack.Version,
                    () => materialPack,
                    requireBaseThemeMatch: true);
            }
        }
        catch
        {
            // Ignore read-only disk conditions cleanly; ResolveTheme still has in-memory fallback.
        }
    }

    private void EnsurePackFile(
        string packName,
        string expectedVersion,
        Func<ThemeDefinition> factory,
        bool requireBaseThemeMatch)
    {
        var path = Path.Combine(ThemesDirectory, $"{packName}.json");
        var needsWrite = !File.Exists(path);
        if (!needsWrite)
        {
            try
            {
                var existing = JsonSerializer.Deserialize<ThemeDefinition>(File.ReadAllText(path), JsonOptions);
                if (existing is null ||
                    !string.Equals(existing.Version, expectedVersion, StringComparison.OrdinalIgnoreCase) ||
                    (requireBaseThemeMatch && string.IsNullOrWhiteSpace(existing.BaseTheme)))
                {
                    needsWrite = true;
                }
            }
            catch
            {
                needsWrite = true;
            }
        }

        if (needsWrite)
        {
            var pack = factory();
            var json = JsonSerializer.Serialize(pack, JsonOptions);
            File.WriteAllText(path, json);
        }
    }

    public IReadOnlyList<ThemeDefinition> GetAvailableThemes()
    {
        var list = new List<ThemeDefinition>();
        if (Directory.Exists(ThemesDirectory))
        {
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
        }

        return list.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public ThemeDefinition? FindByName(string? name) => ResolveTheme(name, null);

    public ThemeDefinition? ResolveTheme(string? name, ThemeClimateContext? climateContext = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        var match = GetAvailableThemes()
            .FirstOrDefault(t => string.Equals(t.Name, trimmed, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            if (string.Equals(trimmed, SeasonalClimateThemeFactory.DefaultPackName, StringComparison.OrdinalIgnoreCase))
            {
                match = SeasonalClimateThemeFactory.BuildDefaultPack();
            }
            else
            {
                match = MaterialThemePackFactory.BuildDefaultMaterialPacks()
                    .FirstOrDefault(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase));
            }
        }

        return match is null ? null : SeasonalClimateThemeFactory.Resolve(match, climateContext);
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
