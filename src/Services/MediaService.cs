using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace TahoeControlCenter.Services;

public sealed record MediaSnapshot(
    bool HasSession,
    bool IsPlaying,
    string Title,
    string Artist,
    BitmapImage? Thumbnail);

public sealed class MediaService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;

    public event Action<MediaSnapshot>? MediaChanged;

    public MediaSnapshot Current { get; private set; } = new(false, false, "Não Reproduzindo", string.Empty, null);

    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ = RefreshAsync();
            await RefreshAsync();
        }
        catch
        {
        }
    }

    public async Task<MediaSnapshot> RefreshAsync()
    {
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = _manager.GetCurrentSession();

            if (_currentSession != session)
            {
                if (_currentSession != null)
                {
                    _currentSession.MediaPropertiesChanged -= OnSessionChanged;
                    _currentSession.PlaybackInfoChanged -= OnSessionChanged;
                }
                _currentSession = session;
                if (_currentSession != null)
                {
                    _currentSession.MediaPropertiesChanged += OnSessionChanged;
                    _currentSession.PlaybackInfoChanged += OnSessionChanged;
                }
            }

            if (session == null)
            {
                Current = new MediaSnapshot(false, false, "Não Reproduzindo", string.Empty, null);
                MediaChanged?.Invoke(Current);
                return Current;
            }

            var props = await session.TryGetMediaPropertiesAsync();
            var info = session.GetPlaybackInfo();
            bool isPlaying = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            string title = string.IsNullOrWhiteSpace(props?.Title) ? "Mídia" : props.Title;
            string artist = props?.Artist ?? string.Empty;

            BitmapImage? thumb = null;
            if (props?.Thumbnail != null)
            {
                try
                {
                    using var stream = await props.Thumbnail.OpenReadAsync();
                    using var netStream = stream.AsStreamForRead();
                    using var ms = new MemoryStream();
                    await netStream.CopyToAsync(ms);
                    ms.Position = 0;

                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 140;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    thumb = bmp;
                }
                catch
                {
                }
            }

            Current = new MediaSnapshot(true, isPlaying, title, artist, thumb);
            MediaChanged?.Invoke(Current);
            return Current;
        }
        catch
        {
            Current = new MediaSnapshot(false, false, "Não Reproduzindo", string.Empty, null);
            MediaChanged?.Invoke(Current);
            return Current;
        }
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshAsync();
    }

    public async Task TogglePlayPauseAsync()
    {
        try
        {
            var s = _currentSession ?? _manager?.GetCurrentSession();
            if (s != null)
            {
                await s.TryTogglePlayPauseAsync();
                await Task.Delay(120);
                await RefreshAsync();
            }
        }
        catch
        {
        }
    }

    public async Task NextAsync()
    {
        try
        {
            var s = _currentSession ?? _manager?.GetCurrentSession();
            if (s != null)
            {
                await s.TrySkipNextAsync();
                await Task.Delay(150);
                await RefreshAsync();
            }
        }
        catch
        {
        }
    }

    public async Task PreviousAsync()
    {
        try
        {
            var s = _currentSession ?? _manager?.GetCurrentSession();
            if (s != null)
            {
                await s.TrySkipPreviousAsync();
                await Task.Delay(150);
                await RefreshAsync();
            }
        }
        catch
        {
        }
    }
}
