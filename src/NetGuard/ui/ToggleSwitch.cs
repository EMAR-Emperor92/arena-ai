// ---------------------------------------------------------------------------
// NetGuard - ToggleSwitch.cs  (Stage 10)
// The star of the show: the per-app internet switch.
//   ON  (accent track)  -> internet connected
//   OFF (grey track)    -> internet cut
// - eased thumb slide + color morph
// - keyboard: Space / Enter toggles the focused switch
// - the visual state is ONLY driven by IsOn; a click merely raises the routed
//   Click event, so a failed firewall operation can never leave the UI lying.
// ---------------------------------------------------------------------------

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NetGuard.Core;

namespace NetGuard.Ui
{
    public class ToggleSwitch : ButtonBase
    {
        public const double TrackW = 52.0;
        public const double TrackH = 28.0;
        public const double ThumbD = 22.0;
        public const double ThumbMargin = 3.0;

        public static readonly DependencyProperty IsOnProperty =
            DependencyProperty.Register("IsOn", typeof(bool), typeof(ToggleSwitch),
                new FrameworkPropertyMetadata(false,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnIsOnChanged));

        public bool IsOn
        {
            get { return (bool)GetValue(IsOnProperty); }
            set { SetValue(IsOnProperty, value); }
        }

        public static double TravelDistance
        {
            get { return TrackW - ThumbD - ThumbMargin * 2; }
        }

        private readonly Border _track;
        private readonly Border _thumb;
        private readonly TranslateTransform _thumbX;
        private Palette _palette;
        private bool _animated;

        public ToggleSwitch()
        {
            Focusable = true;
            Cursor = Cursors.Hand;
            FlowDirection = FlowDirection.LeftToRight; // thumb motion stays universal inside RTL UIs
            SnapsToDevicePixels = true;
            Width = TrackW;
            Height = TrackH;

            Style style = new Style(typeof(ToggleSwitch));
            Trigger disabled = new Trigger();
            disabled.Property = IsEnabledProperty;
            disabled.Value = false;
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            style.Triggers.Add(disabled);
            Style = style;

            _track = new Border();
            _track.CornerRadius = new CornerRadius(TrackH / 2.0);
            _track.BorderThickness = new Thickness(1);
            _track.Background = Brushes.DarkGray;

            _thumbX = new TranslateTransform();
            _thumb = new Border();
            _thumb.Width = ThumbD;
            _thumb.Height = ThumbD;
            _thumb.CornerRadius = new CornerRadius(ThumbD / 2.0);
            _thumb.Background = Brushes.White;
            _thumb.RenderTransform = _thumbX;
            _thumb.VerticalAlignment = VerticalAlignment.Center;
            _thumb.HorizontalAlignment = HorizontalAlignment.Left;
            _thumb.Margin = new Thickness(ThumbMargin, 0, 0, 0);

            Grid g = new Grid();
            g.Children.Add(_track);
            g.Children.Add(_thumb);
            Content = g;

            Loaded += delegate { _animated = true; };
            KeyDown += OnSwitchKey;
        }

        /// <summary>Give the control its colors (re-called on theme/language change).</summary>
        public void ApplyPalette(Palette p)
        {
            _palette = p;
            RenderState(0);
        }

        private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ToggleSwitch s = (ToggleSwitch)d;
            s.RenderState(s._animated ? 170 : 0);
        }

        private void RenderState(int animMs)
        {
            bool on = IsOn;
            double target = on ? TravelDistance : 0;

            if (animMs > 0)
            {
                DoubleAnimation slide = new DoubleAnimation(target, Anim.Dur(animMs));
                QuinticEase q = new QuinticEase();
                q.EasingMode = EasingMode.EaseOut;
                slide.EasingFunction = q;
                _thumbX.BeginAnimation(TranslateTransform.XProperty, slide);
            }
            else
            {
                _thumbX.BeginAnimation(TranslateTransform.XProperty, null);
                _thumbX.X = target;
            }

            if (_palette == null) return;

            Color from;
            SolidColorBrush current = _track.Background as SolidColorBrush;
            from = current != null ? current.Color : ((SolidColorBrush)_palette.SwitchOff).Color;

            Color to = IsEnabled
                ? (on ? ((SolidColorBrush)_palette.SwitchOn).Color : ((SolidColorBrush)_palette.SwitchOff).Color)
                : ((SolidColorBrush)_palette.SwitchDisabledTint).Color;

            SolidColorBrush brush = new SolidColorBrush(from);
            if (animMs > 0)
            {
                ColorAnimation morph = new ColorAnimation(from, to, Anim.Dur(animMs));
                CubicEase c = new CubicEase();
                c.EasingMode = EasingMode.EaseOut;
                morph.EasingFunction = c;
                brush.BeginAnimation(SolidColorBrush.ColorProperty, morph);
            }
            else
            {
                brush.Color = to;
                brush.Freeze();
            }
            _track.Background = brush;
            _track.BorderBrush = _palette.CardStroke;
        }

        protected override void OnClick()
        {
            // base.OnClick raises the routed Click event exactly once; rows listen to that.
            base.OnClick();
        }

        private void OnSwitchKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (IsEnabled) OnClick();
            }
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            ScaleTransform s = EnsurePopTransform();
            Anim.ScaleTo(s, 1.0, 1.08, 110, 0);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            ScaleTransform s = RenderTransform as ScaleTransform;
            if (s != null) Anim.ScaleTo(s, 1.08, 1.0, 110, 0);
        }

        private ScaleTransform EnsurePopTransform()
        {
            ScaleTransform s = RenderTransform as ScaleTransform;
            if (s == null)
            {
                s = new ScaleTransform(1.0, 1.0);
                RenderTransform = s;
                RenderTransformOrigin = new Point(0.5, 0.5);
            }
            return s;
        }
    }
}
