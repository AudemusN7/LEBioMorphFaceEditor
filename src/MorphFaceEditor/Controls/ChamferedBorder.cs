using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MorphFaceEditor.Controls;

/// <summary>Keep the cut corners the same size on a short tab and a long translated button.</summary>
public sealed class ChamferedBorder : Border
{
    public static readonly DependencyProperty ChamferProperty = DependencyProperty.Register(
        nameof(Chamfer), typeof(double), typeof(ChamferedBorder),
        new FrameworkPropertyMetadata(8d, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Chamfer
    {
        get => (double)GetValue(ChamferProperty);
        set => SetValue(ChamferProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        if (Chamfer <= 0)
        {
            base.OnRender(context);
            return;
        }

        var inset = BorderThickness.Left / 2;
        var right = RenderSize.Width - inset;
        var bottom = RenderSize.Height - inset;
        var cut = Math.Min(Chamfer, Math.Min(right - inset, bottom - inset) / 2);
        if (cut <= 0) return;

        var outline = new StreamGeometry();
        using (var path = outline.Open())
        {
            path.BeginFigure(new Point(inset, inset), isFilled: true, isClosed: true);
            path.PolyLineTo([new(right - cut, inset), new(right, inset + cut),
                new(right, bottom), new(inset + cut, bottom), new(inset, bottom - cut)], true, false);
        }
        outline.Freeze();
        context.DrawGeometry(Background, new Pen(BorderBrush, BorderThickness.Left), outline);
    }
}
