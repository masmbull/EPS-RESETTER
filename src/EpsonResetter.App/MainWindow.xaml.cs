using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using EpsonResetter.App.ViewModels;

namespace EpsonResetter.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ClampToWorkArea();
        DataContextChanged += OnDataContextChanged;
    }

    private void ClampToWorkArea()
    {
        // The main window was authored 1320x900; keep it usable on smaller laptops
        // by clamping to the current monitor's work area.
        var maxWidth = Math.Max(900, SystemParameters.WorkArea.Width);
        var maxHeight = Math.Max(560, SystemParameters.WorkArea.Height);

        if (Width > maxWidth)
        {
            Width = maxWidth;
        }

        if (Height > maxHeight)
        {
            Height = maxHeight;
        }

        if (MinWidth > maxWidth)
        {
            MinWidth = maxWidth;
        }

        if (MinHeight > maxHeight)
        {
            MinHeight = maxHeight;
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ShellViewModel previous)
        {
            previous.PropertyChanged -= OnShellPropertyChanged;
            previous.State.PropertyChanged -= OnStatePropertyChanged;
        }

        if (e.NewValue is ShellViewModel shell)
        {
            shell.PropertyChanged += OnShellPropertyChanged;
            shell.State.PropertyChanged += OnStatePropertyChanged;
        }
    }

    private void OnStatePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.IsScanning) && sender is AppState state)
        {
            OnScanningChanged(state.IsScanning);
        }
    }

    private void OnShellPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.CurrentPage))
        {
            AnimatePageIn();
        }
    }

    private void AnimatePageIn()
    {
        if (PageHost.Content is not FrameworkElement content)
        {
            return;
        }

        var slide = new DoubleAnimation
        {
            From = 20,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(320),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        var fade = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(260),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };

        var shrink = new DoubleAnimation
        {
            From = 0.96,
            To = 1,
            Duration = TimeSpan.FromMilliseconds(320),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        PageScale.CenterX = PageHost.ActualWidth / 2;
        PageScale.CenterY = PageHost.ActualHeight / 2;

        content.BeginAnimation(OpacityProperty, fade);
        PageTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        PageScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        PageScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
    }

    private void OnScanningChanged(bool isScanning)
    {
        var duration = TimeSpan.FromMilliseconds(isScanning ? 1300 : 180);

        var slide = new DoubleAnimation
        {
            From = -180,
            To = 320,
            Duration = duration,
            RepeatBehavior = isScanning ? RepeatBehavior.Forever : new RepeatBehavior(0)
        };

        var fade = new DoubleAnimation
        {
            From = isScanning ? 0 : 1,
            To = isScanning ? 1 : 0,
            Duration = TimeSpan.FromMilliseconds(180)
        };

        ProgressTrack.BeginAnimation(OpacityProperty, fade);
        ProgressSlide.BeginAnimation(TranslateTransform.XProperty, slide);
    }
}