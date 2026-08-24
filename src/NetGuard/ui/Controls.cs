// ---------------------------------------------------------------------------
// NetGuard - Controls.cs
// Small reusable UI pieces: IconButton (caption/toolbar), BusyRing, Toast
// host and the animated confirmation modal.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using NetGuard.Core;

namespace NetGuard.Ui
{
    /// <summary>Borderless button that shows a vector icon + optional label.</summary>
    public class IconButton : Button
    {
        private readonly Path _icon;
        private readonly TextBlock _label;
        private readonly Border _shell;
        private Palette _palette;
        private readonly string _iconName;
        private readonly bool _danger;

        public IconButton(string iconName, double iconSize, string text, string tooltip, bool danger)
        {
            _iconName = iconName == null ? "" : iconName;
            _danger = danger;
            Focusable = true;
            Cursor = Cursors.Hand;

            _shell = new Border();
            _shell.CornerRadius = new CornerRadius(8);
            _shell.Padding = text == null ? new Thickness(8) : new Thickness(12, 7, 12, 7);
            _shell.Background = Brushes.Transparent;

            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;

            if (iconName != null)
            {
                _icon = Icons.Make(iconName, Brushes.Gray, iconSize);
                _icon.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(_icon);
            }
            else
            {
                _icon = null;
            }

            if (text != null)
            {
                _label = new TextBlock();
                _label.Text = text;
                _label.FontSize = 12.5;
                _label.FontWeight = FontWeights.SemiBold;
                _label.VerticalAlignment = VerticalAlignment.Center;
                _label.Margin = new Thickness(7, 0, 0, 0);
                sp.Children.Add(_label);
            }
            else
            {
                _label = null;
            }

            _shell.Child = sp;
            Content = _shell;

            if (tooltip != null) ToolTip = tooltip;

            MouseEnter += OnHoverIn;
            MouseLeave += OnHoverOut;
        }

        public void ApplyPalette(Palette p)
        {
            _palette = p;
            if (_icon != null)
            {
                _icon.Stroke = p.TextMain;
                _icon.Fill = p.TextMain;
            }
            if (_label != null) _label.Foreground = p.TextMain;
        }

        public void SetLabel(string text)
        {
            if (_label != null) _label.Text = text;
        }

        public void SetIconBrush(Brush b)
        {
            if (_icon != null)
            {
                _icon.Stroke = b;
                _icon.Fill = b;
            }
        }

        /// <summary>Replace the icon area (used for composite icons like max/restore).</summary>
        public void SetIconHost(UIElement host)
        {
            if (_shell != null) _shell.Child = host;
        }

        private void OnHoverIn(object sender, MouseEventArgs e)
        {
            if (_palette == null) return;
            Color to = _danger ? ((SolidColorBrush)_palette.CaptionClose).Color
                               : ((SolidColorBrush)_palette.CaptionHover).Color;
            SolidColorBrush from = _shell.Background as SolidColorBrush;
            Color c0 = from != null ? from.Color : Colors.Transparent;
            SolidColorBrush live = new SolidColorBrush(c0);
            ColorAnimation morph = new ColorAnimation(c0, to, Anim.Dur(110));
            live.BeginAnimation(SolidColorBrush.ColorProperty, morph);
            _shell.Background = live;
        }

        private void OnHoverOut(object sender, MouseEventArgs e)
        {
            if (_palette == null) return;
            SolidColorBrush from = _shell.Background as SolidColorBrush;
            Color c0 = from != null ? from.Color : Colors.Transparent;
            SolidColorBrush live = new SolidColorBrush(c0);
            ColorAnimation morph = new ColorAnimation(c0, Colors.Transparent, Anim.Dur(140));
            live.BeginAnimation(SolidColorBrush.ColorProperty, morph);
            _shell.Background = live;
        }
    }

    /// <summary>Spinning dashed circle used for "working..." states.</summary>
    public class BusyRing : Grid
    {
        private readonly RotateTransform _rot;

        public BusyRing(double size, Palette palette)
        {
            Width = size;
            Height = size;
            double stroke = Math.Max(2.0, size / 12.0);

            _rot = new RotateTransform(0, size / 2.0, size / 2.0);
            RenderTransform = _rot;

            Ellipse track = new Ellipse();
            track.Stroke = palette.CardStroke;
            track.StrokeThickness = stroke;
            Children.Add(track);

            Ellipse arc = new Ellipse();
            arc.Stroke = palette.Accent;
            arc.StrokeThickness = stroke;
            double circ = Math.PI * size;
            arc.StrokeDashArray = new DoubleCollection();
            arc.StrokeDashArray.Add(circ * 0.25);
            arc.StrokeDashArray.Add(circ * 0.75);
            arc.StrokeDashCap = PenLineCap.Round;
            Children.Add(arc);
        }

        public void Start()
        {
            Anim.SpinForever(_rot);
        }
    }

    /// <summary>Bottom-right toast notifications with slide+fade animation.</summary>
    public class ToastHost : Panel
    {
        private readonly List<Border> _toasts = new List<Border>();
        private readonly Panel _stack;

        public ToastHost()
        {
            _stack = new StackPanel();
            _stack.HorizontalAlignment = HorizontalAlignment.Right;
            _stack.VerticalAlignment = VerticalAlignment.Bottom;
            _stack.Margin = new Thickness(0, 0, 18, 18);
            Children.Add(_stack);
        }

        public void Show(string message, Palette palette, bool danger)
        {
            Border card = new Border();
            card.CornerRadius = new CornerRadius(10);
            card.Background = danger ? palette.PillBlockedBg : palette.CardBg;
            card.BorderBrush = danger ? palette.Danger : palette.Accent;
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(14, 10, 14, 10);
            card.Margin = new Thickness(0, 0, 0, 8);
            card.MaxWidth = 360;
            card.Opacity = 0.0;

            TranslateTransform slide = new TranslateTransform(30, 0);
            card.RenderTransform = slide;

            TextBlock tb = new TextBlock();
            tb.Text = message;
            tb.Foreground = palette.TextMain;
            tb.FontSize = 12.5;
            tb.TextWrapping = TextWrapping.Wrap;
            card.Child = tb;

            _toasts.Add(card);
            _stack.Children.Add(card);

            while (_toasts.Count > 3)
            {
                Border oldest = _toasts[0];
                _toasts.RemoveAt(0);
                _stack.Children.Remove(oldest);
            }

            Anim.FadeIn(card, 180, 0);
            Anim.Slide(slide, true, 30, 0, 220, 0);

            DispatcherTimer kill = new DispatcherTimer();
            kill.Interval = TimeSpan.FromMilliseconds(3400);
            kill.Tick += delegate
            {
                kill.Stop();
                Anim.FadeOut(card, 240, delegate
                {
                    _stack.Children.Remove(card);
                    _toasts.Remove(card);
                });
            };
            kill.Start();
        }
    }

    /// <summary>Animated confirm modal. answer(true|false) is invoked on click.</summary>
    public class ConfirmModal : Border
    {
        public ConfirmModal(string title, string body, Palette palette, string yesText, string noText, Action<bool> answer)
        {
            Background = new SolidColorBrush(Color.FromArgb(0x88, 0, 0, 0));
            Visibility = Visibility.Collapsed;

            ScaleTransform scale = new ScaleTransform(0.94, 0.94);
            RenderTransform = scale;

            Border card = new Border();
            card.Background = palette.CardBg;
            card.BorderBrush = palette.CardStroke;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(24);
            card.Width = 430;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;

            StackPanel sp = new StackPanel();

            TextBlock tbTitle = new TextBlock();
            tbTitle.Text = title;
            tbTitle.FontSize = 17;
            tbTitle.FontWeight = FontWeights.Bold;
            tbTitle.Foreground = palette.TextMain;
            tbTitle.Margin = new Thickness(0, 0, 0, 10);
            sp.Children.Add(tbTitle);

            TextBlock tbBody = new TextBlock();
            tbBody.Text = body;
            tbBody.FontSize = 13;
            tbBody.Foreground = palette.TextSub;
            tbBody.TextWrapping = TextWrapping.Wrap;
            tbBody.Margin = new Thickness(0, 0, 0, 20);
            sp.Children.Add(tbBody);

            Grid buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition());

            IconButton no = new IconButton("close", 15, noText, null, false);
            no.ApplyPalette(palette);
            no.HorizontalAlignment = HorizontalAlignment.Right;
            no.Click += delegate { answer(false); };
            Grid.SetColumn(no, 0);

            IconButton yes = new IconButton("power", 15, yesText, null, false);
            yes.ApplyPalette(palette);
            yes.Click += delegate { answer(true); };
            Grid.SetColumn(yes, 1);

            buttons.Children.Add(no);
            buttons.Children.Add(yes);
            sp.Children.Add(buttons);

            card.Child = sp;
            Child = card;
        }

        public void Open()
        {
            Visibility = Visibility.Visible;
            Opacity = 0;
            Anim.FadeIn(this, 140, 0);
        }

        public void CloseAnimated()
        {
            Anim.FadeOut(this, 120, delegate { Visibility = Visibility.Collapsed; });
        }
    }
}
