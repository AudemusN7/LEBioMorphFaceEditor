using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MorphFaceEditor.Controls;

/// <summary>
/// Space short game-font captions by changing glyph advances, as in Galaxy Map Editor.
/// The underlying strings, keyboard shortcuts and automation names stay intact.
/// </summary>
public sealed class SmallCaption : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SmallCaption),
        new FrameworkPropertyMetadata(string.Empty,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty TrackingProperty = DependencyProperty.Register(
        nameof(Tracking), typeof(double), typeof(SmallCaption),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Extra spacing in em. The default opens up the smallest labels a little more.</summary>
    public double Tracking
    {
        get => (double)GetValue(TrackingProperty);
        set => SetValue(TrackingProperty, value);
    }

    private GlyphRun? _run;
    private FormattedText? _fallback;

    protected override Size MeasureOverride(Size available)
    {
        _run = null;
        _fallback = null;
        if (Text is not { Length: > 0 } text || available.Width <= 0) return default;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        // The resource includes a Segoe UI fallback. Use just the first face for the simple glyph run.
        var primary = new FontFamily(FontFamily.BaseUri, FontFamily.Source.Split(',')[0]);
        var typeface = new Typeface(primary, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        if (FlowDirection == FlowDirection.LeftToRight && text.Length <= 96 &&
            typeface.TryGetGlyphTypeface(out var face) && TryTrack(text, face, dpi, available.Width, out var size))
            return size;

        // Let WPF handle shaping, font fallback and trimming for translated or long labels.
        _fallback = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection,
            new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            FontSize, Foreground, dpi) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (double.IsFinite(available.Width)) _fallback.MaxTextWidth = available.Width;
        return new Size(_fallback.WidthIncludingTrailingWhitespace, _fallback.Height);
    }

    private bool TryTrack(string text, GlyphTypeface face, double dpi, double limit, out Size size)
    {
        size = default;
        var glyphs = new ushort[text.Length];
        var advances = new double[text.Length];
        double width = 0;
        var tracking = double.IsNaN(Tracking) ? (FontSize <= 10 ? .055 : .035) : Tracking;
        // The extra spacing compensates for the game faces, including explicit button tracking.
        if (FontFamily.Source.StartsWith("Segoe UI", StringComparison.OrdinalIgnoreCase)) tracking = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is < ' ' or > '\u00ff' || !face.CharacterToGlyphMap.TryGetValue(c, out glyphs[i])) return false;
            var extra = i + 1 == text.Length || c == ' ' ? 0 : tracking;
            advances[i] = FontSize * (face.AdvanceWidths[glyphs[i]] + extra);
            width += advances[i];
            if (width > limit) return false;
        }
        size = new Size(width, face.Height * FontSize);
        _run = new GlyphRun(face, 0, false, FontSize, (float)dpi, glyphs, new Point(0, face.Baseline * FontSize),
            advances, null, text.ToCharArray(), null, null, null, Language);
        return true;
    }

    protected override void OnRender(DrawingContext context)
    {
        if (_run is not null) context.DrawGlyphRun(Foreground, _run);
        else if (_fallback is not null)
        {
            _fallback.SetForegroundBrush(Foreground);
            context.DrawText(_fallback, default);
        }
    }
}
