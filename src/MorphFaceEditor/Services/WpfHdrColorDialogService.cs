using MorphFaceEditor.Controls;
using System.Numerics;
using System.Windows;
using MorphFaceEditor.Views;

namespace MorphFaceEditor.Services;

public sealed class WpfHdrColorDialogService : IHdrColorDialogService
{
    public static readonly Vector4 DefaultBackgroundColor = new(0.035f, 0.043f, 0.055f, 1);
    public bool ExtendedSliders { get; set; }

    public Vector4? Edit(string title, Vector4 value, Action<Vector4> livePreview)
        => EditWindow(title, value, livePreview, allowHdr: true);

    public Vector4? EditStandard(string title, Vector4 value, Action<Vector4> livePreview)
        => EditWindow(title, value with { W = 1 }, livePreview, allowHdr: false);

    public BackgroundColourChoice? EditBackground(string title, Vector4 value, Vector4 themeDefault, Action<Vector4> livePreview)
    {
        var window = new HdrColorPickerWindow(title, value, allowHdr: false,
            extendedSliders: ExtendedSliders, resetColor: themeDefault) { Owner = Application.Current.MainWindow };
        window.ValueChanged += (_, _) => livePreview(window.Value);
        return window.ShowFromButton() == true ? new(window.Value, window.UsesResetColour) : null;
    }

    private Vector4? EditWindow(
        string title,
        Vector4 value,
        Action<Vector4> livePreview,
        bool allowHdr)
    {
        var window = new HdrColorPickerWindow(title, value, allowHdr, ExtendedSliders,
            allowHdr ? null : DefaultBackgroundColor)
        {
            Owner = Application.Current.MainWindow
        };
        window.ValueChanged += (_, _) => livePreview(window.Value);
        return window.ShowFromButton() == true ? window.Value : null;
    }
}
