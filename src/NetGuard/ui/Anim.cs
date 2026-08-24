// ---------------------------------------------------------------------------
// NetGuard - Anim.cs  (Stage 12)
// Central animation helpers. Every motion in NetGuard goes through here so
// durations stay consistent with the per-Windows VisualProfile (AnimScale).
// All helpers are fire-and-forget and safe to call twice in a row.
// ---------------------------------------------------------------------------

using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace NetGuard.Ui
{
    public static class Anim
    {
        public static int ScaleMs(int baseMs, double animScale)
        {
            int v = (int)(baseMs * animScale);
            if (v < 60) v = 60;
            if (v > 500) v = 500;
            return v;
        }

        public static Duration Dur(int ms)
        {
            return new Duration(TimeSpan.FromMilliseconds(ms < 0 ? 0 : ms));
        }

        private static IEasingFunction Smooth()
        {
            CubicEase e = new CubicEase();
            e.EasingMode = EasingMode.EaseOut;
            return e;
        }

        private static IEasingFunction Pop()
        {
            QuinticEase e = new QuinticEase();
            e.EasingMode = EasingMode.EaseOut;
            return e;
        }

        public static void FadeIn(UIElement el, int ms, int delayMs)
        {
            if (el == null) return;
            el.BeginAnimation(UIElement.OpacityProperty, null);
            DoubleAnimation a = new DoubleAnimation(0.0, 1.0, Dur(ms));
            a.EasingFunction = Smooth();
            if (delayMs > 0)
            {
                a.BeginTime = TimeSpan.FromMilliseconds(delayMs);
                el.Opacity = 0.0;
            }
            el.BeginAnimation(UIElement.OpacityProperty, a);
        }

        public static void FadeOut(UIElement el, int ms, EventHandler whenDone)
        {
            if (el == null) { if (whenDone != null) whenDone(null, EventArgs.Empty); return; }
            DoubleAnimation a = new DoubleAnimation(el.Opacity, 0.0, Dur(ms));
            a.EasingFunction = Smooth();
            if (whenDone != null) a.Completed += whenDone;
            el.BeginAnimation(UIElement.OpacityProperty, a);
        }

        /// <summary>Animate a TranslateTransform child property (X or Y).</summary>
        public static void Slide(TranslateTransform t, bool xAxis, double from, double to, int ms, int delayMs)
        {
            if (t == null) return;
            DependencyProperty prop = xAxis ? TranslateTransform.XProperty : TranslateTransform.YProperty;
            t.BeginAnimation(prop, null);
            DoubleAnimation a = new DoubleAnimation(from, to, Dur(ms));
            a.EasingFunction = Pop();
            if (delayMs > 0) a.BeginTime = TimeSpan.FromMilliseconds(delayMs);
            t.BeginAnimation(prop, a);
        }

        /// <summary>Animate a ScaleTransform uniformly.</summary>
        public static void ScaleTo(ScaleTransform s, double from, double to, int ms, int delayMs)
        {
            if (s == null) return;
            DoubleAnimation a = new DoubleAnimation(from, to, Dur(ms));
            a.EasingFunction = Pop();
            if (delayMs > 0) a.BeginTime = TimeSpan.FromMilliseconds(delayMs);
            s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        /// <summary>Hover-pop used by buttons (assumes a ScaleTransform child).</summary>
        public static void HoverPop(UIElement el, double from, double to, int ms)
        {
            FrameworkElement fe = el as FrameworkElement;
            if (fe == null) return;
            ScaleTransform s = fe.RenderTransform as ScaleTransform;
            if (s == null) return;
            ScaleTo(s, from, to, ms, 0);
        }

        /// <summary>Horizontal error shake with auto-reset.</summary>
        public static void Shake(FrameworkElement el)
        {
            if (el == null) return;
            TranslateTransform t = el.RenderTransform as TranslateTransform;
            if (t == null) return;
            DoubleAnimationUsingKeyFrames kf = new DoubleAnimationUsingKeyFrames();
            kf.Duration = Dur(360);
            int[] offsets = new int[] { 0, 40, 90, 150, 210, 270, 330, 360 };
            double[] xs = new double[] { 0, -7, 6, -5, 4, -2, 1, 0 };
            for (int i = 0; i < xs.Length; i++)
            {
                kf.KeyFrames.Add(MakeFrame(offsets[i], xs[i]));
            }
            t.BeginAnimation(TranslateTransform.XProperty, kf);
        }

        private static DoubleKeyFrame MakeFrame(int ms, double x)
        {
            LinearDoubleKeyFrame f = new LinearDoubleKeyFrame();
            f.KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
            f.Value = x;
            return f;
        }

        /// <summary>Animate a SolidColorBrush color in place (returns the live brush).
        /// NOTE: brush stays unfreezable while animated - that is intentional.</summary>
        public static SolidColorBrush AnimBrush(Color from, Color to, int ms)
        {
            SolidColorBrush b = new SolidColorBrush(from);
            ColorAnimation ca = new ColorAnimation(from, to, Dur(ms));
            ca.EasingFunction = Smooth();
            b.BeginAnimation(SolidColorBrush.ColorProperty, ca);
            return b;
        }

        /// <summary>Glow fade for hover effects (shadow opacity).</summary>
        public static void Glow(DropShadowEffect fx, double from, double to, int ms)
        {
            if (fx == null) return;
            DoubleAnimation a = new DoubleAnimation(from, to, Dur(ms));
            a.EasingFunction = Smooth();
            fx.BeginAnimation(DropShadowEffect.OpacityProperty, a);
        }

        /// <summary>Endless rotation (busy ring). Returns the started animation.</summary>
        public static void SpinForever(RotateTransform rt)
        {
            if (rt == null) return;
            DoubleAnimation a = new DoubleAnimation();
            a.From = 0; a.To = 360;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(900));
            a.RepeatBehavior = RepeatBehavior.Forever;
            rt.BeginAnimation(RotateTransform.AngleProperty, a);
        }
    }
}
