using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace ArenaGameManager.Controls;

/// <summary>
/// Animated on/off switch used for the "internet access" toggle.
/// ON  (green) = internet allowed.
/// OFF (red)   = internet blocked via Windows Firewall.
/// </summary>
public class ToggleSwitch : ContentControl
{
    public static readonly DependencyProperty IsOnProperty =
        DependencyProperty.Register(
            nameof(IsOn),
            typeof(bool),
            typeof(ToggleSwitch),
            new PropertyMetadata(true, (d, _) => ((ToggleSwitch)d).AnimateTo(((ToggleSwitch)d).IsOn)));

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    public event EventHandler<bool>? Toggled;

    private static readonly Color OnColor = Color.FromRgb(0x22, 0xC5, 0x5E);
    private static readonly Color OffColor = Color.FromRgb(0xEF, 0x44, 0x44);

    private const double TrackW = 52;
    private const double TrackH = 28;
    private const double ThumbD = 22;
    private const double Pad = 3;

    private readonly Border _thumb;
    private readonly SolidColorBrush _trackBrush;

    public ToggleSwitch()
    {
        Width = TrackW;
        Height = TrackH;
        Cursor = Cursors.Hand;
        Focusable = false;
        ToolTip = "روشن = دسترسی آزاد به اینترنت   •   خاموش = مسدودسازی اینترنت (فایروال ویندوز)";

        _trackBrush = new SolidColorBrush(IsOn ? OnColor : OffColor);

        var track = new Border
        {
            CornerRadius = new CornerRadius(TrackH / 2),
            Background = _trackBrush,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x42, 0x58)),
            BorderThickness = new Thickness(1)
        };

        _thumb = new Border
        {
            Width = ThumbD,
            Height = ThumbD,
            CornerRadius = new CornerRadius(ThumbD / 2),
            Background = Brushes.White,
            Effect = new DropShadowEffect
            {
                BlurRadius = 6,
                ShadowDepth = 1,
                Opacity = 0.35,
                Color = Colors.Black
            }
        };

        var canvas = new Canvas { Width = TrackW, Height = TrackH };
        Canvas.SetTop(_thumb, Pad);
        Canvas.SetLeft(_thumb, ThumbLeft(IsOn));
        canvas.Children.Add(_thumb);

        var grid = new Grid();
        grid.Children.Add(track);
        grid.Children.Add(canvas);

        Content = grid;
    }

    private static double ThumbLeft(bool on) => on ? TrackW - ThumbD - Pad : Pad;

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        e.Handled = true;

        var newOn = !IsOn;
        IsOn = newOn; // animates via the property-changed callback
        Toggled?.Invoke(this, newOn);
    }

    private void AnimateTo(bool on)
    {
        if (_thumb is null) return;

        var move = new DoubleAnimation(ThumbLeft(on), TimeSpan.FromMilliseconds(190))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        _thumb.BeginAnimation(Canvas.LeftProperty, move);

        var color = new ColorAnimation(on ? OnColor : OffColor, TimeSpan.FromMilliseconds(190));
        _trackBrush.BeginAnimation(SolidColorBrush.ColorProperty, color);
    }
}
