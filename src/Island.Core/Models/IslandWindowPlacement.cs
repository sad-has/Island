namespace Island.Core.Models;

/// <summary>
/// Target host window bounds computed for a specific monitor and DPI scale.
/// </summary>
public sealed record IslandWindowPlacement(
    int PhysicalX,
    int PhysicalY,
    int PhysicalWidth,
    int PhysicalHeight,
    double DipWidth,
    double DipHeight,
    double ScaleFactor);
