using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.Clipboard.Models;
using Microsoft.Extensions.Logging;

namespace Island.Modules.Clipboard.Services;

/// <summary>
/// Event-driven clipboard history listener using Win32 AddClipboardFormatListener with strict privacy defaults.
/// </summary>
public sealed class ClipboardHistoryService : IClipboardHistoryService
{
    private const int WmClipboardUpdate = 0x031D;
    private static readonly nint HwndMessage = new(-3);

    private static readonly string[] SensitiveExclusionFormats =
    [
        "ExcludeClipboardContentFromMonitorProcessing",
        "Clipboard Viewer Ignore"
    ];

    private readonly ISettingsService _settingsService;
    private readonly IClipboardStorageService _storage;
    private readonly ILogger<ClipboardHistoryService> _logger;
    private readonly Dispatcher? _staDispatcher;
    private readonly List<ClipboardEntry> _entries = [];
    private readonly Lock _gate = new();

    private HwndSource? _listenerHwndSource;
    private string? _suppressedHash;
    private DateTimeOffset _suppressedUntil;
    private bool _disposed;

    public IReadOnlyList<ClipboardEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return _entries.ToArray();
            }
        }
    }

    public bool IsPaused => _settingsService.Current.PauseClipboardMonitoring;
    public bool IsPersistenceEnabled => _settingsService.Current.PersistClipboardHistory;
    public string? LastError { get; private set; }

    public event EventHandler? HistoryChanged;

    public ClipboardHistoryService(
        ISettingsService settingsService,
        IClipboardStorageService storage,
        ILogger<ClipboardHistoryService> logger)
    {
        _settingsService = settingsService;
        _storage = storage;
        _logger = logger;
        _staDispatcher = Thread.CurrentThread.GetApartmentState() == ApartmentState.STA
            ? Dispatcher.CurrentDispatcher
            : null;
        _settingsService.SettingsChanged += OnSettingsChanged;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (IsPersistenceEnabled)
        {
            try
            {
                var loaded = await _storage.LoadAsync(_settingsService.Current.ClipboardCapacity, cancellationToken)
                    .ConfigureAwait(false);
                lock (_gate)
                {
                    _entries.Clear();
                    _entries.AddRange(loaded);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load persisted clipboard history.");
                LastError = $"Unable to read persisted history: {ex.Message}";
            }
        }

        await RunOnUiThreadAsync(() =>
        {
            if (_listenerHwndSource is not null || _disposed)
            {
                return;
            }

            var parameters = new HwndSourceParameters("ISLAND_ClipboardListener")
            {
                WindowStyle = 0,
                ExtendedWindowStyle = 0,
                ParentWindow = HwndMessage
            };

            _listenerHwndSource = new HwndSource(parameters);
            _listenerHwndSource.AddHook(WndProc);

            if (!AddClipboardFormatListener(_listenerHwndSource.Handle))
            {
                var error = Marshal.GetLastWin32Error();
                _logger.LogWarning("AddClipboardFormatListener failed with error {Error}.", error);
                LastError = $"Clipboard listener registration failed (error {error}).";
            }
        }).ConfigureAwait(false);

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task CopyToClipboardAsync(ClipboardEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        _suppressedHash = entry.ContentHash;
        _suppressedUntil = DateTimeOffset.UtcNow.AddSeconds(2);

        await RunOnUiThreadAsync(() =>
        {
            try
            {
                if (entry.Kind == ClipboardEntryKind.Text && entry.TextContent is not null)
                {
                    System.Windows.Clipboard.SetText(entry.TextContent);
                }
                else if (entry.Kind == ClipboardEntryKind.Image && entry.ImagePngBytes is { Length: > 0 })
                {
                    using var ms = new MemoryStream(entry.ImagePngBytes);
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    System.Windows.Clipboard.SetImage(bmp);
                }

                LastError = null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to write entry back to clipboard.");
                LastError = $"Could not copy entry: {ex.Message}";
            }
        }).ConfigureAwait(false);

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task TogglePinAsync(string id)
    {
        ClipboardEntry? updated = null;
        lock (_gate)
        {
            var found = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
            if (found is not null)
            {
                found.IsPinned = !found.IsPinned;
                SortEntries_NoLock();
                updated = found;
            }
        }

        if (updated is not null && IsPersistenceEnabled)
        {
            await _storage.UpsertAsync(updated).ConfigureAwait(false);
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeleteAsync(string id)
    {
        bool removed;
        lock (_gate)
        {
            removed = _entries.RemoveAll(e => string.Equals(e.Id, id, StringComparison.Ordinal)) > 0;
        }

        if (removed && IsPersistenceEnabled)
        {
            await _storage.DeleteAsync(id).ConfigureAwait(false);
        }

        if (removed)
        {
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task ClearUnpinnedAsync()
    {
        lock (_gate)
        {
            _entries.RemoveAll(e => !e.IsPinned);
        }

        if (IsPersistenceEnabled)
        {
            await _storage.ClearUnpinnedAsync().ConfigureAwait(false);
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetPausedAsync(bool paused)
    {
        var updated = _settingsService.Current.Clone();
        updated.PauseClipboardMonitoring = paused;
        await _settingsService.SaveAsync(updated).ConfigureAwait(false);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetPersistenceEnabledAsync(bool enabled)
    {
        var updated = _settingsService.Current.Clone();
        updated.PersistClipboardHistory = enabled;
        await _settingsService.SaveAsync(updated).ConfigureAwait(false);

        if (!enabled)
        {
            await _storage.WipeAllAsync().ConfigureAwait(false);
        }
        else
        {
            ClipboardEntry[] snapshot;
            lock (_gate)
            {
                snapshot = _entries.ToArray();
            }

            foreach (var entry in snapshot)
            {
                await _storage.UpsertAsync(entry).ConfigureAwait(false);
            }
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmClipboardUpdate)
        {
            _ = CaptureClipboardWithRetryAsync();
        }

        return nint.Zero;
    }

    private async Task CaptureClipboardWithRetryAsync()
    {
        if (IsPaused || _disposed)
        {
            return;
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                ClipboardEntry? captured = null;
                await RunOnUiThreadAsync(() => captured = TryCaptureOnUiThread()).ConfigureAwait(false);

                if (captured is null)
                {
                    return;
                }

                await AddOrPromoteEntryAsync(captured).ConfigureAwait(false);
                return;
            }
            catch (COMException) when (attempt < 2)
            {
                await Task.Delay(35).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Skipped clipboard capture on attempt {Attempt}.", attempt + 1);
                return;
            }
        }
    }

    private ClipboardEntry? TryCaptureOnUiThread()
    {
        if (IsPaused)
        {
            return null;
        }

        var dataObject = System.Windows.Clipboard.GetDataObject();
        if (dataObject is null)
        {
            return null;
        }

        foreach (var marker in SensitiveExclusionFormats)
        {
            if (dataObject.GetDataPresent(marker, autoConvert: false))
            {
                return null;
            }
        }

        if (dataObject.GetDataPresent("CanIncludeInClipboardHistory", autoConvert: false) &&
            dataObject.GetData("CanIncludeInClipboardHistory", autoConvert: false) is MemoryStream ms &&
            ms.Length >= 4)
        {
            var buf = ms.ToArray();
            if (BitConverter.ToInt32(buf, 0) == 0)
            {
                return null;
            }
        }

        if (System.Windows.Clipboard.ContainsText())
        {
            var text = System.Windows.Clipboard.GetText();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (text.Length > 65536)
            {
                text = text[..65536];
            }

            var hash = ComputeSha256(Encoding.UTF8.GetBytes(text));
            if (IsSuppressedHash(hash))
            {
                return null;
            }

            var collapsedPreview = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (collapsedPreview.Length > 140)
            {
                collapsedPreview = string.Concat(collapsedPreview.AsSpan(0, 137), "...");
            }

            return new ClipboardEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = ClipboardEntryKind.Text,
                TextContent = text,
                PreviewText = collapsedPreview,
                ContentHash = hash,
                CapturedAt = DateTimeOffset.UtcNow
            };
        }

        if (System.Windows.Clipboard.ContainsImage())
        {
            var source = System.Windows.Clipboard.GetImage();
            if (source is null)
            {
                return null;
            }

            var (pngBytes, width, height) = EncodeBoundedPng(source);
            if (pngBytes.Length == 0)
            {
                return null;
            }

            var hash = ComputeSha256(pngBytes);
            if (IsSuppressedHash(hash))
            {
                return null;
            }

            return new ClipboardEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = ClipboardEntryKind.Image,
                PreviewText = $"Image ({width}×{height})",
                ImagePngBytes = pngBytes,
                ImageWidth = width,
                ImageHeight = height,
                ContentHash = hash,
                CapturedAt = DateTimeOffset.UtcNow
            };
        }

        return null;
    }

    private bool IsSuppressedHash(string hash)
    {
        if (_suppressedHash is not null &&
            DateTimeOffset.UtcNow <= _suppressedUntil &&
            string.Equals(_suppressedHash, hash, StringComparison.Ordinal))
        {
            _suppressedHash = null;
            return true;
        }

        return false;
    }

    private async Task AddOrPromoteEntryAsync(ClipboardEntry incoming)
    {
        ClipboardEntry savedEntry;
        var removedIds = new List<string>();
        var capacity = _settingsService.Current.ClipboardCapacity;

        lock (_gate)
        {
            var existing = _entries.FirstOrDefault(e => string.Equals(e.ContentHash, incoming.ContentHash, StringComparison.Ordinal));
            if (existing is not null)
            {
                var updated = new ClipboardEntry
                {
                    Id = existing.Id,
                    Kind = incoming.Kind,
                    TextContent = incoming.TextContent,
                    PreviewText = incoming.PreviewText,
                    ImagePngBytes = incoming.ImagePngBytes,
                    ImageWidth = incoming.ImageWidth,
                    ImageHeight = incoming.ImageHeight,
                    ContentHash = incoming.ContentHash,
                    CapturedAt = DateTimeOffset.UtcNow,
                    IsPinned = existing.IsPinned
                };
                _entries.Remove(existing);
                _entries.Insert(0, updated);
                savedEntry = updated;
            }
            else
            {
                _entries.Insert(0, incoming);
                savedEntry = incoming;
            }

            SortEntries_NoLock();

            while (_entries.Count > capacity)
            {
                var victimIndex = _entries.FindLastIndex(e => !e.IsPinned);
                if (victimIndex < 0)
                {
                    break;
                }

                removedIds.Add(_entries[victimIndex].Id);
                _entries.RemoveAt(victimIndex);
            }
        }

        if (IsPersistenceEnabled)
        {
            await _storage.UpsertAsync(savedEntry).ConfigureAwait(false);
            foreach (var removedId in removedIds)
            {
                await _storage.DeleteAsync(removedId).ConfigureAwait(false);
            }
        }

        LastError = null;
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SortEntries_NoLock()
    {
        _entries.Sort(static (a, b) =>
        {
            var pinCompare = b.IsPinned.CompareTo(a.IsPinned);
            return pinCompare != 0 ? pinCompare : b.CapturedAt.CompareTo(a.CapturedAt);
        });
    }

    private static (byte[] PngBytes, int Width, int Height) EncodeBoundedPng(BitmapSource source)
    {
        var origW = source.PixelWidth;
        var origH = source.PixelHeight;
        BitmapSource toEncode = source;

        const int maxEdge = 1280;
        if (origW > maxEdge || origH > maxEdge)
        {
            var scale = Math.Min((double)maxEdge / origW, (double)maxEdge / origH);
            var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            scaled.Freeze();
            toEncode = scaled;
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(toEncode));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return (ms.ToArray(), origW, origH);
    }

    private static string ComputeSha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    private Task RunOnUiThreadAsync(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher ?? _staDispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }

    private void OnSettingsChanged(object? sender, IslandSettings e)
    {
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(nint hwnd);

    public void StopListening()
    {
        if (_listenerHwndSource is not { } source)
        {
            return;
        }

        var handle = source.Handle;
        void Cleanup()
        {
            if (handle != nint.Zero)
            {
                RemoveClipboardFormatListener(handle);
            }

            source.RemoveHook(WndProc);
            source.Dispose();
        }

        if (source.Dispatcher.CheckAccess())
        {
            Cleanup();
        }
        else
        {
            source.Dispatcher.BeginInvoke(Cleanup);
        }

        _listenerHwndSource = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settingsService.SettingsChanged -= OnSettingsChanged;
        StopListening();
    }
}
