using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;

namespace Island.Modules.QuickActions.Services;

public interface IScreenshotService
{
    Task<string?> CapturePrimaryMonitorAsync();
}

/// <summary>
/// Captures the primary display via native GDI BitBlt, copies to clipboard, saves PNG, and publishes a notification.
/// </summary>
public sealed class ScreenCaptureService : IScreenshotService
{
    private const int Srccopy = 0x00CC0020;

    private readonly IDisplayService _displayService;
    private readonly INotificationFeedService _notificationFeed;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<ScreenCaptureService> _logger;

    public ScreenCaptureService(
        IDisplayService displayService,
        INotificationFeedService notificationFeed,
        ISettingsService settingsService,
        ILogger<ScreenCaptureService> logger)
    {
        _displayService = displayService;
        _notificationFeed = notificationFeed;
        _settingsService = settingsService;
        _logger = logger;
    }

    public async Task<string?> CapturePrimaryMonitorAsync()
    {
        var monitor = _displayService.GetTargetMonitor(_settingsService.Current.TargetMonitorDeviceName);
        var bounds = monitor.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        string? savedPath = null;

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var screenDc = GetDC(nint.Zero);
            var memDc = CreateCompatibleDC(screenDc);
            var hBitmap = CreateCompatibleBitmap(screenDc, bounds.Width, bounds.Height);
            var oldBitmap = SelectObject(memDc, hBitmap);

            try
            {
                BitBlt(memDc, 0, 0, bounds.Width, bounds.Height, screenDc, bounds.Left, bounds.Top, Srccopy);
                var bmpSource = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    nint.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bmpSource.Freeze();

                System.Windows.Clipboard.SetImage(bmpSource);

                var picturesDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                var outputDir = Path.Combine(picturesDir, "ISLAND Screenshots");
                Directory.CreateDirectory(outputDir);
                savedPath = Path.Combine(outputDir, $"ISLAND_{DateTime.Now:yyyyMMdd_HHmmss}.png");

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmpSource));
                using var fs = File.Create(savedPath);
                encoder.Save(fs);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Screenshot capture failed.");
                savedPath = null;
            }
            finally
            {
                SelectObject(memDc, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(nint.Zero, screenDc);
            }
        });

        if (savedPath is not null)
        {
            _notificationFeed.Publish(
                new AppNotificationItem(
                    Id: Guid.NewGuid().ToString("N"),
                    AppName: "ISLAND",
                    Title: "Screenshot Captured",
                    Message: $"Copied to clipboard & saved to {Path.GetFileName(savedPath)}",
                    Timestamp: DateTimeOffset.UtcNow,
                    SourceModuleId: "quick-actions",
                    DeduplicationKey: $"shot:{savedPath}"),
                autoExpire: TimeSpan.FromSeconds(_settingsService.Current.NotificationDurationSeconds));
        }

        return savedPath;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleBitmap(nint hdc, int cx, int cy);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint h);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint ho);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(nint hdc, int x, int y, int cx, int cy, nint hdcSrc, int x1, int y1, int rop);
}
