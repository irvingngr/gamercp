using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media;
using GamerCP.Models;
using GamerCP.Services;
using GamerCP.Services.Mods;

namespace GamerCP.Windows;

public partial class MediaIslandWindow : Window
{
    private const double BasePillWidth = 358.0;
    private static readonly TimeSpan IdleAutoHideGrace = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan BufferTitleHoldGrace = TimeSpan.FromSeconds(8);

    private readonly SmtcMediaService _mediaService = new();
    private readonly DispatcherTimer _topmostTimer;
    private WindowsModsSettings _settings = new();
    private MediaSessionSnapshot _lastSnap = new();
    private bool _clickThrough;
    private bool _hasPositioned;
    private bool _isScrubbing;
    private double _currentRatio;
    private DateTime _lastActiveMediaUtc = DateTime.MinValue;
    private DateTime _lastSessionUtc = DateTime.MinValue;

    private ImageSource? _lastColoredThumb;
    private System.Windows.Media.Color _cachedAccent = System.Windows.Media.Color.FromRgb(56, 189, 248);
    private System.Windows.Media.Color _cachedBgDark = System.Windows.Media.Color.FromRgb(10, 19, 36);
    private System.Windows.Media.Color _themeAccent = System.Windows.Media.Color.FromRgb(56, 189, 248);
    private System.Windows.Media.Color _themeBgDark = System.Windows.Media.Color.FromRgb(10, 19, 36);
    private System.Windows.Media.Color _currentAccent = System.Windows.Media.Color.FromRgb(56, 189, 248);
    private bool _isLiquidGlass;

    public event Action<double, double>? PositionChanged;
    public event Action? OpenSettingsRequested;

    public void SetThemeColors(System.Windows.Media.Color accent, System.Windows.Media.Color bgDark, bool isLiquidGlass = false)
    {
        _themeAccent = accent;
        _themeBgDark = bgDark;
        _isLiquidGlass = isLiquidGlass;
        ApplyDynamicPalette(_lastSnap.Thumbnail);
    }

    public MediaIslandWindow()
    {
        InitializeComponent();

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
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
        _lastActiveMediaUtc = DateTime.MinValue;
        _lastSessionUtc = DateTime.MinValue;
        Hide();
    }

    public void ApplySettings(WindowsModsSettings settings, bool clickThrough)
    {
        _settings = settings;
        _clickThrough = clickThrough;
        Opacity = Math.Clamp(settings.IslandOpacity, 25, 100) / 100.0;
        AlbumBackdropContainer.Visibility = settings.IslandShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;

        // Swap the drag grip dots for a clean padlock icon (and hide Settings gear) when Click-Through is active
        DragHandleArea.Visibility = clickThrough ? Visibility.Collapsed : Visibility.Visible;
        LockIconIndicator.Visibility = clickThrough ? Visibility.Visible : Visibility.Collapsed;
        SettingsBtn.Visibility = clickThrough ? Visibility.Collapsed : Visibility.Visible;

        var dragCursor = clickThrough ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.SizeAll;
        DragHandleArea.Cursor = dragCursor;
        TrackInfoDragArea.Cursor = dragCursor;
        SeekBarHitArea.Cursor = clickThrough ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;

        ApplyDynamicPalette(_lastSnap.Thumbnail);
        ApplyWindowStyles();

        bool isUnset = Math.Abs(_settings.IslandPosX + 1.0) < 0.01 && Math.Abs(_settings.IslandPosY + 1.0) < 0.01;
        if (!_hasPositioned || isUnset)
            RestoreOrSnapPosition();

        if (settings.IslandMediaEnabled)
        {
            bool withinGrace = _lastActiveMediaUtc != DateTime.MinValue &&
                               (DateTime.UtcNow - _lastActiveMediaUtc) < IdleAutoHideGrace;
            if ((_lastSnap.HasSession && _lastSnap.IsPlaying) || withinGrace || !settings.IslandAutoHideWhenIdle)
                Show();
            else
                Hide();
        }
    }

    private void PillClipHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = PillClipHost.ActualWidth;
        double h = PillClipHost.ActualHeight;
        if (w <= 0 || h <= 0) return;
        double r = h / 2.0; // True capsule / pill radius
        var clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
        clip.Freeze();
        PillClipHost.Clip = clip;
    }

    private void ApplyWindowStyles()
    {
        AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: _clickThrough, noActivate: true);
    }

    private void ApplyMediaSnapshot(MediaSessionSnapshot snap)
    {
        if (!_settings.IslandMediaEnabled)
        {
            _lastSnap = snap;
            Hide();
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (snap.HasSession)
            _lastSessionUtc = now;

        bool isPlayingNow = snap.HasSession && snap.IsPlaying;
        if (isPlayingNow)
            _lastActiveMediaUtc = now;

        if (_settings.IslandAutoHideWhenIdle)
        {
            // Wait at least 60 seconds after playback stops/buffers before considering the player idle
            bool withinGrace = _lastActiveMediaUtc != DateTime.MinValue &&
                               (now - _lastActiveMediaUtc) < IdleAutoHideGrace;
            if (!isPlayingNow && !withinGrace)
            {
                _lastSnap = snap;
                Hide();
                return;
            }
        }

        if (!IsVisible)
        {
            Show();
            if (!_hasPositioned)
                RestoreOrSnapPosition();
        }

        // During a brief browser buffering / track-switch drop (< 8s), keep the previous track info visible
        if (!snap.HasSession && _lastSessionUtc != DateTime.MinValue && (now - _lastSessionUtc) < BufferTitleHoldGrace)
        {
            PlayIconPath.Visibility = Visibility.Visible;
            PauseIconPath.Visibility = Visibility.Collapsed;
            return;
        }

        _lastSnap = snap;

        TrackTitleText.Text = string.IsNullOrWhiteSpace(snap.Title) ? "No media playing" : snap.Title;
        TrackArtistText.Text = string.IsNullOrWhiteSpace(snap.Artist) ? "Windows Media" : snap.Artist;

        bool hasThumb = snap.Thumbnail != null;
        AlbumArtBgImg.Source = snap.Thumbnail;
        AlbumArtBgImg.Visibility = hasThumb ? Visibility.Visible : Visibility.Collapsed;

        ApplyDynamicPalette(snap.Thumbnail);

        PlayIconPath.Visibility = snap.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
        PauseIconPath.Visibility = snap.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        UpdateRepeatShuffleState(snap);

        if (!_isScrubbing)
        {
            double ratio = snap.Duration.TotalSeconds > 0
                ? Math.Clamp(snap.Position.TotalSeconds / snap.Duration.TotalSeconds, 0.0, 1.0)
                : 0.0;
            UpdateSeekBarVisual(ratio, snap.Position, snap.Duration);
        }
    }

    /// <summary>
    /// Extracts the dominant vibrant palette from the active album artwork (when playing with IslandDynamicAlbumColor enabled)
    /// and tints the pill background, border, play button, seekbar fill, and thumb glow.
    /// When idle or without album art, applies Gamer CP's active Crystal Appearance / Windows Accent theme color.
    /// </summary>
    private void ApplyDynamicPalette(ImageSource? thumb)
    {
        System.Windows.Media.Color accent = _themeAccent;
        System.Windows.Media.Color bgDark = _themeBgDark;

        if (_settings.IslandDynamicAlbumColor && _lastSnap.HasSession && thumb is BitmapSource bmp)
        {
            if (!ReferenceEquals(thumb, _lastColoredThumb))
            {
                (_cachedAccent, _cachedBgDark) = ExtractAlbumPalette(bmp);
                _lastColoredThumb = thumb;
            }
            accent = _cachedAccent;
            bgDark = _cachedBgDark;
        }

        var bgMid = System.Windows.Media.Color.FromArgb(
            0xDE,
            (byte)Math.Min(255, bgDark.R + 12),
            (byte)Math.Min(255, bgDark.G + 12),
            (byte)Math.Min(255, bgDark.B + 14));
        var bgEdge = System.Windows.Media.Color.FromArgb(0xE6, bgDark.R, bgDark.G, bgDark.B);

        IslandPill.Background = new LinearGradientBrush(bgEdge, bgMid, 0);
        if (_isLiquidGlass)
        {
            LiquidGlassSheen.Visibility = Visibility.Visible;
            var rimBrush = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 1) };
            rimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), 0.0));
            rimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x88, 0xA5, 0xF3, 0xFC), 0.25));
            rimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x40, 0xCB, 0xD5, 0xE1), 0.50));
            rimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x74, 0xC4, 0xB5, 0xFD), 0.78));
            rimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0xCE, 0xFF, 0xFF, 0xFF), 1.0));
            IslandPill.BorderBrush = rimBrush;
        }
        else
        {
            LiquidGlassSheen.Visibility = Visibility.Collapsed;
            IslandPill.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x96, accent.R, accent.G, accent.B));
        }

        // Scrim harmonizes with album dark tone so white text stays crisp
        var scrimBrush = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 0) };
        scrimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x92, bgDark.R, bgDark.G, bgDark.B), 0.0));
        scrimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x4A, bgDark.R, bgDark.G, bgDark.B), 0.45));
        scrimBrush.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x96, bgDark.R, bgDark.G, bgDark.B), 1.0));
        BackdropScrim.Background = scrimBrush;

        // Play button accent tint
        var playTop = System.Windows.Media.Color.FromArgb(
            0xE6,
            (byte)Math.Min(255, accent.R + 18),
            (byte)Math.Min(255, accent.G + 18),
            (byte)Math.Min(255, accent.B + 18));
        var playBot = System.Windows.Media.Color.FromArgb(
            0xEB,
            (byte)(accent.R * 0.72),
            (byte)(accent.G * 0.72),
            (byte)(accent.B * 0.72));
        QuickPlayBtn.Background = new LinearGradientBrush(playTop, playBot, 90);
        QuickPlayBtn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB0, accent.R, accent.G, accent.B));

        // Seekbar fill & thumb accent
        var accentBrush = new SolidColorBrush(accent);
        SeekFillBar.Background = accentBrush;
        SeekThumb.Stroke = accentBrush;
        SeekThumbGlow.Color = accent;

        _currentAccent = accent;
        UpdateRepeatShuffleVisuals(_currentAccent);
    }

    private static (System.Windows.Media.Color Accent, System.Windows.Media.Color BgDark) ExtractAlbumPalette(BitmapSource source)
    {
        var defaultAccent = System.Windows.Media.Color.FromRgb(56, 189, 248);
        var defaultBg = System.Windows.Media.Color.FromRgb(10, 19, 36);

        try
        {
            BitmapSource bmp = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            int w = bmp.PixelWidth;
            int h = bmp.PixelHeight;
            if (w <= 0 || h <= 0) return (defaultAccent, defaultBg);

            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            bmp.CopyPixels(pixels, stride, 0);

            double sumR = 0, sumG = 0, sumB = 0, totalW = 0;
            int stepY = Math.Max(1, h / 24);
            int stepX = Math.Max(1, w / 24);

            for (int y = 0; y < h; y += stepY)
            {
                int rowOffset = y * stride;
                for (int x = 0; x < w; x += stepX)
                {
                    int idx = rowOffset + x * 4;
                    byte b = pixels[idx];
                    byte g = pixels[idx + 1];
                    byte r = pixels[idx + 2];
                    byte a = pixels[idx + 3];
                    if (a < 128) continue;

                    double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
                    double max = Math.Max(rf, Math.Max(gf, bf));
                    double min = Math.Min(rf, Math.Min(gf, bf));
                    double sat = max > 0.001 ? (max - min) / max : 0.0;

                    // Favor vivid mid-to-bright hues; down-weight near-black & washed-out near-white
                    if (max < 0.12) continue;
                    double weight = 0.18 + (sat * sat * 4.5);
                    if (max > 0.92 && sat < 0.18) weight *= 0.25;

                    sumR += r * weight;
                    sumG += g * weight;
                    sumB += b * weight;
                    totalW += weight;
                }
            }

            if (totalW < 0.01) return (defaultAccent, defaultBg);

            double avgR = sumR / totalW / 255.0;
            double avgG = sumG / totalW / 255.0;
            double avgB = sumB / totalW / 255.0;

            RgbToHsl(avgR, avgG, avgB, out double hue, out double s, out double l);

            // Vibrant crisp accent for border, play button & seekbar
            double accentS = Math.Clamp(s < 0.12 ? 0.45 : s * 1.25, 0.38, 0.92);
            double accentL = Math.Clamp(l, 0.50, 0.66);
            var accent = HslToRgb(hue, accentS, accentL);

            // Deep rich tinted background for pill & scrim
            double bgS = Math.Clamp(s * 0.85, 0.22, 0.65);
            var bgDark = HslToRgb(hue, bgS, 0.11);

            return (accent, bgDark);
        }
        catch
        {
            return (defaultAccent, defaultBg);
        }
    }

    private static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
    {
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        l = (max + min) / 2.0;

        if (Math.Abs(max - min) < 0.0001)
        {
            h = 0.56; // subtle blue fallback for monochrome covers
            s = 0;
            return;
        }

        double d = max - min;
        s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

        if (max == r) h = (g - b) / d + (g < b ? 6.0 : 0.0);
        else if (max == g) h = (b - r) / d + 2.0;
        else h = (r - g) / d + 4.0;
        h /= 6.0;
    }

    private static System.Windows.Media.Color HslToRgb(double h, double s, double l)
    {
        double r, g, b;
        if (s <= 0.0001)
        {
            r = g = b = l;
        }
        else
        {
            static double Hue2Rgb(double p, double q, double t)
            {
                if (t < 0) t += 1;
                if (t > 1) t -= 1;
                if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
                if (t < 1.0 / 2.0) return q;
                if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
                return p;
            }

            double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
            double p = 2.0 * l - q;
            r = Hue2Rgb(p, q, h + 1.0 / 3.0);
            g = Hue2Rgb(p, q, h);
            b = Hue2Rgb(p, q, h - 1.0 / 3.0);
        }

        return System.Windows.Media.Color.FromRgb(
            (byte)Math.Clamp((int)Math.Round(r * 255), 0, 255),
            (byte)Math.Clamp((int)Math.Round(g * 255), 0, 255),
            (byte)Math.Clamp((int)Math.Round(b * 255), 0, 255));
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
                Top = work.Bottom - h - 4;
                break;
            case "TaskbarCenter":
                Left = work.Left + (work.Width - w) / 2.0;
                Top = work.Bottom - h - 4;
                break;
            case "TopCenter":
                Left = work.Left + (work.Width - w) / 2.0;
                Top = work.Top + 10;
                break;
            default: // TaskbarRight
                Left = work.Right - w - 14;
                Top = work.Bottom - h - 4;
                break;
        }
    }

    private void DragHandle_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_clickThrough)
            DragHandleArea.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(44, 255, 255, 255));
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
        _hasPositioned = true;
        _settings.IslandPosX = Left;
        _settings.IslandPosY = Top;
        PositionChanged?.Invoke(Left, Top);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        OpenSettingsRequested?.Invoke();
    }

    private void SeekBar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSeekBarVisual(_currentRatio, _lastSnap.Position, _lastSnap.Duration);
    }

    private void SeekBar_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_clickThrough) return;
        SeekThumbScale.ScaleX = 1.32;
        SeekThumbScale.ScaleY = 1.32;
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
        SeekThumbScale.ScaleX = 1.40;
        SeekThumbScale.ScaleY = 1.40;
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

        SeekThumbScale.ScaleX = SeekBarHitArea.IsMouseOver ? 1.32 : 1.0;
        SeekThumbScale.ScaleY = SeekBarHitArea.IsMouseOver ? 1.32 : 1.0;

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

    private async void Shuffle_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaService.ToggleShuffleAsync();
    }

    private async void Repeat_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _mediaService.CycleRepeatModeAsync();
    }

    private void UpdateRepeatShuffleState(MediaSessionSnapshot snap)
    {
        bool showShuffle = snap.HasSession && snap.CanShuffle;
        bool showRepeat = snap.HasSession && snap.CanRepeat;

        ShuffleBtn.Visibility = showShuffle ? Visibility.Visible : Visibility.Collapsed;
        RepeatBtn.Visibility = showRepeat ? Visibility.Visible : Visibility.Collapsed;

        UpdateAdaptivePillWidth(showShuffle, showRepeat);
        UpdateRepeatShuffleVisuals(_currentAccent);
    }

    private void UpdateAdaptivePillWidth(bool showShuffle, bool showRepeat)
    {
        double targetWidth = BasePillWidth + (showShuffle ? 25.0 : 0.0) + (showRepeat ? 25.0 : 0.0);
        if (Math.Abs(Width - targetWidth) < 0.5) return;

        double delta = targetWidth - Width;
        var work = SystemParameters.WorkArea;
        double workMidX = work.Left + work.Width / 2.0;
        double pillCenterX = Left + Width / 2.0;

        if (pillCenterX > workMidX + 80.0)
            Left -= delta;
        else if (Math.Abs(pillCenterX - workMidX) <= 80.0)
            Left -= delta / 2.0;

        Width = targetWidth;
    }

    private void UpdateRepeatShuffleVisuals(System.Windows.Media.Color accent)
    {
        bool es = LocalizationService.Instance.IsSpanish;

        if (_lastSnap.HasSession && _lastSnap.CanShuffle && _lastSnap.IsShuffleActive)
        {
            ShuffleBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x54, accent.R, accent.G, accent.B));
            ShuffleBtn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
            ShuffleIconPath.Fill = System.Windows.Media.Brushes.White;
            ShuffleBtn.ToolTip = es ? "Aleatorio: Activado" : "Shuffle: On";
        }
        else
        {
            ShuffleBtn.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
            ShuffleBtn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 255, 255, 255));
            ShuffleIconPath.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB8, 0xE2, 0xE8, 0xF0));
            ShuffleBtn.ToolTip = es ? "Aleatorio: Desactivado" : "Shuffle: Off";
        }

        var mode = _lastSnap.HasSession && _lastSnap.CanRepeat
            ? _lastSnap.RepeatMode
            : MediaPlaybackAutoRepeatMode.None;

        switch (mode)
        {
            case MediaPlaybackAutoRepeatMode.Track:
                RepeatAllIconPath.Visibility = Visibility.Collapsed;
                RepeatOneIconPath.Visibility = Visibility.Visible;
                RepeatBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x66, accent.R, accent.G, accent.B));
                RepeatBtn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE0, accent.R, accent.G, accent.B));
                RepeatOneIconPath.Fill = System.Windows.Media.Brushes.White;
                RepeatBtn.ToolTip = es ? "Repetir: Misma canción" : "Repeat: Same Track";
                break;

            case MediaPlaybackAutoRepeatMode.List:
                RepeatAllIconPath.Visibility = Visibility.Visible;
                RepeatOneIconPath.Visibility = Visibility.Collapsed;
                RepeatBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x54, accent.R, accent.G, accent.B));
                RepeatBtn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
                RepeatAllIconPath.Fill = System.Windows.Media.Brushes.White;
                RepeatBtn.ToolTip = es ? "Repetir: Lista" : "Repeat: All";
                break;

            default:
                RepeatAllIconPath.Visibility = Visibility.Visible;
                RepeatOneIconPath.Visibility = Visibility.Collapsed;
                RepeatBtn.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                RepeatBtn.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x40, 255, 255, 255));
                RepeatAllIconPath.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB8, 0xE2, 0xE8, 0xF0));
                RepeatBtn.ToolTip = es ? "Repetir: Desactivado" : "Repeat: Off";
                break;
        }
    }
}
