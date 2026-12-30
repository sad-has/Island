using Island.Core.Enums;
using Island.Core.Models;
using Island.Core.Services;
using Xunit;

namespace Island.Core.Tests;

public sealed class IslandPlacementCalculatorTests
{
    [Fact]
    public void Calculate_Primary1080pAt100Percent_CentersHorizontallyAndAppliesTopMargin()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY1",
            "Display 1 (Primary)",
            true,
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1032),
            96,
            96);
        var settings = IslandSettings.CreateDefault();

        var placement = IslandPlacementCalculator.Calculate(monitor, settings);

        var expectedWidth = (int)Math.Round(settings.ExpandedWidth + IslandPlacementCalculator.HorizontalPaddingDip * 2);
        var expectedHeight = (int)Math.Round(settings.ExpandedHeight + IslandPlacementCalculator.TopPaddingDip + IslandPlacementCalculator.BottomPaddingDip);

        Assert.Equal(expectedWidth, placement.PhysicalWidth);
        Assert.Equal(expectedHeight, placement.PhysicalHeight);
        Assert.Equal((1920 - expectedWidth) / 2, placement.PhysicalX);
        Assert.Equal((int)(settings.TopMargin - IslandPlacementCalculator.TopPaddingDip), placement.PhysicalY);
        Assert.Equal(1.0, placement.ScaleFactor);
    }

    [Fact]
    public void Calculate_HighDpiMonitorAt150Percent_ScalesPhysicalCoordinatesCorrectly()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY1",
            "Display 1 (Primary)",
            true,
            new PixelRect(0, 0, 3840, 2160),
            new PixelRect(0, 0, 3840, 2088),
            144,
            144);
        var settings = IslandSettings.CreateDefault();

        var placement = IslandPlacementCalculator.Calculate(monitor, settings);

        Assert.Equal(1.5, placement.ScaleFactor, precision: 3);
        var expectedPhysWidth = (int)Math.Round((settings.ExpandedWidth + IslandPlacementCalculator.HorizontalPaddingDip * 2) * 1.5);
        Assert.Equal(expectedPhysWidth, placement.PhysicalWidth);
        Assert.Equal((3840 - expectedPhysWidth) / 2, placement.PhysicalX);
    }

    [Fact]
    public void Calculate_SecondaryMonitorLeftOfPrimaryWithTopTaskbar_RespectsNegativeXAndWorkAreaTop()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY2",
            "Display 2",
            false,
            new PixelRect(-1920, 0, 1920, 1080),
            new PixelRect(-1920, 48, 1920, 1032),
            96,
            96);
        var settings = IslandSettings.CreateDefault();

        var placement = IslandPlacementCalculator.Calculate(monitor, settings);

        Assert.True(placement.PhysicalX < 0);
        Assert.Equal(-1920 + (1920 - placement.PhysicalWidth) / 2, placement.PhysicalX);
        Assert.Equal(48 + (int)settings.TopMargin - (int)IslandPlacementCalculator.TopPaddingDip, placement.PhysicalY);
    }

    [Fact]
    public void Calculate_TopLeftAndTopRightModes_AnchorToRespectingWorkAreaEdges()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY1",
            "Display 1 (Primary)",
            true,
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96,
            96);

        var leftSettings = IslandSettings.CreateDefault();
        leftSettings.PositionMode = IslandPositionMode.TopLeft;
        var leftPlacement = IslandPlacementCalculator.Calculate(monitor, leftSettings);
        Assert.Equal((int)(leftSettings.TopMargin - IslandPlacementCalculator.HorizontalPaddingDip), leftPlacement.PhysicalX);

        var rightSettings = IslandSettings.CreateDefault();
        rightSettings.PositionMode = IslandPositionMode.TopRight;
        var rightPlacement = IslandPlacementCalculator.Calculate(monitor, rightSettings);
        Assert.Equal(1920 - rightPlacement.PhysicalWidth - (int)rightSettings.TopMargin + (int)IslandPlacementCalculator.HorizontalPaddingDip, rightPlacement.PhysicalX);
    }

    [Fact]
    public void Calculate_SmallMonitorAt200PercentDpi_ClampsEnvelopeInsideWorkArea()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY2",
            "Compact Laptop",
            false,
            new PixelRect(0, 0, 1280, 720),
            new PixelRect(0, 0, 1280, 672),
            192,
            192);
        var settings = IslandSettings.CreateDefault();
        settings.ExpandedWidth = 760;
        settings.ExpandedHeight = 560;

        var placement = IslandPlacementCalculator.Calculate(monitor, settings);

        Assert.Equal(2.0, placement.ScaleFactor, precision: 3);
        Assert.True(placement.PhysicalWidth <= monitor.WorkArea.Width);
        Assert.True(placement.PhysicalHeight <= monitor.WorkArea.Height);
        Assert.True(placement.PhysicalX >= monitor.WorkArea.Left);
    }

    [Fact]
    public void Calculate_LeftDockedTaskbarAt125Percent_RespectsWorkAreaOffset()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY1",
            "Ultrawide",
            true,
            new PixelRect(0, 0, 2560, 1440),
            new PixelRect(80, 0, 2480, 1440),
            120,
            120);
        var settings = IslandSettings.CreateDefault();
        settings.PositionMode = IslandPositionMode.TopLeft;

        var placement = IslandPlacementCalculator.Calculate(monitor, settings);

        Assert.Equal(1.25, placement.ScaleFactor, precision: 3);
        var expectedX = 80 + (int)Math.Round(settings.TopMargin * 1.25) - (int)Math.Round(IslandPlacementCalculator.HorizontalPaddingDip * 1.25);
        Assert.Equal(expectedX, placement.PhysicalX);
    }

    [Fact]
    public void Calculate_AppleNotchStyle_PinsFlushToWorkAreaTopIgnoringTopMargin()
    {
        var monitor = new DisplayMonitorInfo(
            "\\\\.\\DISPLAY1",
            "Display 1 (Primary)",
            true,
            new PixelRect(0, 0, 1920, 1080),
            new PixelRect(0, 0, 1920, 1040),
            96,
            96);
        var settings = IslandSettings.CreateDefault();
        settings.IslandStyle = IslandStyleMode.AppleNotch;
        settings.TopMargin = 14;

        var placement = IslandPlacementCalculator.Calculate(monitor, settings);

        Assert.Equal(0, placement.PhysicalY);
        var expectedHeight = (int)Math.Round(settings.ExpandedHeight + IslandPlacementCalculator.BottomPaddingDip);
        Assert.Equal(expectedHeight, placement.PhysicalHeight);
    }
}
