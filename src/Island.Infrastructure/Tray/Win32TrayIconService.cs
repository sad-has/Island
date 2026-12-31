using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Island.Core.Interfaces;
using Island.Infrastructure.Interop;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Tray;

/// <summary>
/// Lightweight Win32 Shell_NotifyIcon implementation with zero WinForms dependencies.
/// </summary>
public sealed class Win32TrayIconService : ITrayIconService
{
    private const uint TrayIconId = 1001;
    private const int CallbackMessage = NativeMethods.WM_APP + 0x101;

    private readonly ILogger<Win32TrayIconService> _logger;
    private HwndSource? _hwndSource;
    private nint _ownerHwnd;
    private nint _hIcon;
    private uint _taskbarCreatedMsg;
    private string _tooltip = "ISLAND";
    private bool _added;
    private bool _disposed;

    public event EventHandler? LeftClicked;
    public event EventHandler? RightClicked;

    public Win32TrayIconService(ILogger<Win32TrayIconService> logger)
    {
        _logger = logger;
    }

    public void Initialize(nint ownerHwnd)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (ownerHwnd == nint.Zero)
        {
            throw new ArgumentException("Valid owner HWND is required.", nameof(ownerHwnd));
        }

        _ownerHwnd = ownerHwnd;
        _taskbarCreatedMsg = NativeMethods.RegisterWindowMessageW("TaskbarCreated");
        _hIcon = CreatePillTrayIcon();

        _hwndSource = HwndSource.FromHwnd(ownerHwnd);
        _hwndSource?.AddHook(WndProc);

        AddOrUpdateIcon();
    }

    public void UpdateTooltip(string tooltip)
    {
        _tooltip = string.IsNullOrWhiteSpace(tooltip) ? "ISLAND" : tooltip[..Math.Min(tooltip.Length, 127)];
        if (!_added || _ownerHwnd == nint.Zero)
        {
            return;
        }

        var data = CreateNotifyIconData(NativeMethods.NIF_TIP);
        NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
    }

    private void AddOrUpdateIcon()
    {
        if (_ownerHwnd == nint.Zero || _hIcon == nint.Zero)
        {
            return;
        }

        var data = CreateNotifyIconData(NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP);
        _added = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
        if (!_added)
        {
            _logger.LogWarning("Shell_NotifyIconW NIM_ADD failed.");
        }
    }

    private NativeMethods.NOTIFYICONDATAW CreateNotifyIconData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
        hWnd = _ownerHwnd,
        uID = TrayIconId,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _hIcon,
        szTip = _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty
    };

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg)
        {
            AddOrUpdateIcon();
            return nint.Zero;
        }

        if (msg == CallbackMessage)
        {
            var eventId = (int)(lParam & 0xFFFF);
            switch (eventId)
            {
                case NativeMethods.WM_LBUTTONUP:
                    LeftClicked?.Invoke(this, EventArgs.Empty);
                    handled = true;
                    break;
                case NativeMethods.WM_RBUTTONUP:
                case NativeMethods.WM_CONTEXTMENU:
                    RightClicked?.Invoke(this, EventArgs.Empty);
                    handled = true;
                    break;
            }
        }

        return nint.Zero;
    }

    /// <summary>
    /// Generates a crisp 32x32 ARGB system tray icon matching the official ISLAND vector mark
    /// inside a machined Graphite squircle tile with zero external runtime file dependencies.
    /// </summary>
    private static nint CreatePillTrayIcon()
    {
        const int size = 32;
        const string brandPathData =
            "M 18.43,3.37 Q 21.4,0.4 24.37,3.37 L 39.43,18.43 Q 42.4,21.4 39.43,24.37 L 24.37,39.43 Q 21.4,42.4 18.43,39.43 L 3.37,24.37 Q 0.4,21.4 3.37,18.43 Z " +
            "M 44.02,25.96 Q 47,23 49.97,25.97 L 69.42,45.42 Q 73.1,49.1 73.1,54.3 L 73.1,97.6 Q 73.1,105.6 65.1,105.6 L 51.4,105.6 Q 46.6,105.6 43.21,108.99 L 24.35,127.85 Q 23.4,128.8 22.06,128.8 L 21.94,128.8 Q 20.6,128.8 20.6,127.46 L 20.6,54.4 Q 20.6,49.2 24.29,45.54 Z " +
            "M 44.32,112.23 Q 47,109 51.2,109 L 68.3,109 Q 73.1,109 73.1,113.8 L 73.1,124 Q 73.1,128.8 68.3,128.8 L 33.4,128.8 Q 30.6,128.8 32.39,126.64 Z";

        var pixels = new int[size * size];

        try
        {
            var markGeometry = Geometry.Parse(brandPathData);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var bgBrush = new SolidColorBrush(Color.FromRgb(20, 24, 33));
                var rimPen = new Pen(new SolidColorBrush(Color.FromRgb(102, 115, 138)), 1.25);
                dc.DrawRoundedRectangle(bgBrush, rimPen, new Rect(1.5, 1.5, 29, 29), 7.5, 7.5);

                // Scale 74x130 mark into ~12x21px centered cleanly inside 32x32 squircle
                const double scale = 21.0 / 130.0;
                dc.PushTransform(new TranslateTransform(16.0 - (74.0 * scale * 0.5), 16.0 - (130.0 * scale * 0.5)));
                dc.PushTransform(new ScaleTransform(scale, scale));
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(245, 247, 252)), null, markGeometry);
                dc.Pop();
                dc.Pop();
            }

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            var bgra = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            bgra.CopyPixels(pixels, size * 4, 0);
        }
        catch
        {
            // Software SDF fallback if called outside a WPF rendering thread
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dist = SignedDistanceRoundedBox(x + 0.5, y + 0.5, 1.5, 1.5, 30.5, 30.5, 7.5);
                    if (dist <= 0.5)
                    {
                        var isBorder = dist > -1.4;
                        byte r = isBorder ? (byte)110 : (byte)20;
                        byte g = isBorder ? (byte)124 : (byte)24;
                        byte b = isBorder ? (byte)146 : (byte)33;
                        pixels[y * size + x] = (255 << 24) | (r << 16) | (g << 8) | b;
                    }
                }
            }
        }

        var header = new NativeMethods.BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
            biWidth = size,
            biHeight = -size, // Top-down DIB
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0
        };

        var screenDc = NativeMethods.CreateCompatibleDC(nint.Zero);
        var colorBitmap = NativeMethods.CreateDIBSection(screenDc, ref header, 0, out var bitsPtr, nint.Zero, 0);
        if (colorBitmap == nint.Zero || bitsPtr == nint.Zero)
        {
            if (colorBitmap != nint.Zero) NativeMethods.DeleteObject(colorBitmap);
            NativeMethods.DeleteDC(screenDc);
            return nint.Zero;
        }

        Marshal.Copy(pixels, 0, bitsPtr, pixels.Length);
        var maskBitmap = NativeMethods.CreateBitmap(size, size, 1, 1, nint.Zero);

        var iconInfo = new NativeMethods.ICONINFO
        {
            fIcon = true,
            hbmMask = maskBitmap,
            hbmColor = colorBitmap
        };

        var hIcon = NativeMethods.CreateIconIndirect(ref iconInfo);

        NativeMethods.DeleteObject(maskBitmap);
        NativeMethods.DeleteObject(colorBitmap);
        NativeMethods.DeleteDC(screenDc);

        return hIcon;
    }

    private static double SignedDistanceRoundedBox(double px, double py, double left, double top, double right, double bottom, double radius)
    {
        var cx = (left + right) * 0.5;
        var cy = (top + bottom) * 0.5;
        var halfW = (right - left) * 0.5 - radius;
        var halfH = (bottom - top) * 0.5 - radius;

        var dx = Math.Max(Math.Abs(px - cx) - halfW, 0.0);
        var dy = Math.Max(Math.Abs(py - cy) - halfH, 0.0);
        return Math.Sqrt(dx * dx + dy * dy) - radius;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;

        if (_added && _ownerHwnd != nint.Zero)
        {
            var data = CreateNotifyIconData(0);
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
            _added = false;
        }

        if (_hIcon != nint.Zero)
        {
            NativeMethods.DestroyIcon(_hIcon);
            _hIcon = nint.Zero;
        }

        _disposed = true;
    }
}
