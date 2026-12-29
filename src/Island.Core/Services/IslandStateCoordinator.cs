using Island.Core.Enums;
using Island.Core.Interfaces;

namespace Island.Core.Services;

/// <summary>
/// Manages state transitions between Collapsed, CompactActivity, and Expanded states.
/// </summary>
public sealed class IslandStateCoordinator : IIslandStateCoordinator
{
    private readonly Lock _gate = new();
    private IslandVisualState _currentState = IslandVisualState.Collapsed;
    private bool _isPinned;
    private bool _hasActiveActivity;
    private bool _lastExpandCausedByHover;

    public IslandVisualState CurrentState
    {
        get { lock (_gate) { return _currentState; } }
    }

    public bool IsPinned
    {
        get { lock (_gate) { return _isPinned; } }
        set
        {
            bool changed;
            bool shouldExpand = false;
            lock (_gate)
            {
                changed = _isPinned != value;
                _isPinned = value;
                if (value && _currentState != IslandVisualState.Expanded)
                {
                    shouldExpand = true;
                }
            }

            if (changed)
            {
                PinChanged?.Invoke(this, value);
            }

            if (shouldExpand)
            {
                Expand(causedByHover: false);
            }
        }
    }

    public bool LastExpandCausedByHover
    {
        get { lock (_gate) { return _lastExpandCausedByHover; } }
    }

    public event EventHandler<IslandVisualState>? StateChanged;
    public event EventHandler<bool>? PinChanged;

    public void Expand(bool causedByHover = false)
    {
        bool changed;
        lock (_gate)
        {
            _lastExpandCausedByHover = causedByHover;
            changed = _currentState != IslandVisualState.Expanded;
            _currentState = IslandVisualState.Expanded;
        }

        if (changed)
        {
            StateChanged?.Invoke(this, IslandVisualState.Expanded);
        }
    }

    public void Collapse(bool force = false)
    {
        IslandVisualState nextState;
        bool changed;
        bool pinCleared = false;
        lock (_gate)
        {
            if (_isPinned && !force)
            {
                return;
            }

            if (force && _isPinned)
            {
                _isPinned = false;
                pinCleared = true;
            }

            _lastExpandCausedByHover = false;
            nextState = _hasActiveActivity ? IslandVisualState.CompactActivity : IslandVisualState.Collapsed;
            changed = _currentState != nextState;
            _currentState = nextState;
        }

        if (pinCleared)
        {
            PinChanged?.Invoke(this, false);
        }

        if (changed)
        {
            StateChanged?.Invoke(this, nextState);
        }
    }

    public void ToggleExpanded()
    {
        bool isCurrentlyExpanded;
        lock (_gate)
        {
            isCurrentlyExpanded = _currentState == IslandVisualState.Expanded;
        }

        if (isCurrentlyExpanded)
        {
            Collapse(force: true);
        }
        else
        {
            Expand(causedByHover: false);
        }
    }

    public void NotifyActivityPresenceChanged(bool hasActiveActivity)
    {
        IslandVisualState? transitionTo = null;
        lock (_gate)
        {
            _hasActiveActivity = hasActiveActivity;
            if (_currentState != IslandVisualState.Expanded)
            {
                var desired = hasActiveActivity ? IslandVisualState.CompactActivity : IslandVisualState.Collapsed;
                if (_currentState != desired)
                {
                    _currentState = desired;
                    transitionTo = desired;
                }
            }
        }

        if (transitionTo.HasValue)
        {
            StateChanged?.Invoke(this, transitionTo.Value);
        }
    }
}
