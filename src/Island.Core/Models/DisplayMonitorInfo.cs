namespace Island.Core.Models;

/// <summary>
/// Describes a connected display monitor with physical bounds, work area, and effective DPI.
/// </summary>
public sealed record DisplayMonitorInfo(
    string DeviceName,
    string FriendlyName,
    bool IsPrimary,
    PixelRect Bounds,
    PixelRect WorkArea,
    double DpiX,
    double DpiY)
{
    /// <summary>
    /// Effective DPI scale factor relative to the standard 96 DPI baseline.
    /// </summary>
    public double ScaleFactor => DpiX > 0 ? DpiX / 96.0 : 1.0;

    /// <summary>
    /// Logical width of the display in device-independent pixels.
    /// </summary>
    public int LogicalWidth => (int)Math.Round(Bounds.Width / ScaleFactor);

    /// <summary>
    /// Logical height of the display in device-independent pixels.
    /// </summary>
    public int LogicalHeight => (int)Math.Round(Bounds.Height / ScaleFactor);

    /// <summary>
    /// Human-readable display summary for UI indicators.
    /// </summary>
    public string Summary => $"{FriendlyName} • {Bounds.Width}×{Bounds.Height} • {(int)Math.Round(ScaleFactor * 100)}%";
}
