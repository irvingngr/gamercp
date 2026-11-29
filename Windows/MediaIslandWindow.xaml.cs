using System.Windows;
using System.Windows.Input;
using GamerCP.Models;
using GamerCP.Services;
using GamerCP.Services.Mods;

namespace GamerCP.Windows;

public partial class MediaIslandWindow : Window
{
    private readonly SmtcMediaService _mediaService = new();
    private WindowsModsSettings _settings = new();
    private MediaSessionSnapshot _lastSnap = new();
    private bool _clickThrough;

    public event Action<double, double>? PositionChanged;

    public MediaIslandWindow()
    {
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            ApplyWindowStyles();
            RestoreOrSnapPosition();
        };

        _mediaService.MediaUpdated += snap =>
        {
            Dispatcher.InvokeAsync(() => ApplyMediaSnapshot(snap));
        };
    }

    public void StartMod(WindowsModsSettings settings, bool clickThrough)
    {
        _settings = settings;
        _clickThrough = clickThrough;
        ApplySettings(settings, clickThrough);
        _mediaService.Start();
        if (!settings.IslandAutoHideWhenIdle)
            Show();
    }

    public void StopMod()
    {
        _mediaService.Stop();
        Hide();
    }

    public void ApplySettings(WindowsModsSettings settings, bool clickThrough)
    {
        _settings = settings;
        _clickThrough = clickThrough;
        Opacity = Math.Clamp(settings.IslandOpacity, 25, 100) / 100.0;
        ArtBorder.Visibility = settings.IslandShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;
        IslandPill.Cursor = clickThrough ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.SizeAll;

        ApplyWindowStyles();
        RestoreOrSnapPosition();

        if (settings.IslandMediaEnabled)
        {
            if (_lastSnap.HasSession || !settings.IslandAutoHideWhenIdle)
                Show();
            else
                Hide();
        }
    }

    private void ApplyWindowStyles()
    {
        AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: _clickThrough, noActivate: true);
    }

    private void ApplyMediaSnapshot(MediaSessionSnapshot snap)
    {
        _lastSnap = snap;
        if (!_settings.IslandMediaEnabled)
        {
            Hide();
            return;
        }

        if (!snap.HasSession && _settings.IslandAutoHideWhenIdle)
        {
            Hide();
            return;
        }

        if (!IsVisible)
        {
            Show();
            RestoreOrSnapPosition();
        }

        TrackTitleText.Text = string.IsNullOrWhiteSpace(snap.Title) ? "No media playing" : snap.Title;
        TrackArtistText.Text = string.IsNullOrWhiteSpace(snap.Artist) ? "Windows Media" : snap.Artist;
        AlbumArtImg.Source = snap.Thumbnail;

        PlayIconPath.Visibility = snap.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
        PauseIconPath.Visibility = snap.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        TrackProgressBar.Value = snap.Duration.TotalSeconds > 0
            ? Math.Clamp((snap.Position.TotalSeconds / snap.Duration.TotalSeconds) * 100.0, 0, 100)
            : 0;
    }

    public void RestoreOrSnapPosition()
    {
        double w = Width;
        double h = Height;
        double vLeft = SystemParameters.VirtualScreenLeft;
        double vTop = SystemParameters.VirtualScreenTop;
        double vRight = vLeft + SystemParameters.VirtualScreenWidth;
        double vBottom = vTop + SystemParameters.VirtualScreenHeight;

        if (_settings.IslandPosX >= 0 && _settings.IslandPosY >= 0)
        {
            // Clamp within visible virtual screen in case resolution or monitor setup changed
            Left = Math.Clamp(_settings.IslandPosX, vLeft + 4, Math.Max(vLeft + 4, vRight - w - 4));
            Top = Math.Clamp(_settings.IslandPosY, vTop + 4, Math.Max(vTop + 4, vBottom - h - 4));
            return;
        }

        SnapToPreset(_settings.IslandPosition);
    }

    public void ResetPosition()
    {
        _settings.IslandPosX = -1;
        _settings.IslandPosY = -1;
        SnapToPreset(_settings.IslandPosition);
        _settings.IslandPosX = Left;
        _settings.IslandPosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private void SnapToPreset(string preset)
    {
        var work = SystemParameters.WorkArea;
        double w = Width;
        double h = Height;

        switch (preset)
        {
            case "TaskbarLeft":
                Left = work.Left + 14;
                Top = work.Bottom - h - 8;
                break;
            case "TaskbarCenter":
                Left = work.Left + (work.Width - w) / 2.0;
                Top = work.Bottom - h - 8;
                break;
            case "TopCenter":
                Left = work.Left + (work.Width - w) / 2.0;
                Top = work.Top + 10;
                break;
            default: // TaskbarRight
                Left = work.Right - w - 14;
                Top = work.Bottom - h - 8;
                break;
        }
    }

    private void Island_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_clickThrough) return;
        // Do not start DragMove if user clicked directly on a Button or ProgressBar
        if (e.OriginalSource is FrameworkElement fe && IsInteractiveChild(fe)) return;
        try { DragMove(); } catch { }
    }

    private void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_clickThrough) return;
        _settings.IslandPosX = Left;
        _settings.IslandPosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private static bool IsInteractiveChild(DependencyObject? obj)
    {
        while (obj != null)
        {
            if (obj is System.Windows.Controls.Primitives.ButtonBase || obj is System.Windows.Controls.ProgressBar)
                return true;
            obj = System.Windows.Media.VisualTreeHelper.GetParent(obj);
        }
        return false;
    }

    private async void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaService.TogglePlayPauseAsync();
    }

    private async void Prev_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaService.PreviousAsync();
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaService.NextAsync();
    }

    private async void ProgressBar_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_clickThrough || _lastSnap.Duration <= TimeSpan.Zero || TrackProgressBar.ActualWidth <= 0) return;
        double ratio = Math.Clamp(e.GetPosition(TrackProgressBar).X / TrackProgressBar.ActualWidth, 0, 1);
        await _mediaService.SeekAsync(TimeSpan.FromSeconds(_lastSnap.Duration.TotalSeconds * ratio));
    }
}
