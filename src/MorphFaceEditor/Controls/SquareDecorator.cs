using System.Windows;
using System.Windows.Controls;

namespace MorphFaceEditor.Controls;

public sealed class SquareDecorator : Decorator
{
    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is null)
        {
            return new Size();
        }

        var side = Math.Min(constraint.Width, constraint.Height);
        if (!double.IsFinite(side)) side = 196;
        Child.Measure(new Size(side, side));
        return new Size(side, side);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var side = Math.Min(arrangeSize.Width, arrangeSize.Height);
        Child?.Arrange(new Rect((arrangeSize.Width - side) / 2, (arrangeSize.Height - side) / 2, side, side));
        return arrangeSize;
    }
}
