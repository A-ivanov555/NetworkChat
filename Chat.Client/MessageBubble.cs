using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Chat.Client;

public sealed class MessageBubble : Border
{
    public MessageBubble()
    {
        Loaded += (_, _) => AnimateOnce();
        DataContextChanged += (_, _) =>
        {
            // WPF может переиспользовать контейнер при прокрутке.
            BeginAnimation(OpacityProperty, null);
            RenderTransform = Transform.Identity;
            if (IsLoaded) AnimateOnce();
        };
    }

    private void AnimateOnce()
    {
        if (DataContext is not ChatLine { Mine: true, SentAtTicks: long start } line) return;
        line.SentAtTicks = null;
        if (!SystemParameters.ClientAreaAnimation || Environment.TickCount64 - start > 800) return;

        var lift = new TranslateTransform();
        var scale = new ScaleTransform();
        RenderTransformOrigin = new Point(1, 1);
        RenderTransform = new TransformGroup { Children = { scale, lift } };
        lift.BeginAnimation(TranslateTransform.YProperty, Ease(14, 0));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(0.965, 1));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(0.965, 1));
        BeginAnimation(OpacityProperty, Ease(0.30, 1));
    }

    private static DoubleAnimation Ease(double from, double to) =>
        new(from, to, TimeSpan.FromMilliseconds(190))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
}
