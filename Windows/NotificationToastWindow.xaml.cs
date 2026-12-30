using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GamerCP.Windows;

public partial class NotificationToastWindow : Window
{
    private static readonly List<NotificationToastWindow> ActiveToasts = new();
    private readonly DispatcherTimer _closeTimer;
    private bool _isClosing;

    public NotificationToastWindow(string title, string message, string accentHex, int durationSeconds)
    {
        InitializeComponent();

        TitleText.Text = title;
        MessageText.Text = message;

        try
        {
            var accent = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(accentHex);
            AccentBar.Background = new SolidColorBrush(accent);
            CardBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x66, accent.R, accent.G, accent.B));
        }
        catch { }

        int clampedSeconds = Math.Clamp(durationSeconds, 1, 30);
        _closeTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(clampedSeconds)
        };
        _closeTimer.Tick += (_, _) => DismissWithFade();

        Loaded += OnToastLoaded;
        Closed += OnToastClosed;
    }

    public static void ShowToast(string title, string message, string accentHex = "#EF4444", int durationSeconds = 4)
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            // Keep at most 4 stacked toasts so notifications stay non-invasive
            while (ActiveToasts.Count >= 4)
            {
                var oldest = ActiveToasts[0];
                ActiveToasts.RemoveAt(0);
                try { oldest.Close(); } catch { }
            }

            var toast = new NotificationToastWindow(title, message, accentHex, durationSeconds);
            ActiveToasts.Add(toast);
            toast.Show();
        });
    }

    private void OnToastLoaded(object sender, RoutedEventArgs e)
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - ActualWidth - 8;

        double targetTop = ComputeTargetTop(work);
        Top = work.Bottom;
        Opacity = 0;

        var slide = new DoubleAnimation(work.Bottom, targetTop, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180));

        BeginAnimation(TopProperty, slide);
        BeginAnimation(OpacityProperty, fadeIn);
        _closeTimer.Start();
    }

    private double ComputeTargetTop(Rect work)
    {
        double stackOffset = 0;
        for (int i = ActiveToasts.Count - 1; i >= 0; i--)
        {
            var t = ActiveToasts[i];
            if (ReferenceEquals(t, this)) continue;
            stackOffset += (t.ActualHeight > 0 ? t.ActualHeight : 64) + 4;
        }
        return work.Bottom - (ActualHeight > 0 ? ActualHeight : 64) - 8 - stackOffset;
    }

    private void OnToastClosed(object? sender, EventArgs e)
    {
        _closeTimer.Stop();
        ActiveToasts.Remove(this);
        RepositionActiveToasts();
    }

    private static void RepositionActiveToasts()
    {
        var work = SystemParameters.WorkArea;
        double offset = 0;
        foreach (var t in ActiveToasts)
        {
            double h = t.ActualHeight > 0 ? t.ActualHeight : 64;
            double newTop = work.Bottom - h - 8 - offset;
            var anim = new DoubleAnimation(newTop, TimeSpan.FromMilliseconds(160));
            t.BeginAnimation(TopProperty, anim);
            offset += h + 4;
        }
    }

    private void DismissWithFade()
    {
        if (_isClosing) return;
        _isClosing = true;
        _closeTimer.Stop();

        var fadeOut = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(180));
        fadeOut.Completed += (_, _) =>
        {
            try { Close(); } catch { }
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => DismissWithFade();
}
