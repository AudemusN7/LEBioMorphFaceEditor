using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace MorphFaceEditor.Controls;

/// <summary>
/// A command can open another dialog after awaiting a file load. Carry its source
/// through that command only, without keeping a closed window alive or relying on focus.
/// </summary>
public sealed class DialogButton : Button
{
    private static readonly AsyncLocal<WeakReference<Button>?> Launcher = new();

    protected override void OnClick()
    {
        var previous = Launcher.Value;
        Launcher.Value = new(this);
        try { base.OnClick(); }
        finally { Launcher.Value = previous; }
    }

    internal static Button? Current => Launcher.Value?.TryGetTarget(out var button) == true ? button : null;
}

public static class DialogHighlight
{
    private static readonly DependencyPropertyKey IsOpenKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsOpen", typeof(bool), typeof(DialogHighlight), new PropertyMetadata(false));
    public static readonly DependencyProperty IsOpenProperty = IsOpenKey.DependencyProperty;
    public static bool GetIsOpen(Button button) => (bool)button.GetValue(IsOpenProperty);

    internal static bool? ShowFromButton(this Window dialog, object? sender = null) =>
        Show(sender as Button ?? DialogButton.Current, dialog.ShowDialog);

    internal static bool? ShowFromButton(this CommonDialog dialog, Window? owner = null, object? sender = null) =>
        Show(sender as Button ?? DialogButton.Current, () => owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner));

    private static bool? Show(Button? button, Func<bool?> show)
    {
        if (button is null || GetIsOpen(button)) return show();
        button.SetValue(IsOpenKey, true);
        try { return show(); }
        finally { button.ClearValue(IsOpenKey); }
    }
}
