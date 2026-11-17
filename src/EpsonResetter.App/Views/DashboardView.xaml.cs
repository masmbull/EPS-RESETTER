using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EpsonResetter.App.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Resources["StatCards.Storyboard"] is Storyboard storyboard)
        {
            storyboard.Begin(this, true);
        }
    }

    private void StatCard_OnMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        => AnimateStatCard(sender, 1.035);

    private void StatCard_OnMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        => AnimateStatCard(sender, 1.0);

    private static void AnimateStatCard(object sender, double targetScale)
    {
        if (sender is not Border card || card.RenderTransform is not TransformGroup group)
        {
            return;
        }

        foreach (var transform in group.Children)
        {
            if (transform is not ScaleTransform scale)
            {
                continue;
            }

            var duration = TimeSpan.FromMilliseconds(170);
            var easing = new QuadraticEase { EasingMode = EasingMode.EaseOut };

            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(targetScale, duration) { EasingFunction = easing });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(targetScale, duration) { EasingFunction = easing });
        }
    }
}
