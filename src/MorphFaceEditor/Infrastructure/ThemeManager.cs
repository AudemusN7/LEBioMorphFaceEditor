using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MorphFaceEditor.Controls;
using MorphFaceEditor.Core.Domain;

namespace MorphFaceEditor.Infrastructure;

internal sealed class ThemeManager : IDisposable
{
    private readonly ResourceDictionary _palette;
    private readonly ApplicationPreferencesStore _preferences;
    private readonly IWindowsThemeSource _system;
    private readonly Dispatcher _dispatcher;
    private readonly Dictionary<ThemeMode, IReadOnlyDictionary<string, Color>> _presets;
    private ThemeMode? _workspacePreset;
    // Game Adaptive shares each preset's colours. System retains its own overrides.
    private ThemeMode _colourKey;
    private bool _disposed;
    public ThemeMode Mode { get; private set; }
    public ThemeMode EffectiveMode { get; private set; }
    public bool UseMassEffectFonts => _preferences.Current.UseMassEffectFonts;
    public ThemeTint? AccentOverride { get; private set; }
    public ThemeTint? HighlightOverride { get; private set; }
    public double? AccentHue => AccentOverride?.Hue;
    public double? HighlightHue => HighlightOverride?.Hue;
    public event EventHandler? Changed;

    public ThemeManager(ResourceDictionary resources, ApplicationPreferencesStore preferences, IWindowsThemeSource system)
    {
        _palette = ThemeResources.Palette(resources);
        _dispatcher = Dispatcher.CurrentDispatcher;
        _preferences = preferences;
        _system = system;
        _presets = Enum.GetValues<ThemeMode>().Where(mode => mode is not (ThemeMode.System or ThemeMode.GameAdaptive))
            .ToDictionary(mode => mode, mode => ReadColours(mode.ToString()));
        _system.Changed += OnSystemChanged;
        ApplyFonts();
        ApplyPreferences();
    }

    public void SetMassEffectFonts(bool enabled)
    {
        if (UseMassEffectFonts == enabled) return;
        _preferences.Update(p => p with { UseMassEffectFonts = enabled });
        ApplyFonts();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyFonts()
    {
        if (UseMassEffectFonts)
        {
            // Removing the overrides restores the bundled families in the merged dictionary.
            _palette.Remove("HeadingFont");
            _palette.Remove("ControlFont");
        }
        else
        {
            _palette["HeadingFont"] = new FontFamily("Segoe UI Bold");
            _palette["ControlFont"] = new FontFamily("Segoe UI Semibold");
        }
    }

    private void ApplyPreferences()
    {
        var saved = _preferences.Current;
        Mode = Enum.IsDefined(saved.Mode) ? saved.Mode : ThemeMode.MassEffect;
        var last = _presets.ContainsKey(saved.LastAdaptiveTheme) ? saved.LastAdaptiveTheme : ThemeMode.MassEffect;
        LoadColours(Mode == ThemeMode.GameAdaptive ? _workspacePreset ?? last : Mode);
    }

    private void LoadColours(ThemeMode key)
    {
        _colourKey = key;
        var colours = _preferences.Current.ColoursFor(key);
        AccentOverride = colours.Accent is { IsValid: true } ? colours.Accent : null;
        HighlightOverride = colours.Highlight is { IsValid: true } ? colours.Highlight : null;
        Apply();
    }

    public static ThemeManager CreateDefault(ResourceDictionary resources) =>
        new(resources, ApplicationPreferencesStore.CreateDefault(), new WindowsThemeSource());

    internal static IReadOnlyDictionary<string, Color> ReadColours(string mode)
    {
        var resources = new ResourceDictionary
        {
            Source = new Uri($"/MorphFaceEditor;component/Themes/{mode}Colours.xaml", UriKind.Relative)
        };
        // Dark presets share the Mass Effect archetype and status colours.
        // Resolve each key against the outer dictionary so local overrides win.
        return resources.MergedDictionaries.Append(resources)
            .SelectMany(dictionary => dictionary.Keys.OfType<string>()).Distinct()
            .ToDictionary(key => key.Replace("Default.", "Palette.", StringComparison.Ordinal),
                key => (Color)resources[key]);
    }

    public Color AuthoredAccent => Defaults["Palette.Accent"];
    public Color AuthoredHighlight => Defaults["Palette.Highlight"];
    public Color ViewportBackground => Defaults["Palette.PreviewHost"];
    private IReadOnlyDictionary<string, Color> Defaults => _presets[EffectiveMode];

    public bool IsCustom(ThemeMode mode)
    {
        if (mode == Mode || mode == _colourKey)
            return AccentOverride != null || HighlightOverride != null;

        var colours = _preferences.Current.ColoursFor(mode);
        return colours.Accent is { IsValid: true } || colours.Highlight is { IsValid: true };
    }

    public void SetMode(ThemeMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        _preferences.Update(p => p.WithColours(p.Mode, p.ColoursFor(p.Mode)) with
        {
            Mode = mode,
            LastAdaptiveTheme = mode == ThemeMode.GameAdaptive ? _workspacePreset ?? EffectiveMode : p.LastAdaptiveTheme
        });
        ApplyPreferences();
    }

    public void SetWorkspaceGame(MorphFaceGame? game)
    {
        _workspacePreset = game switch
        {
            MorphFaceGame.LE1 => ThemeMode.MassEffect,
            MorphFaceGame.LE2 => ThemeMode.Cerberus,
            MorphFaceGame.LE3 => ThemeMode.Alliance,
            _ => null
        };
        if (Mode != ThemeMode.GameAdaptive || _workspacePreset is not { } preset || preset == EffectiveMode) return;

        // Remember the last successful open, even if the user exits without closing the workspace.
        try { _preferences.Update(p => p with { LastAdaptiveTheme = preset }); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            AppLog.Warning($"PREFERENCES:ADAPTIVE-THEME-WRITE-FAILED REASON:{ex.Message}");
        }
        LoadColours(preset);
    }

    public void PreviewAccentHue(double? hue, double? saturation = null, double? brightness = null)
    {
        AccentOverride = PreviewTint(hue, saturation, brightness);
        Apply();
    }

    public void PreviewHighlightHue(double? hue, double? saturation = null, double? brightness = null)
    {
        HighlightOverride = PreviewTint(hue, saturation, brightness);
        Apply();
    }

    private static ThemeTint? PreviewTint(double? hue, double? saturation, double? brightness)
    {
        if (hue is not { } angle) return null;
        var tint = new ThemeTint(NormalizeHue(angle), saturation, brightness);
        if (!tint.IsValid) throw new ArgumentOutOfRangeException(nameof(hue));
        return tint;
    }

    public void CommitAccentHue() =>
        _preferences.Update(p => p.WithColours(_colourKey, p.ColoursFor(_colourKey) with { Accent = AccentOverride }));
    public void CommitHighlightHue() =>
        _preferences.Update(p => p.WithColours(_colourKey, p.ColoursFor(_colourKey) with { Highlight = HighlightOverride }));

    private void OnSystemChanged(object? sender, EventArgs args)
    {
        if (_disposed) return;
        _ = _dispatcher.BeginInvoke(() =>
        {
            if (!_disposed && Mode == ThemeMode.System) Apply();
        });
    }

    private void Apply()
    {
        var previous = EffectiveMode;
        EffectiveMode = Mode == ThemeMode.System ? _system.Mode : _colourKey;
        var defaults = Defaults;
        foreach (var (key, colour) in defaults)
        {
            // Preview from the authored palette each time, never from a previous tint.
            var result = key switch
            {
                "Palette.Accent" when AccentOverride is { } accent => Tint(colour, accent),
                "Palette.SelectedRow" when AccentOverride is { } accent => Tone(colour, accent, AuthoredAccent),
                "Palette.Highlight" or "Palette.FaceMarker" when HighlightOverride is { } highlight => Tint(colour, highlight),
                "Palette.OpenBackground" or "Palette.OpenText" or "Palette.FaceHighlight"
                    when HighlightOverride is { } highlight => Tone(colour, highlight, AuthoredHighlight),
                _ => colour
            };
            ((ThemeColour)_palette[key]).Value = result;
        }
        // A custom colour may be as dark as the window itself. Keep ticks, grip
        // marks and pressed labels readable without changing the chosen colour.
        SetInk("OnAccent", "Palette.Accent", AccentOverride);
        SetInk("OnHighlight", "Palette.Highlight", HighlightOverride);
        // Only the decorative surfaces change brush type. Keep shared colour sources
        // (including the native title bar) alive across mode and accent changes.
        if (previous != EffectiveMode)
        {
            var light = EffectiveMode == ThemeMode.Light;
            _palette["NavigationBackground"] = _palette[light ? "PanelBackground" : "Dark.NavigationBackground"];
            _palette["DialogBody"] = _palette[light ? "WindowBackground" : "Dark.DialogBody"];
            _palette["LogoBacking"] = light ? _palette["Light.LogoBacking"] : Brushes.Transparent;
            _palette["UpdateBackground"] = _palette["SelectedFaceBackground"];
            _palette["UpdateOutline"] = _palette["FaceMarker"];
            _palette["ActiveTab"] = _palette[light ? "RaisedBackground" : "Dark.ActiveTab"];
            _palette["ParagonRail"] = _palette[light ? "Light.ParagonRail" : "Dark.ParagonRail"];
            _palette["RenegadeRail"] = _palette[light ? "Light.RenegadeRail" : "Dark.RenegadeRail"];
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal static (double Hue, double Saturation, double Value) Hsv(Color colour) =>
        ColorWheelControl.ToHsv(colour.R / 255d, colour.G / 255d, colour.B / 255d);
    internal static double NormalizeHue(double hue) => (hue % 360 + 360) % 360;
    private void SetInk(string key, string fill, ThemeTint? tint)
    {
        var colour = ((ThemeColour)_palette[fill]).Value;
        var ink = tint is null ? (Brush)_palette["WindowBackground"] : ContrastingText(colour);
        if (!ReferenceEquals(_palette[key], ink)) _palette[key] = ink;
    }

    internal static Brush ContrastingText(Color colour)
    {
        var luminance = .2126 * colour.ScR + .7152 * colour.ScG + .0722 * colour.ScB;
        return luminance > .179 ? Brushes.Black : Brushes.White;
    }

    private static Color Tint(Color colour, ThemeTint tint)
    {
        var hsv = Hsv(colour);
        return ColorWheelControl.FromHsv(tint.Hue, tint.Saturation ?? hsv.Saturation, tint.Brightness ?? hsv.Value);
    }

    // Companion fills and text retain the preset's light/dark hierarchy, even
    // for a pure white or black swatch. Desaturating the swatch also greys them.
    private static Color Tone(Color colour, ThemeTint tint, Color authored)
    {
        var hsv = Hsv(colour);
        var saturation = tint.Saturation is { } s
            ? Math.Min(1, hsv.Saturation * s / Hsv(authored).Saturation) : hsv.Saturation;
        var shifted = ColorWheelControl.FromHsv(tint.Hue, saturation, hsv.Value);
        shifted.A = colour.A;
        return shifted;
    }

    public void Dispose()
    {
        _disposed = true;
        _system.Changed -= OnSystemChanged;
        _system.Dispose();
    }
}
