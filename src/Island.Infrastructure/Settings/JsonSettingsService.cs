using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Settings;

/// <summary>
/// Atomic JSON file settings persistence stored in the user's LocalApplicationData folder.
/// </summary>
public sealed class JsonSettingsService : ISettingsService, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _settingsFilePath;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly SemaphoreSlim _ioGate = new(1, 1);

    public IslandSettings Current { get; private set; } = IslandSettings.CreateDefault();

    public event EventHandler<IslandSettings>? SettingsChanged;

    public JsonSettingsService(ILogger<JsonSettingsService> logger, string? settingsDirectory = null)
    {
        _logger = logger;
        var baseDir = settingsDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ISLAND");
        _settingsFilePath = Path.Combine(baseDir, "settings.json");
    }

    public async Task<IslandSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                var defaults = IslandSettings.CreateDefault();
                defaults.Normalize();
                Current = defaults;
                await WriteFileAtomicallyAsync(defaults, cancellationToken).ConfigureAwait(false);
                return defaults.Clone();
            }

            await using var stream = File.OpenRead(_settingsFilePath);
            var loaded = await JsonSerializer.DeserializeAsync<IslandSettings>(stream, SerializerOptions, cancellationToken)
                .ConfigureAwait(false) ?? IslandSettings.CreateDefault();

            loaded.Normalize();
            Current = loaded;
            return loaded.Clone();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.LogWarning(ex, "Failed to read settings file at {Path}; falling back to defaults.", _settingsFilePath);
            var defaults = IslandSettings.CreateDefault();
            defaults.Normalize();
            Current = defaults;
            return defaults.Clone();
        }
        finally
        {
            _ioGate.Release();
        }
    }

    public async Task SaveAsync(IslandSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var copy = settings.Clone();
        copy.Normalize();

        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteFileAtomicallyAsync(copy, cancellationToken).ConfigureAwait(false);
            Current = copy;
        }
        finally
        {
            _ioGate.Release();
        }

        SettingsChanged?.Invoke(this, copy.Clone());
    }

    public async Task<IslandSettings> ResetToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var defaults = IslandSettings.CreateDefault();
        defaults.Normalize();
        await SaveAsync(defaults, cancellationToken).ConfigureAwait(false);
        return defaults.Clone();
    }

    private async Task WriteFileAtomicallyAsync(IslandSettings settings, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{_settingsFilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, settings, SerializerOptions, cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, _settingsFilePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* Best-effort cleanup */ }
            }

            throw;
        }
    }

    public void Dispose()
    {
        _ioGate.Dispose();
    }
}
