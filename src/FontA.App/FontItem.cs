using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using FontA.Core.Activation;
using FontA.Core.Library;
using FontA.Rendering;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FontA.App;

public sealed class FontItem : INotifyPropertyChanged
{
    /// <summary>Thumbnails are drawn wide and clipped by the row, so they fill any window width without being redrawn.</summary>
    public const int ThumbWidth = 1400;
    public const int MinListSize = 14, MaxListSize = 120, DefaultListSize = 36;

    /// <summary>The preview text size in the list (the toolbar slider). Changing it: call <see cref="ApplyListSize"/> on the cards.</summary>
    public static int ListSize { get; set; } = DefaultListSize;
    public static int ThumbHeight => (int)Math.Ceiling(ListSize * 1.5);

    /// <summary>Screen pixels per layout unit (1, 1.25, 1.5, 2...). Changing it: call <see cref="ApplyListSize"/> on the cards.</summary>
    public static double Scale { get; set; } = 1;

    /// <summary>Bounds queued thumbnail work; slightly above the renderer count so the pool never idles.</summary>
    private static readonly SemaphoreSlim Gate = new(ThumbnailCache.DefaultParallelism + 2);
    /// <summary>0 = black ink (light theme), 255 = white ink (dark theme).</summary>
    public static byte InkLevel { get; set; }

    private readonly LibraryFont _font;
    private readonly FontLibrary _lib;
    private readonly FontActivator _activator;
    private readonly ThumbnailCache _thumbs;
    private static readonly DispatcherQueue Ui = DispatcherQueue.GetForCurrentThread();
    private long? _stamp;   // the file's timestamp, read only when a thumbnail is actually needed (not for every card in a huge library)
    private string _sample;
    private bool _favorite;
    private bool _alwaysActive;
    private bool _installed;
    private bool _missing;
    private readonly FontInstaller _installer;
    private ImageSource? _thumb;
    private CancellationTokenSource? _loading;

    public FontItem(LibraryFont font, FontLibrary lib, FontActivator activator, ThumbnailCache thumbs, FontInstaller installer, string sample)
    {
        _font = font; _lib = lib; _activator = activator; _thumbs = thumbs; _sample = sample; _favorite = font.IsFavorite; _alwaysActive = font.IsAlwaysActive; _installed = font.IsInstalled; _installer = installer;
    }

    public long Id => _font.Id;
    public FontA.Core.Fonts.FontInfo Info => _font.Info;
    public string Title => $"{_font.Info.Family} · {_font.Info.Style}" + (_font.Info.IsVariable ? " · variable" : "");

    /// <summary>The name on the row: the family, plus the style when it isn't plain Regular.</summary>
    public string Name => _font.Info.Style is { Length: > 0 } s && !s.Equals("Regular", StringComparison.OrdinalIgnoreCase)
        ? $"{_font.Info.Family} {s}" : _font.Info.Family;

    /// <summary>The file type shown as a small badge (TTF, OTF, TTC…).</summary>
    public string Format => Path.GetExtension(_font.Info.Path).TrimStart('.').ToUpperInvariant();

    public string FavoriteGlyph => _favorite ? "♥" : "♡";
    public double AlwaysOpacity => _alwaysActive ? 1 : 0.35;
    public double FavoriteOpacity => _favorite ? 1 : 0.6;

    /// <summary>Redraws at the current <see cref="ListSize"/> (only cards that were showing a thumbnail do any work).</summary>
    public void ApplyListSize()
    {
        Raise(nameof(RowThumbHeight));
        if (_loading != null) StartLoad();
    }

    public int RowThumbHeight => ThumbHeight;

    public string Sample
    {
        get => _sample;
        set { _sample = value; if (_loading != null) StartLoad(); }
    }

    /// <summary>Bound by realized cards only (the grid is virtualized), so reading it requests the thumbnail.</summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (_loading == null) StartLoad();
            return _thumb;
        }
    }

    /// <summary>
    /// Called when the card scrolls out of view: queued work is dropped and the picture goes back to the pool (a thumbnail
    /// is about half a megabyte, so keeping every one already scrolled past would grow without limit in a big library).
    /// It is fetched again, from the cache, if the card comes back.
    /// </summary>
    public void CancelThumbnail()
    {
        _loading?.Cancel();
        _loading = null;
        GiveBack(_thumb);
        _thumb = null;
    }

    private long Stamp()
    {
        if (_stamp is { } known) return known;
        long ticks = 0;
        try { ticks = File.GetLastWriteTimeUtc(_font.Info.Path).Ticks; } catch (IOException) { }
        _stamp = ticks;
        return ticks;
    }

    private void StartLoad()
    {
        _loading?.Cancel();
        var cts = _loading = new CancellationTokenSource();
        var text = _sample;
        var info = _font.Info;
        // Drawn at the screen's real pixel density (1.5x on a 150% display), so the text is sharp rather than stretched.
        double scale = Scale;
        int w = (int)Math.Round(ThumbWidth * scale), h = (int)Math.Round(ThumbHeight * scale);
        var req = new ThumbnailRequest(info.Path, info.FaceIndex, info.Family, info.Weight, info.IsItalic,
            Stamp(), text, (float)(ListSize * scale), w, h);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(100, cts.Token); // debounce typing / fast scrolling
                await Gate.WaitAsync(cts.Token);
                byte[] mask;
                try
                {
                    cts.Token.ThrowIfCancellationRequested();
                    mask = _thumbs.GetMask(req);
                }
                finally { Gate.Release(); }

                Ui.TryEnqueue(() =>
                {
                    if (cts.IsCancellationRequested) return;
                    var old = _thumb;
                    _thumb = Tint(mask, w, h);
                    if (!ReferenceEquals(old, _thumb)) GiveBack(old);
                    Raise(nameof(Thumbnail));
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                // DirectWrite reports COM failures (missing or corrupt file) as its own exception types, and nothing
                // observes this fire-and-forget task, so any failure just leaves the card without a thumbnail.
                if (!File.Exists(info.Path)) Ui.TryEnqueue(() => { _missing = true; Raise(nameof(MissingVisibility)); });
            }
        });
    }

    // A WriteableBitmap holds native memory that is only given back when the garbage collector gets round to the small
    // managed object wrapping it, which in a big library it doesn't do for a long time. So bitmaps are recycled: when a
    // card scrolls away its bitmap goes back to this pool and the next card that needs one of the same size draws into it.
    private static readonly Dictionary<(int W, int H), Stack<WriteableBitmap>> Pool = new();
    private const int PoolLimitPerSize = 48;

    private static WriteableBitmap Rent(int width, int height)
    {
        lock (Pool)
            if (Pool.TryGetValue((width, height), out var stack) && stack.Count > 0) return stack.Pop();
        return new WriteableBitmap(width, height);
    }

    private static void GiveBack(ImageSource? picture)
    {
        if (picture is not WriteableBitmap bmp) return;
        lock (Pool)
        {
            var key = (bmp.PixelWidth, bmp.PixelHeight);
            if (!Pool.TryGetValue(key, out var stack)) Pool[key] = stack = new Stack<WriteableBitmap>();
            if (stack.Count < PoolLimitPerSize) stack.Push(bmp);
        }
    }

    /// <summary>Forget the recycled bitmaps (their size is no longer used: the text size or screen scale changed).</summary>
    public static void ClearBitmapPool() { lock (Pool) Pool.Clear(); }

    private static WriteableBitmap Tint(byte[] mask, int width, int height)
    {
        // The temporary pixel buffer is half a megabyte: borrowed from a pool rather than allocated, so scrolling fast
        // through a big library doesn't pile up large short-lived arrays for the garbage collector.
        int count = mask.Length * 4;
        var px = System.Buffers.ArrayPool<byte>.Shared.Rent(count);
        try
        {
            byte ink = InkLevel;
            for (int i = 0; i < mask.Length; i++)
            {
                byte a = mask[i];
                byte c = (byte)(ink * a / 255); // premultiplied
                px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = c;
                px[i * 4 + 3] = a;
            }
            var bmp = Rent(width, height);
            px.CopyTo(0, bmp.PixelBuffer, 0, count);
            bmp.Invalidate();
            return bmp;
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(px); }
    }
    public bool IsFavorite
    {
        get => _favorite;
        set
        {
            _favorite = value; _lib.SetFavorite(_font.Id, value);
            Raise(); Raise(nameof(FavoriteGlyph)); Raise(nameof(FavoriteOpacity));
        }
    }

    /// <summary>Remembered across runs: activated at startup and left active when FontA closes.</summary>
    public bool IsAlwaysActive
    {
        get => _alwaysActive;
        set
        {
            _alwaysActive = value;
            _lib.SetAlwaysActive(_font.Id, value);
            _lib.TouchUsed(_font.Id);
            if (value && !IsActive) IsActive = true;
            Raise(); Raise(nameof(AlwaysOpacity));
        }
    }

    /// <summary>Set when the font file turns out to be gone (found while loading the thumbnail).</summary>
    public Microsoft.UI.Xaml.Visibility MissingVisibility =>
        _missing ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public bool IsInstalled => _installed;
    public string InstallLabel => _installed ? "Uninstall" : "Install";
    /// <summary>Installed fonts are managed by Windows, so the session toggles don't apply.</summary>
    public bool CanToggle => !_installed;

    /// <summary>Installs or uninstalls for the current user. Returns an error/notice message, or null on plain success.</summary>
    public string? SetInstalled(bool install)
    {
        try
        {
            string? notice = null;
            if (install)
            {
                _activator.Deactivate(_font.Info.Path); // the installed copy takes over
                _lib.SetKeepOn(new[] { _font.Info.Path }, false);
                var rec = _installer.Install(_font.Info);
                _lib.MarkInstalled(_font.Info.Path, rec.DestPath, rec.ValueName);
            }
            else if (_lib.GetInstall(_font.Info.Path) is { } rec)
            {
                if (!_installer.Uninstall(new InstallRecord(rec.DestPath, rec.ValueName)))
                    notice = "Uninstalled, but Windows still has the file open. It will be removed from your fonts folder later.";
                _lib.MarkUninstalled(_font.Info.Path);
            }
            _installed = install;
            Raise(nameof(IsInstalled)); Raise(nameof(InstallLabel)); Raise(nameof(CanToggle)); RaiseActiveChanged();
            ActivationChanged?.Invoke(this);
            return notice;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                    or System.Security.SecurityException)
        {
            return ex.Message;
        }
    }

    public bool IsActive
    {
        get => _installed || _activator.IsActive(_font.Info.Path);
        set
        {
            if (_installed) return;
            _lib.TouchUsed(_font.Id);
            if (value) _activator.Activate(_font.Info.Path); else _activator.Deactivate(_font.Info.Path);
            _lib.SetKeepOn(new[] { _font.Info.Path }, _activator.IsActive(_font.Info.Path));   // remembered for next time
            RaiseActiveChanged();
            ActivationChanged?.Invoke(this);
        }
    }

    /// <summary>For the activation circle on the card: <see cref="ActivationDot.On"/> or <see cref="ActivationDot.Off"/>.</summary>
    public int ActiveState => IsActive ? ActivationDot.On : ActivationDot.Off;

    /// <summary>Tells the card to re-read its active state (after a whole folder was switched on or off).</summary>
    public void RaiseActiveChanged()
    {
        Raise(nameof(IsActive));
        Raise(nameof(ActiveState));
    }

    /// <summary>Raised after a single font is switched on or off by hand, so group headings and sidebar counts can follow.</summary>
    public static event Action<FontItem>? ActivationChanged;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
}
