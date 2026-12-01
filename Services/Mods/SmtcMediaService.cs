using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace GamerCP.Services.Mods;

public sealed class MediaSessionSnapshot
{
    public bool HasSession { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string SourceApp { get; set; } = string.Empty;
    public bool IsPlaying { get; set; }
    public TimeSpan Position { get; set; }
    public TimeSpan Duration { get; set; }
    public ImageSource? Thumbnail { get; set; }
}

/// <summary>
/// Native Windows 10/11 SMTC (GlobalSystemMediaTransportControls) reader &amp; controller
/// powering the zero-injection Island Media Controls Dynamic Island widget.
/// </summary>
public sealed class SmtcMediaService : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private CancellationTokenSource? _cts;
    private string _lastTrackKey = string.Empty;
    private ImageSource? _cachedThumb;

    public event Action<MediaSessionSnapshot>? MediaUpdated;

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            }
            catch
            {
                _manager = null;
                return;
            }

            while (!token.IsCancellationRequested)
            {
                try
                {
                    var snap = await ReadCurrentSessionAsync();
                    MediaUpdated?.Invoke(snap);
                }
                catch { }

                try { await Task.Delay(500, token); }
                catch (OperationCanceledException) { break; }
            }
        }, token);
    }

    private async Task<MediaSessionSnapshot> ReadCurrentSessionAsync()
    {
        var snap = new MediaSessionSnapshot();
        var session = _manager?.GetCurrentSession();
        if (session == null)
        {
            _lastTrackKey = string.Empty;
            _cachedThumb = null;
            return snap;
        }

        snap.HasSession = true;
        snap.SourceApp = session.SourceAppUserModelId ?? string.Empty;

        try
        {
            var playback = session.GetPlaybackInfo();
            snap.IsPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }
        catch { }

        try
        {
            var timeline = session.GetTimelineProperties();
            if (timeline != null)
            {
                snap.Duration = timeline.EndTime > timeline.StartTime ? timeline.EndTime - timeline.StartTime : TimeSpan.Zero;
                var pos = timeline.Position - timeline.StartTime;
                if (snap.IsPlaying && timeline.LastUpdatedTime != DateTimeOffset.MinValue)
                {
                    var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime.ToUniversalTime();
                    if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(10))
                        pos += elapsed;
                }
                if (snap.Duration > TimeSpan.Zero && pos > snap.Duration) pos = snap.Duration;
                if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
                snap.Position = pos;
            }
        }
        catch { }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (props != null)
            {
                snap.Title = props.Title ?? string.Empty;
                snap.Artist = props.Artist ?? string.Empty;

                string trackKey = $"{snap.Title}|{snap.Artist}|{snap.SourceApp}";
                if (trackKey != _lastTrackKey)
                {
                    _lastTrackKey = trackKey;
                    _cachedThumb = null;
                    if (props.Thumbnail != null)
                    {
                        try
                        {
                            using var winrtStream = await props.Thumbnail.OpenReadAsync();
                            using var netStream = winrtStream.AsStreamForRead();
                            using var ms = new MemoryStream();
                            await netStream.CopyToAsync(ms);
                            ms.Position = 0;

                            var bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.DecodePixelWidth = 96;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();
                            _cachedThumb = bmp;
                        }
                        catch { }
                    }
                }
                snap.Thumbnail = _cachedThumb;
            }
        }
        catch { }

        return snap;
    }

    public async Task TogglePlayPauseAsync()
    {
        try
        {
            var s = _manager?.GetCurrentSession();
            if (s != null) await s.TryTogglePlayPauseAsync();
        }
        catch { }
    }

    public async Task NextAsync()
    {
        try
        {
            var s = _manager?.GetCurrentSession();
            if (s != null) await s.TrySkipNextAsync();
        }
        catch { }
    }

    public async Task PreviousAsync()
    {
        try
        {
            var s = _manager?.GetCurrentSession();
            if (s != null) await s.TrySkipPreviousAsync();
        }
        catch { }
    }

    public async Task SeekAsync(TimeSpan position)
    {
        try
        {
            var s = _manager?.GetCurrentSession();
            if (s == null) return;
            var timeline = s.GetTimelineProperties();
            long startTicks = timeline?.StartTime.Ticks ?? 0;
            long targetTicks = Math.Max(0, startTicks + position.Ticks);
            await s.TryChangePlaybackPositionAsync(targetTicks);

            // Push a prompt refresh so the scrubber syncs immediately after seeking
            await Task.Delay(120);
            var snap = await ReadCurrentSessionAsync();
            MediaUpdated?.Invoke(snap);
        }
        catch { }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); _cts?.Dispose(); _cts = null; } catch { }
        _manager = null;
    }

    public void Dispose() => Stop();
}
