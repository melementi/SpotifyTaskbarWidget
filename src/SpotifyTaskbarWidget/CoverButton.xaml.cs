using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpotifyTaskbarWidget;

internal enum CoverOverlay
{
    None,
    Play,
    Pause,
}

// The album cover, which doubles as the play/pause button.
internal partial class CoverButton : Button
{
    private const int CrossfadeMs = 220;

    // The triangle sits right of the centre of its box: its visual weight is near its base.
    private static readonly Geometry PlayGlyph = Frozen("M5,3 L5,13 L13.4,8 Z");
    private static readonly Geometry PauseGlyph = Frozen("M4,3 V13 H5 V3 Z M11,3 V13 H12 V3 Z");

    private readonly ScaleTransform scale = new();
    private byte[]? shown;
    private CoverOverlay overlay;
    private int changes;

    public CoverButton()
    {
        InitializeComponent();
        Glyph.RenderTransform = scale;
    }

    public CoverOverlay Overlay
    {
        get => overlay;
        set
        {
            overlay = value;
            Refresh();
        }
    }

    // null shows the placeholder.
    public void ShowArt(byte[]? bytes, bool animate)
    {
        // Spotify raises several events per track, each with its own copy of the same picture.
        var same = bytes is null ? shown is null : shown is not null && bytes.AsSpan().SequenceEqual(shown);
        shown = bytes;
        if (same) return;

        SetArt(Decode(), animate ? CrossfadeMs : 0);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (shown is not null) SetArt(Decode(), 0);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Refresh();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Refresh();
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        Refresh();
    }

    private Brush? Decode() => Artwork.Decode(shown, (int)Math.Ceiling(Width * VisualTreeHelper.GetDpi(this).DpiScaleX));

    private void SetArt(Brush? art, int milliseconds)
    {
        var change = ++changes;
        Placeholder.Visibility = Visibility.Visible;
        // New artwork fades in over the old; without new artwork the old fades out over the placeholder.
        if (art is not null)
        {
            OldArt.Background = NewArt.Opacity > 0 ? NewArt.Background : null;
            NewArt.Background = art;
            NewArt.BeginAnimation(OpacityProperty, null);
            NewArt.Opacity = 0;
        }
        else
        {
            OldArt.Background = null;
        }
        Motion.To(NewArt, OpacityProperty, art is null ? 0 : 1, milliseconds, Settle);

        void Settle()
        {
            // A replaced animation reports its end as well; the change that took over settles by itself.
            if (change != changes) return;
            OldArt.Background = null;
            if (NewArt.Opacity == 0) NewArt.Background = null;
            // Fully covered, it would only show as a fringe around the rounded corners.
            else Placeholder.Visibility = Visibility.Hidden;
        }
    }

    private void Refresh()
    {
        var visible = overlay != CoverOverlay.None;
        // While the overlay fades out it keeps the glyph it had; swapping it then would only flicker.
        if (visible) Glyph.Data = overlay == CoverOverlay.Play ? PlayGlyph : PauseGlyph;

        var duration = !IsVisible ? 0 : visible ? 120 : 200;
        var pressed = visible && IsPressed;
        Motion.To(Scrim, OpacityProperty, !visible ? 0 : IsMouseOver ? 0.6 : 0.45, duration);
        Motion.To(Glyph, OpacityProperty, visible ? 1 : 0, duration);
        Motion.To(scale, ScaleTransform.ScaleXProperty, pressed ? 0.88 : 1, duration);
        Motion.To(scale, ScaleTransform.ScaleYProperty, pressed ? 0.88 : 1, duration);
    }

    private static Geometry Frozen(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }
}
