namespace Island.Core.Models;

/// <summary>
/// Serializable theme schema supporting built-in and community-authored color themes.
/// </summary>
public sealed class ThemeDefinition
{
    public string Name { get; set; } = "Default Dark";
    public string Author { get; set; } = "ISLAND";
    public string Version { get; set; } = "1.0.0";
    public bool IsDark { get; set; } = true;

    public string SurfaceColorHex { get; set; } = "#111215";
    public string CardColorHex { get; set; } = "#1A1C22";
    public string ChipColorHex { get; set; } = "#22252D";
    public string BorderColorHex { get; set; } = "#2C303A";
    public string TextPrimaryColorHex { get; set; } = "#F4F5F7";
    public string TextSecondaryColorHex { get; set; } = "#9CA3AF";
    public string TextMutedColorHex { get; set; } = "#6B7280";
    public string AccentColorHex { get; set; } = "#5B8DEF";
}
