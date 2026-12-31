using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Island.Modules.QuickActions.ViewModels;

namespace Island.Modules.QuickActions.Views;

public partial class QuickActionsModuleView : UserControl
{
    private Slider? _draggingTrackSlider;

    public QuickActionsModuleView()
    {
        InitializeComponent();

        // Slider with IsMoveToPointEnabled=True handles PreviewMouseLeftButtonDown on track clicks,
        // so handledEventsToo: true is required to capture and support click-and-drag from anywhere on the track.
        var downHandler = new MouseButtonEventHandler(Slider_PreviewMouseLeftButtonDown);
        var upHandler = new MouseButtonEventHandler(Slider_PreviewMouseLeftButtonUp);
        VolumeSlider.AddHandler(PreviewMouseLeftButtonDownEvent, downHandler, handledEventsToo: true);
        VolumeSlider.AddHandler(PreviewMouseLeftButtonUpEvent, upHandler, handledEventsToo: true);
        BrightnessSlider.AddHandler(PreviewMouseLeftButtonDownEvent, downHandler, handledEventsToo: true);
        BrightnessSlider.AddHandler(PreviewMouseLeftButtonUpEvent, upHandler, handledEventsToo: true);
    }

    private void VolumeSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (DataContext is not QuickActionsModuleViewModel vm || !vm.IsAudioSupported || e.Delta == 0)
        {
            return;
        }

        var notches = e.Delta / 120.0;
        var step = notches > 0
            ? Math.Max(1, (int)Math.Round(notches * 2.0))
            : Math.Min(-1, (int)Math.Round(notches * 2.0));
        vm.StepVolume(step);
        e.Handled = true;
    }

    private void Slider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider slider || !slider.IsEnabled)
        {
            return;
        }

        if (e.OriginalSource is DependencyObject source && FindVisualAncestor<Thumb>(source) is not null)
        {
            return;
        }

        if (slider.Template?.FindName("PART_Track", slider) is not Track track)
        {
            return;
        }

        if (slider.CaptureMouse())
        {
            _draggingTrackSlider = slider;
        }

        SetSliderValueFromPoint(slider, track, e.GetPosition(track));
        e.Handled = true;
    }

    private void Slider_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not Slider slider || !ReferenceEquals(_draggingTrackSlider, slider))
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            ReleaseTrackDrag(slider);
            return;
        }

        if (slider.Template?.FindName("PART_Track", slider) is Track track)
        {
            SetSliderValueFromPoint(slider, track, e.GetPosition(track));
        }
    }

    private void Slider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is Slider slider && ReferenceEquals(_draggingTrackSlider, slider))
        {
            ReleaseTrackDrag(slider);
            e.Handled = true;
        }
    }

    private void Slider_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender is Slider slider && ReferenceEquals(_draggingTrackSlider, slider))
        {
            _draggingTrackSlider = null;
        }
    }

    private void ReleaseTrackDrag(Slider slider)
    {
        _draggingTrackSlider = null;
        if (slider.IsMouseCaptured)
        {
            slider.ReleaseMouseCapture();
        }
    }

    private static void SetSliderValueFromPoint(Slider slider, Track track, Point position)
    {
        var trackWidth = track.ActualWidth;
        if (trackWidth <= 0 || slider.Maximum <= slider.Minimum)
        {
            return;
        }

        var thumbWidth = track.Thumb?.ActualWidth ?? 0.0;
        var usableWidth = Math.Max(1.0, trackWidth - thumbWidth);
        var ratio = Math.Clamp((position.X - (thumbWidth * 0.5)) / usableWidth, 0.0, 1.0);
        if (track.IsDirectionReversed)
        {
            ratio = 1.0 - ratio;
        }

        var raw = slider.Minimum + (ratio * (slider.Maximum - slider.Minimum));
        var clamped = Math.Clamp(raw, slider.Minimum, slider.Maximum);
        if (slider.IsSnapToTickEnabled && slider.TickFrequency > 0)
        {
            var ticks = Math.Round((clamped - slider.Minimum) / slider.TickFrequency);
            clamped = Math.Clamp(slider.Minimum + (ticks * slider.TickFrequency), slider.Minimum, slider.Maximum);
        }

        slider.Value = clamped;
    }

    private static T? FindVisualAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        var cursor = current;
        while (cursor is not null)
        {
            if (cursor is T match)
            {
                return match;
            }

            cursor = VisualTreeHelper.GetParent(cursor);
        }

        return null;
    }
}
