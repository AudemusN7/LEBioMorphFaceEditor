using System.Windows;
using System.Windows.Controls.Primitives;

namespace MorphFaceEditor.Controls;

/// <summary>Share a single row's spare width between tabs while preserving each label's natural width.</summary>
public sealed class FeatureCategoryPanel : TabPanel
{
    protected override Size ArrangeOverride(Size finalSize)
    {
        var spare = finalSize.Width;
        var count = 0;
        foreach (UIElement tab in InternalChildren)
        {
            if (tab.Visibility == Visibility.Collapsed) continue;
            spare -= tab.DesiredSize.Width;
            count++;
        }

        // TabPanel already justifies wrapped rows, including longer translated categories.
        if (count == 0 || spare <= 0) return base.ArrangeOverride(finalSize);

        // Match the gap between Features and Bones without adding outer margins
        // or forcing another row when translated labels need the space.
        var gap = count > 1 ? Math.Min(4, spare / (count - 1)) : 0;
        var extra = (spare - gap * (count - 1)) / count;
        var x = 0d;
        foreach (UIElement tab in InternalChildren)
        {
            if (tab.Visibility == Visibility.Collapsed) continue;
            var width = tab.DesiredSize.Width + extra;
            tab.Arrange(new Rect(x, 0, width, finalSize.Height));
            x += width + gap;
        }
        return finalSize;
    }
}
