using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Modules.Clipboard.Models;
using Island.Modules.Clipboard.Services;

namespace Island.Modules.Clipboard.ViewModels;

/// <summary>
/// ViewModel for the Clipboard history panel supporting search, pinning, re-copying, and privacy controls.
/// </summary>
public sealed partial class ClipboardModuleViewModel : ObservableObject, IDisposable
{
    private readonly IClipboardHistoryService _historyService;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _isPaused;

    [ObservableProperty]
    private bool _isPersistenceEnabled;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private string _emptyTitle = "Clipboard History Empty";

    [ObservableProperty]
    private string _emptyDescription = "Copy text or an image anywhere on Windows to capture it locally.";

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private string _statusBadge = "0 items";

    public ObservableCollection<ClipboardEntry> FilteredEntries { get; } = [];

    public ClipboardModuleViewModel(IClipboardHistoryService historyService)
    {
        _historyService = historyService;
        _historyService.HistoryChanged += OnHistoryChanged;
        Refresh();
    }

    partial void OnSearchQueryChanged(string value) => Refresh();

    [RelayCommand]
    private Task CopyEntryAsync(ClipboardEntry? entry) =>
        entry is null ? Task.CompletedTask : _historyService.CopyToClipboardAsync(entry);

    [RelayCommand]
    private Task TogglePinEntryAsync(ClipboardEntry? entry) =>
        entry is null ? Task.CompletedTask : _historyService.TogglePinAsync(entry.Id);

    [RelayCommand]
    private Task DeleteEntryAsync(ClipboardEntry? entry) =>
        entry is null ? Task.CompletedTask : _historyService.DeleteAsync(entry.Id);

    [RelayCommand]
    private Task ClearUnpinnedAsync() => _historyService.ClearUnpinnedAsync();

    [RelayCommand]
    private Task TogglePauseAsync() => _historyService.SetPausedAsync(!IsPaused);

    [RelayCommand]
    private Task TogglePersistenceAsync() => _historyService.SetPersistenceEnabledAsync(!IsPersistenceEnabled);

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Refresh();
            return;
        }

        dispatcher.BeginInvoke(Refresh);
    }

    private void Refresh()
    {
        IsPaused = _historyService.IsPaused;
        IsPersistenceEnabled = _historyService.IsPersistenceEnabled;
        HasError = !string.IsNullOrWhiteSpace(_historyService.LastError);
        ErrorMessage = _historyService.LastError ?? string.Empty;

        var all = _historyService.Entries;
        var query = SearchQuery.Trim();

        FilteredEntries.Clear();
        foreach (var item in all)
        {
            if (string.IsNullOrEmpty(query) ||
                item.PreviewText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (item.TextContent?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                FilteredEntries.Add(item);
            }
        }

        IsEmpty = FilteredEntries.Count == 0;
        if (IsEmpty)
        {
            EmptyTitle = string.IsNullOrEmpty(query) ? "Clipboard History Empty" : "No Matching Entries";
            EmptyDescription = string.IsNullOrEmpty(query)
                ? (IsPaused ? "Monitoring is paused. Resume monitoring to capture clipboard items." : "Copy text or an image anywhere on Windows to capture it locally.")
                : "Try a different search term or clear the filter.";
        }

        StatusBadge = IsPaused ? "Paused" : $"{all.Count} items";
    }

    public void Dispose()
    {
        _historyService.HistoryChanged -= OnHistoryChanged;
    }
}
