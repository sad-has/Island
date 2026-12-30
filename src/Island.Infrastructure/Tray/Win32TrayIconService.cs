using System.Runtime.InteropServices;
using System.Windows.Interop;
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
    /// Generates a crisp 32x32 ARGB Horizon Pill tray icon (capsule + sapphire focus core + 3 equalizer bars)
    /// in memory with zero external runtime dependencies.
    /// </summary>
    private static nint CreatePillTrayIcon()
    {
        const int size = 32;
        var pixels = new int[size * size];

        // Pill bounds inside 32x32 canvas: x in [1.5..30.5], y in [8.5..23.5], corner radius = 7.5
        const double left = 1.5;
        const double right = 30.5;
        const double top = 8.5;
        const double bottom = 23.5;
        const double radius = 7.5;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var px = x + 0.5;
                var py = y + 0.5;
                var dist = SignedDistanceRoundedBox(px, py, left, top, right, bottom, radius);

                int argb = 0;
                if (dist <= 0.6)
                {
                    var alpha = dist <= -0.6 ? 1.0 : Math.Clamp(0.5 - dist / 1.2, 0.0, 1.0);
                    var isBorder = dist > -1.7;

                    // Obsidian glass body (#12161E) with crisp titanium-silver hairline (#DCE5F5)
                    byte r = isBorder ? (byte)220 : (byte)18;
                    byte g = isBorder ? (byte)229 : (byte)22;
                    byte b = isBorder ? (byte)245 : (byte)30;

                    if (!isBorder)
                    {
                        // Sapphire focus core orb on left
                        var dx = px - 8.5;
                        var dy = py - 16.0;
                        var dotDist = Math.Sqrt(dx * dx + dy * dy);
                        if (dotDist <= 2.7)
                        {
                            var coreHighlight = dotDist <= 1.2;
                            r = coreHighlight ? (byte)147 : (byte)91;
                            g = coreHighlight ? (byte)197 : (byte)141;
                            b = coreHighlight ? (byte)253 : (byte)239;
                        }
                        else if (IsInsideBar(px, py, 19.3, 16.0, 1.0, 2.5) ||
                                 IsInsideBar(px, py, 22.3, 16.0, 1.0, 4.3) ||
                                 IsInsideBar(px, py, 25.3, 16.0, 1.0, 3.0))
                        {
                            r = 147;
                            g = 197;
                            b = 253;
                        }
                    }

                    var aByte = (byte)Math.Round(alpha * 255);
                    argb = (aByte << 24) | (r << 16) | (g << 8) | b;
                }

                pixels[y * size + x] = argb;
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

    private static bool IsInsideBar(double px, double py, double cx, double cy, double halfW, double halfH) =>
        Math.Abs(px - cx) <= halfW && Math.Abs(py - cy) <= halfH;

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
