using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MorphFaceEditor.Controls;
using MorphFaceEditor.Infrastructure;

namespace MorphFaceEditor.Views;

public partial class AccentColorPickerWindow : Window
{
    private readonly ThemeManager _theme;
    private readonly bool _highlight;
    private readonly ThemeTint? _original;
    private ThemeTint? Current => _highlight ? _theme.HighlightOverride : _theme.AccentOverride;
    private bool _updating = true;
    private bool _editingHex;
    private bool _accepted;

    internal AccentColorPickerWindow(ThemeManager theme, bool highlight = false)
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        _theme = theme;
        _highlight = highlight;
        _original = Current;
        if (highlight)
        {
            SetResourceReference(TitleProperty, "loc_Settings_HighlightColour");
            Wheel.SetResourceReference(AutomationProperties.NameProperty, "loc_View_AccentColorPickerWindow_HighlightHue");
            PreviewSwatch.SetResourceReference(Border.BackgroundProperty, "Highlight");
        }
        theme.Changed += OnThemeChanged;
        UpdateWheel();
        Closed += (_, _) =>
        {
            theme.Changed -= OnThemeChanged;
            if (!_accepted) Preview(_original);
        };
    }

    private void OnThemeChanged(object? sender, EventArgs e) => UpdateWheel();
    private void UpdateWheel()
    {
        _updating = true;
        try
        {
            var hsv = ThemeManager.Hsv(_highlight ? _theme.AuthoredHighlight : _theme.AuthoredAccent);
            Wheel.Saturation = Current?.Saturation ?? hsv.Saturation;
            BrightnessSlider.Value = Wheel.Brightness = Current?.Brightness ?? hsv.Value;
            Wheel.Hue = Current?.Hue ?? hsv.Hue;
            if (!_editingHex)
            {
                var colour = ColorWheelControl.FromHsv(Wheel.Hue, Wheel.Saturation, Wheel.Brightness);
                HexTextBox.Text = $"#{colour.R:X2}{colour.G:X2}{colour.B:X2}";
            }
            StatusText.Text = string.Empty;
            ApplyButton.IsEnabled = true;
        }
        finally { _updating = false; }
    }

    private void Preview(ThemeTint? tint)
    {
        if (_highlight) _theme.PreviewHighlightHue(tint?.Hue, tint?.Saturation, tint?.Brightness);
        else _theme.PreviewAccentHue(tint?.Hue, tint?.Saturation, tint?.Brightness);
    }

    private void OnColourChanged(object sender, EventArgs e)
    {
        if (!_updating) Preview(new(Wheel.Hue, Wheel.Saturation, BrightnessSlider.Value));
    }

    private void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        var hex = HexTextBox.Text.Trim();
        if (hex.StartsWith('#')) hex = hex[1..];
        if (hex.Length != 6 || !hex.All(Uri.IsHexDigit))
        {
            ApplyButton.IsEnabled = false;
            StatusText.Text = Loc.Text("loc_View_AccentColorPickerWindow_InvalidHex");
            return;
        }

        var hsv = ThemeManager.Hsv(Color.FromRgb(Convert.ToByte(hex[..2], 16),
            Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..], 16)));
        _editingHex = true;
        try { Preview(new(hsv.Saturation == 0 ? Wheel.Hue : hsv.Hue, hsv.Saturation, hsv.Value)); }
        finally { _editingHex = false; }
    }

    private void OnReset(object sender, RoutedEventArgs e) => Preview(null);
    private void OnApply(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_highlight) _theme.CommitHighlightHue();
            else _theme.CommitAccentHue();
            _accepted = true;
            DialogResult = true;
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            StatusText.Text = Loc.Format(_highlight
                ? "loc_AccentColorPickerWindow_CouldNotSaveHighlightColour"
                : "loc_AccentColorPickerWindow_CouldNotSaveAccentColour", UserFacingMessageFormatter.Format(exception));
        }
    }
}
