using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace Island.UI.Controls;

/// <summary>
/// Reusable elevated card container for ISLAND overview and module widgets.
/// </summary>
[ContentProperty(nameof(CardContent))]
public partial class WidgetCard : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(WidgetCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(WidgetCard), new PropertyMetadata(string.Empty, OnSubtitleChanged));

    public static readonly DependencyProperty HeaderAccessoryProperty =
        DependencyProperty.Register(nameof(HeaderAccessory), typeof(object), typeof(WidgetCard), new PropertyMetadata(null));

    public static readonly DependencyProperty CardContentProperty =
        DependencyProperty.Register(nameof(CardContent), typeof(object), typeof(WidgetCard), new PropertyMetadata(null));

    public static readonly DependencyProperty CardPaddingProperty =
        DependencyProperty.Register(nameof(CardPadding), typeof(Thickness), typeof(WidgetCard), new PropertyMetadata(new Thickness(14, 11, 14, 11)));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public object? HeaderAccessory
    {
        get => GetValue(HeaderAccessoryProperty);
        set => SetValue(HeaderAccessoryProperty, value);
    }

    public object? CardContent
    {
        get => GetValue(CardContentProperty);
        set => SetValue(CardContentProperty, value);
    }

    public Thickness CardPadding
    {
        get => (Thickness)GetValue(CardPaddingProperty);
        set => SetValue(CardPaddingProperty, value);
    }

    public WidgetCard()
    {
        InitializeComponent();
        SubtitleText.Visibility = Visibility.Collapsed;
    }

    private static void OnSubtitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is WidgetCard card)
        {
            card.SubtitleText.Visibility = string.IsNullOrWhiteSpace(e.NewValue as string)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }
}
