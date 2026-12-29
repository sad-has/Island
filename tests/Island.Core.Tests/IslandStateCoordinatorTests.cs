using Island.Core.Enums;
using Island.Core.Services;
using Xunit;

namespace Island.Core.Tests;

public sealed class IslandStateCoordinatorTests
{
    [Fact]
    public void InitialState_IsCollapsedAndUnpinned()
    {
        var coordinator = new IslandStateCoordinator();
        Assert.Equal(IslandVisualState.Collapsed, coordinator.CurrentState);
        Assert.False(coordinator.IsPinned);
    }

    [Fact]
    public void Collapse_WhenPinnedAndNotForced_RemainsExpanded()
    {
        var coordinator = new IslandStateCoordinator();
        coordinator.IsPinned = true;

        Assert.Equal(IslandVisualState.Expanded, coordinator.CurrentState);

        coordinator.Collapse(force: false);
        Assert.Equal(IslandVisualState.Expanded, coordinator.CurrentState);

        coordinator.Collapse(force: true);
        Assert.Equal(IslandVisualState.Collapsed, coordinator.CurrentState);
        Assert.False(coordinator.IsPinned);
    }

    [Fact]
    public void ActivityPresence_TransitionsBetweenCollapsedAndCompactActivityWithoutInterruptingExpanded()
    {
        var coordinator = new IslandStateCoordinator();

        coordinator.NotifyActivityPresenceChanged(true);
        Assert.Equal(IslandVisualState.CompactActivity, coordinator.CurrentState);

        coordinator.Expand();
        Assert.Equal(IslandVisualState.Expanded, coordinator.CurrentState);

        coordinator.Collapse(force: true);
        Assert.Equal(IslandVisualState.CompactActivity, coordinator.CurrentState);

        coordinator.NotifyActivityPresenceChanged(false);
        Assert.Equal(IslandVisualState.Collapsed, coordinator.CurrentState);
    }

    [Fact]
    public void ToggleExpanded_AlternatesStates()
    {
        var coordinator = new IslandStateCoordinator();

        coordinator.ToggleExpanded();
        Assert.Equal(IslandVisualState.Expanded, coordinator.CurrentState);

        coordinator.ToggleExpanded();
        Assert.Equal(IslandVisualState.Collapsed, coordinator.CurrentState);
    }
}
