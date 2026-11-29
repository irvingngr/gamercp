using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GamerCP.Models;
using GamerCP.Services;
using GamerCP.Services.Mods;

namespace GamerCP.Windows;

public partial class MediaIslandWindow : Window
{
    private readonly SmtcMediaService _mediaService = new();
    private WindowsModsSettings _settings = new();
    private MediaSessionSnapshot _lastSnap = new();
    private readonly DispatcherTimer _collapseTimer;
    private bool _pinnedOpen;

    public MediaIslandWindow()
    {
        InitializeComponent();
        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (!_pinnedOpen && !IsMouseOver)
            {
                ExpandedControlsPanel.Visibility = Visibility.Collapsed;
                Reposition();
            }
        };

        SourceInitialized += (_, _) =>
        {
            AcrylicWindowHelper.SetOverlayWindowStyles(this, clickThrough: false, noActivate: true);
            Reposition();
        };

        _mediaService.MediaUpdated += snap =>
        {
            Dispatcher.InvokeAsync(() => ApplyMediaSnapshot(snap));
        };
    }

    public void StartMod(WindowsModsSettings settings)
    {
        _settings = settings;
        ApplySettings(settings);
        _mediaService.Start();
        if (!settings.IslandAutoHideWhenIdle)
            Show();
    }

    public void StopMod()
    {
        _mediaService.Stop();
        Hide();
    }

    public void ApplySettings(WindowsModsSettings settings)
    {
        _settings = settings;
        Opacity = Math.Clamp(settings.IslandOpacity, 25, 100) / 100.0;
        ArtBorder.Visibility = settings.IslandShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;
        Reposition();

        if (settings.IslandMediaEnabled)
        {
            if (_lastSnap.HasSession || !settings.IslandAutoHideWhenIdle)
                Show();
            else
                Hide();
        }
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
            Show();

        TrackTitleText.Text = string.IsNullOrWhiteSpace(snap.Title) ? "No media playing" : snap.Title;
        TrackArtistText.Text = string.IsNullOrWhiteSpace(snap.Artist) ? "Windows Media" : snap.Artist;
        AlbumArtImg.Source = snap.Thumbnail;

        string playGlyph = snap.IsPlaying ? "⏸" : "▶";
        QuickPlayBtn.Content = playGlyph;
        ExpandedPlayBtn.Content = playGlyph;

        TimeElapsedText.Text = FormatTime(snap.Position);
        TimeTotalText.Text = FormatTime(snap.Duration);
        TrackProgressBar.Value = snap.Duration.TotalSeconds > 0
            ? Math.Clamp((snap.Position.TotalSeconds / snap.Duration.TotalSeconds) * 100.0, 0, 100)
            : 0;

        Reposition();
    }

    public void Reposition()
    {
        UpdateLayout();
        var work = SystemParameters.WorkArea;
        double w = ActualWidth > 20 ? ActualWidth : 260;
        double h = ActualHeight > 20 ? ActualHeight : 54;

        switch (_settings.IslandPosition)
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

    private static string FormatTime(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private void Island_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _collapseTimer.Stop();
        ExpandedControlsPanel.Visibility = Visibility.Visible;
        Reposition();
    }

    private void Island_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_pinnedOpen)
            _collapseTimer.Start();
    }

    private void IslandPill_Click(object sender, MouseButtonEventArgs e)
    {
        _pinnedOpen = !_pinnedOpen;
        ExpandedControlsPanel.Visibility = _pinnedOpen ? Visibility.Visible : Visibility.Collapsed;
        Reposition();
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
        if (_lastSnap.Duration <= TimeSpan.Zero || TrackProgressBar.ActualWidth <= 0) return;
        double ratio = Math.Clamp(e.GetPosition(TrackProgressBar).X / TrackProgressBar.ActualWidth, 0, 1);
        await _mediaService.SeekAsync(TimeSpan.FromSeconds(_lastSnap.Duration.TotalSeconds * ratio));
    }
}
