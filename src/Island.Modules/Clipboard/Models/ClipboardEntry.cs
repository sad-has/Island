using System.IO;
using System.Windows.Media.Imaging;

namespace Island.Modules.Clipboard.Models;

public enum ClipboardEntryKind
{
    Text = 0,
    Image = 1
}

/// <summary>
/// Represents a captured text or image clipboard entry.
/// </summary>
public sealed class ClipboardEntry
{
    private BitmapSource? _thumbnailCache;

    public required string Id { get; init; }
    public required ClipboardEntryKind Kind { get; init; }
    public string? TextContent { get; init; }
    public string PreviewText { get; init; } = string.Empty;
    public byte[]? ImagePngBytes { get; init; }
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    public required string ContentHash { get; init; }
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
    public bool IsPinned { get; set; }

    public bool IsText => Kind == ClipboardEntryKind.Text;
    public bool IsImage => Kind == ClipboardEntryKind.Image;

    public string TimeLabel => CapturedAt.ToLocalTime().ToString("t");

    public string MetadataLabel => Kind == ClipboardEntryKind.Image
        ? $"Image • {ImageWidth}×{ImageHeight} • {TimeLabel}"
        : $"{TextContent?.Length ?? 0} chars • {TimeLabel}";

    public BitmapSource? ThumbnailImage
    {
        get
        {
            if (_thumbnailCache is not null || ImagePngBytes is not { Length: > 0 })
            {
                return _thumbnailCache;
            }

            try
            {
                using var ms = new MemoryStream(ImagePngBytes);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 140;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                _thumbnailCache = bmp;
            }
            catch
            {
                // Ignore corrupt image streams cleanly.
            }

            return _thumbnailCache;
        }
    }
}
