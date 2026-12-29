using Island.Core.Enums;
using Island.Core.Models;

namespace Island.Core.Services;

/// <summary>
/// Pure geometry calculator determining physical pixel bounds and DPI dimensions for the host window.
/// </summary>
public static class IslandPlacementCalculator
{
    public const double HorizontalPaddingDip = 24.0;
    public const double TopPaddingDip = 8.0;
    public const double BottomPaddingDip = 28.0;

    /// <summary>
    /// Computes the exact physical-pixel host window envelope for the specified monitor and settings.
    /// </summary>
    public static IslandWindowPlacement Calculate(DisplayMonitorInfo monitor, IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(settings);

        var scale = monitor.ScaleFactor > 0 ? monitor.ScaleFactor : 1.0;

        var maxContentWidthDip = Math.Max(settings.CollapsedWidth, settings.ExpandedWidth);
        var maxContentHeightDip = Math.Max(settings.CollapsedHeight, settings.ExpandedHeight);

        var dipWidth = maxContentWidthDip + HorizontalPaddingDip * 2;
        var dipHeight = maxContentHeightDip + TopPaddingDip + BottomPaddingDip;

        var physicalWidth = Math.Max(1, (int)Math.Round(dipWidth * scale));
        var physicalHeight = Math.Max(1, (int)Math.Round(dipHeight * scale));
        var physicalTopMargin = (int)Math.Round(settings.TopMargin * scale);
        var physicalHorizPad = (int)Math.Round(HorizontalPaddingDip * scale);
        var physicalTopPad = (int)Math.Round(TopPaddingDip * scale);

        var workArea = monitor.WorkArea;
        var physicalX = settings.PositionMode switch
        {
            IslandPositionMode.TopLeft => workArea.Left + physicalTopMargin - physicalHorizPad,
            IslandPositionMode.TopRight => workArea.Right - physicalWidth - physicalTopMargin + physicalHorizPad,
            _ => workArea.Left + (workArea.Width - physicalWidth) / 2
        };

        var physicalY = workArea.Top + physicalTopMargin - physicalTopPad;

        if (physicalWidth <= workArea.Width)
        {
            var minX = workArea.Left - physicalHorizPad;
            var maxX = workArea.Right - physicalWidth + physicalHorizPad;
            physicalX = Math.Clamp(physicalX, minX, maxX);
        }

        return new IslandWindowPlacement(
            PhysicalX: physicalX,
            PhysicalY: physicalY,
            PhysicalWidth: physicalWidth,
            PhysicalHeight: physicalHeight,
            DipWidth: dipWidth,
            DipHeight: dipHeight,
            ScaleFactor: scale);
    }
}
