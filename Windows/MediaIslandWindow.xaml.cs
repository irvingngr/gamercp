using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GamerCP.Models;
using GamerCP.Services;
using GamerCP.Services.Mods;

namespace GamerCP.Windows;

public partial class MediaIslandWindow : Window
{
    private readonly SmtcMediaService _mediaService = new();
    private readonly DispatcherTimer _topmostTimer;
    private WindowsModsSettings _settings = new();
    private MediaSessionSnapshot _lastSnap = new();
    private bool _clickThrough;
    private bool _hasPositioned;
    private bool _isScrubbing;
    private double _currentRatio;

    public event Action<double, double>? PositionChanged;

    public MediaIslandWindow()
    {
        InitializeComponent();

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _topmostTimer.Tick += (_, _) => AcrylicWindowHelper.EnsureAboveTaskbar(this);

        SourceInitialized += (_, _) =>
        {
            ApplyWindowStyles();
            if (!_hasPositioned)
                RestoreOrSnapPosition();
        };

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                AcrylicWindowHelper.EnsureAboveTaskbar(this);
                _topmostTimer.Start();
            }
            else
            {
                _topmostTimer.Stop();
            }
        };

        Closed += (_, _) => _topmostTimer.Stop();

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
        _topmostTimer.Stop();
        Hide();
    }

    public void ApplySettings(WindowsModsSettings settings, bool clickThrough)
    {
        _settings = settings;
        _clickThrough = clickThrough;
        Opacity = Math.Clamp(settings.IslandOpacity, 25, 100) / 100.0;
        ArtBorder.Visibility = settings.IslandShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;

        var dragCursor = clickThrough ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.SizeAll;
        DragHandleArea.Cursor = dragCursor;
        ArtBorder.Cursor = dragCursor;
        TrackInfoDragArea.Cursor = dragCursor;
        DragHandleArea.Opacity = clickThrough ? 0.25 : 0.90;
        SeekBarHitArea.Cursor = clickThrough ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;

        ApplyWindowStyles();
        if (!_hasPositioned)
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
            if (!_hasPositioned)
                RestoreOrSnapPosition();
        }

        TrackTitleText.Text = string.IsNullOrWhiteSpace(snap.Title) ? "No media playing" : snap.Title;
        TrackArtistText.Text = string.IsNullOrWhiteSpace(snap.Artist) ? "Windows Media" : snap.Artist;
        AlbumArtImg.Source = snap.Thumbnail;

        PlayIconPath.Visibility = snap.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
        PauseIconPath.Visibility = snap.IsPlaying ? Visibility.Visible : Visibility.Collapsed;

        if (!_isScrubbing)
        {
            double ratio = snap.Duration.TotalSeconds > 0
                ? Math.Clamp(snap.Position.TotalSeconds / snap.Duration.TotalSeconds, 0.0, 1.0)
                : 0.0;
            UpdateSeekBarVisual(ratio, snap.Position, snap.Duration);
        }
    }

    private void UpdateSeekBarVisual(double ratio, TimeSpan elapsed, TimeSpan duration)
    {
        _currentRatio = Math.Clamp(ratio, 0.0, 1.0);
        double trackW = SeekBarHitArea.ActualWidth;
        if (trackW > 1)
        {
            double x = trackW * _currentRatio;
            SeekFillBar.Width = x;
            SeekThumbTranslate.X = x - (SeekThumb.Width / 2.0);
        }

        TrackElapsedText.Text = FormatTime(elapsed);
        TrackDurationText.Text = FormatTime(duration);
    }

    private static string FormatTime(TimeSpan ts)
    {
        if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
    }

    public void RestoreOrSnapPosition()
    {
        double w = Width;
        double h = Height;
        double vLeft = SystemParameters.VirtualScreenLeft;
        double vTop = SystemParameters.VirtualScreenTop;
        double vRight = vLeft + SystemParameters.VirtualScreenWidth;
        double vBottom = vTop + SystemParameters.VirtualScreenHeight;

        bool isUnset = Math.Abs(_settings.IslandPosX + 1.0) < 0.01 && Math.Abs(_settings.IslandPosY + 1.0) < 0.01;
        if (!isUnset)
        {
            // Allow flush-to-edge placement (including drop-shadow overhang) without pushing away from edges
            Left = Math.Clamp(_settings.IslandPosX, vLeft - 12, Math.Max(vLeft - 12, vRight - w + 12));
            Top = Math.Clamp(_settings.IslandPosY, vTop - 12, Math.Max(vTop - 12, vBottom - h + 12));
            _hasPositioned = true;
            return;
        }

        SnapToPreset(_settings.IslandPosition);
        _hasPositioned = true;
    }

    public void ResetPosition()
    {
        _settings.IslandPosX = -1;
        _settings.IslandPosY = -1;
        SnapToPreset(_settings.IslandPosition);
        _settings.IslandPosX = Left;
        _settings.IslandPosY = Top;
        _hasPositioned = true;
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

    private void DragHandle_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_clickThrough)
            DragHandleArea.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 255, 255));
    }

    private void DragHandle_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        DragHandleArea.Background = System.Windows.Media.Brushes.Transparent;
    }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_clickThrough) return;
        e.Handled = true;
        try { DragMove(); } catch { }
        // DragMove() swallows WM_LBUTTONUP, so persist the exact final position immediately after it returns
        _hasPositioned = true;
        _settings.IslandPosX = Left;
        _settings.IslandPosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private void SeekBar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSeekBarVisual(_currentRatio, _lastSnap.Position, _lastSnap.Duration);
    }

    private void SeekBar_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_clickThrough) return;
        SeekThumbScale.ScaleX = 1.28;
        SeekThumbScale.ScaleY = 1.28;
    }

    private void SeekBar_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isScrubbing)
        {
            SeekThumbScale.ScaleX = 1.0;
            SeekThumbScale.ScaleY = 1.0;
        }
    }

    private void SeekBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_clickThrough || _lastSnap.Duration <= TimeSpan.Zero || SeekBarHitArea.ActualWidth <= 0) return;

        _isScrubbing = true;
        SeekBarHitArea.CaptureMouse();
        SeekThumbScale.ScaleX = 1.35;
        SeekThumbScale.ScaleY = 1.35;
        PreviewScrubAtPoint(e.GetPosition(SeekBarHitArea).X);
    }

    private void SeekBar_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isScrubbing) return;
        e.Handled = true;
        PreviewScrubAtPoint(e.GetPosition(SeekBarHitArea).X);
    }

    private async void SeekBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isScrubbing) return;
        e.Handled = true;
        _isScrubbing = false;
        SeekBarHitArea.ReleaseMouseCapture();

        double ratio = SeekBarHitArea.ActualWidth > 0
            ? Math.Clamp(e.GetPosition(SeekBarHitArea).X / SeekBarHitArea.ActualWidth, 0.0, 1.0)
            : _currentRatio;

        SeekThumbScale.ScaleX = SeekBarHitArea.IsMouseOver ? 1.28 : 1.0;
        SeekThumbScale.ScaleY = SeekBarHitArea.IsMouseOver ? 1.28 : 1.0;

        if (_lastSnap.Duration > TimeSpan.Zero)
        {
            var target = TimeSpan.FromSeconds(_lastSnap.Duration.TotalSeconds * ratio);
            UpdateSeekBarVisual(ratio, target, _lastSnap.Duration);
            await _mediaService.SeekAsync(target);
        }
    }

    private void PreviewScrubAtPoint(double localX)
    {
        if (SeekBarHitArea.ActualWidth <= 0 || _lastSnap.Duration <= TimeSpan.Zero) return;
        double ratio = Math.Clamp(localX / SeekBarHitArea.ActualWidth, 0.0, 1.0);
        var target = TimeSpan.FromSeconds(_lastSnap.Duration.TotalSeconds * ratio);
        UpdateSeekBarVisual(ratio, target, _lastSnap.Duration);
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
}
