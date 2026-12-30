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
        var workArea = monitor.WorkArea;
        var isNotch = settings.IslandStyle == IslandStyleMode.AppleNotch;

        var effectiveTopPadDip = isNotch ? 0.0 : TopPaddingDip;
        var effectiveTopMarginDip = isNotch ? 0.0 : Math.Max(0, settings.TopMargin);

        var maxContentWidthDip = Math.Max(settings.CollapsedWidth, settings.ExpandedWidth);
        var maxContentHeightDip = Math.Max(settings.CollapsedHeight, settings.ExpandedHeight);

        // On compact displays or high DPI scales, clamp envelope within available monitor work area.
        if (workArea.Width > 0)
        {
            var maxWorkWidthDip = Math.Max(120.0, (workArea.Width / scale) - (HorizontalPaddingDip * 2));
            maxContentWidthDip = Math.Min(maxContentWidthDip, maxWorkWidthDip);
        }

        if (workArea.Height > 0)
        {
            var maxWorkHeightDip = Math.Max(60.0, (workArea.Height / scale) - (effectiveTopPadDip + BottomPaddingDip + effectiveTopMarginDip));
            maxContentHeightDip = Math.Min(maxContentHeightDip, maxWorkHeightDip);
        }

        var dipWidth = maxContentWidthDip + HorizontalPaddingDip * 2;
        var dipHeight = maxContentHeightDip + effectiveTopPadDip + BottomPaddingDip;

        var physicalWidth = Math.Max(1, (int)Math.Round(dipWidth * scale));
        var physicalHeight = Math.Max(1, (int)Math.Round(dipHeight * scale));
        var physicalTopMargin = (int)Math.Round(effectiveTopMarginDip * scale);
        var physicalHorizPad = (int)Math.Round(HorizontalPaddingDip * scale);
        var physicalTopPad = (int)Math.Round(effectiveTopPadDip * scale);

        var physicalX = settings.PositionMode switch
        {
            IslandPositionMode.TopLeft => workArea.Left + physicalTopMargin - physicalHorizPad,
            IslandPositionMode.TopRight => workArea.Right - physicalWidth - physicalTopMargin + physicalHorizPad,
            _ => workArea.Left + (workArea.Width - physicalWidth) / 2
        };

        var physicalY = workArea.Top + physicalTopMargin - physicalTopPad;

        if (workArea.Width > 0 && physicalWidth <= workArea.Width + physicalHorizPad * 2)
        {
            var minX = workArea.Left - physicalHorizPad;
            var maxX = workArea.Right - physicalWidth + physicalHorizPad;
            if (minX <= maxX)
            {
                physicalX = Math.Clamp(physicalX, minX, maxX);
            }
        }

        if (workArea.Height > 0)
        {
            var minY = workArea.Top - physicalTopPad;
            var maxY = Math.Max(minY, workArea.Bottom - physicalHeight + (int)Math.Round(BottomPaddingDip * scale));
            physicalY = Math.Clamp(physicalY, minY, maxY);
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
