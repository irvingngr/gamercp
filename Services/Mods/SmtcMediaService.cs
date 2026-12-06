using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media;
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
    public bool CanRepeat { get; set; }
    public bool CanShuffle { get; set; }
    public MediaPlaybackAutoRepeatMode RepeatMode { get; set; } = MediaPlaybackAutoRepeatMode.None;
    public bool IsShuffleActive { get; set; }
}

/// <summary>
/// Native Windows 10/11 SMTC (GlobalSystemMediaTransportControls) reader &amp; controller
/// powering the zero-injection Media Controls pill.
/// Dynamically tracks asynchronous browser artwork updates (e.g. YouTube in Chrome/Edge)
/// and filters out placeholder browser logos so real album art is never replaced by a browser icon.
/// </summary>
public sealed class SmtcMediaService : IDisposable
{
    private static readonly string[] BrowserTokens =
    [
        "chrome", "msedge", "edge", "brave", "firefox", "opera", "vivaldi", "arc", "browser", "chromium"
    ];

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private CancellationTokenSource? _cts;
    private string _lastTrackKey = string.Empty;
    private ulong _lastThumbHash;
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
            _lastThumbHash = 0;
            _cachedThumb = null;
            return snap;
        }

        snap.HasSession = true;
        snap.SourceApp = session.SourceAppUserModelId ?? string.Empty;

        try
        {
            var playback = session.GetPlaybackInfo();
            if (playback != null)
            {
                snap.IsPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                snap.RepeatMode = playback.AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None;
                snap.IsShuffleActive = playback.IsShuffleActive ?? false;
                var controls = playback.Controls;
                if (controls != null)
                {
                    snap.CanRepeat = controls.IsRepeatEnabled;
                    snap.CanShuffle = controls.IsShuffleEnabled;
                }
            }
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
                    _lastThumbHash = 0;
                    _cachedThumb = null;
                }

                // Always inspect thumbnail bytes hash so asynchronous browser artwork updates
                // (when Chrome/Edge initially reports null or its browser icon before YouTube finishes loading)
                // are picked up immediately on the next tick instead of sticking for the whole track.
                if (props.Thumbnail != null)
                {
                    try
                    {
                        using var winrtStream = await props.Thumbnail.OpenReadAsync();
                        using var netStream = winrtStream.AsStreamForRead();
                        using var ms = new MemoryStream();
                        await netStream.CopyToAsync(ms);
                        byte[] rawBytes = ms.ToArray();

                        if (rawBytes.Length > 0)
                        {
                            ulong hash = ComputeFastHash(rawBytes);
                            if (hash != _lastThumbHash)
                            {
                                _lastThumbHash = hash;
                                using var decodeMs = new MemoryStream(rawBytes);
                                var bmp = new BitmapImage();
                                bmp.BeginInit();
                                bmp.CacheOption = BitmapCacheOption.OnLoad;
                                bmp.DecodePixelWidth = 128;
                                bmp.StreamSource = decodeMs;
                                bmp.EndInit();
                                bmp.Freeze();

                                // Filter out transparent browser fallback icons (e.g. Chrome logo)
                                _cachedThumb = IsLikelyBrowserPlaceholderIcon(bmp, snap.SourceApp)
                                    ? null
                                    : bmp;
                            }
                        }
                        else
                        {
                            _lastThumbHash = 0;
                            _cachedThumb = null;
                        }
                    }
                    catch { }
                }
                else
                {
                    _lastThumbHash = 0;
                    _cachedThumb = null;
                }

                snap.Thumbnail = _cachedThumb;
            }
        }
        catch { }

        return snap;
    }

    private static ulong ComputeFastHash(byte[] data)
    {
        // Fast FNV-1a 64-bit hash combining length + sampled bytes across the buffer
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        ulong hash = offsetBasis ^ (ulong)data.Length;

        int step = Math.Max(1, data.Length / 256);
        for (int i = 0; i < data.Length; i += step)
        {
            hash ^= data[i];
            hash *= prime;
        }
        // Always fold in last byte too
        hash ^= data[^1];
        hash *= prime;
        return hash;
    }

    /// <summary>
    /// Detects browser fallback icons (e.g., Chrome/Edge/Brave circular icons with transparent corners)
    /// vs real rectangular album artwork / video thumbnails (which have opaque corners).
    /// </summary>
    private static bool IsLikelyBrowserPlaceholderIcon(BitmapSource source, string sourceApp)
    {
        bool isBrowser = false;
        if (!string.IsNullOrWhiteSpace(sourceApp))
        {
            foreach (var token in BrowserTokens)
            {
                if (sourceApp.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    isBrowser = true;
                    break;
                }
            }
        }

        if (!isBrowser) return false;

        try
        {
            BitmapSource bmp = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            int w = bmp.PixelWidth;
            int h = bmp.PixelHeight;
            if (w < 8 || h < 8) return true;

            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            bmp.CopyPixels(pixels, stride, 0);

            byte AlphaAt(int x, int y) => pixels[y * stride + x * 4 + 3];

            // Real album covers and YouTube thumbnails are opaque rectangles.
            // Browser logos (Chrome, Edge, Brave, Firefox) are circular/shaped PNGs with transparent corners.
            int transparentCorners = 0;
            if (AlphaAt(1, 1) < 40) transparentCorners++;
            if (AlphaAt(w - 2, 1) < 40) transparentCorners++;
            if (AlphaAt(1, h - 2) < 40) transparentCorners++;
            if (AlphaAt(w - 2, h - 2) < 40) transparentCorners++;

            return transparentCorners >= 3;
        }
        catch
        {
            return false;
        }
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

    public async Task CycleRepeatModeAsync()
    {
        try
        {
            var s = _manager?.GetCurrentSession();
            var playback = s?.GetPlaybackInfo();
            if (s == null || playback?.Controls?.IsRepeatEnabled != true) return;

            var next = playback.AutoRepeatMode switch
            {
                MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track,
                MediaPlaybackAutoRepeatMode.Track => MediaPlaybackAutoRepeatMode.None,
                _ => MediaPlaybackAutoRepeatMode.List
            };

            await s.TryChangeAutoRepeatModeAsync(next);
            await Task.Delay(120);
            var snap = await ReadCurrentSessionAsync();
            MediaUpdated?.Invoke(snap);
        }
        catch { }
    }

    public async Task ToggleShuffleAsync()
    {
        try
        {
            var s = _manager?.GetCurrentSession();
            var playback = s?.GetPlaybackInfo();
            if (s == null || playback?.Controls?.IsShuffleEnabled != true) return;

            bool next = !(playback.IsShuffleActive ?? false);
            await s.TryChangeShuffleActiveAsync(next);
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
        _lastTrackKey = string.Empty;
        _lastThumbHash = 0;
        _cachedThumb = null;
    }

    public void Dispose() => Stop();
}
