using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace MorphFaceEditor.Controls;

/// <summary>WindowChrome owns dragging, resize borders and the system menu. Only the caption visuals are ours.</summary>
public partial class WorkspaceCaption : UserControl
{
    private const int WmNcHitTest = 0x84, WmNcMouseMove = 0xA0, WmMouseMove = 0x200, WmNcMouseLeave = 0x2A2;
    private const int WmNcLButtonDown = 0xA1, WmNcLButtonDoubleClick = 0xA3, WmLButtonUp = 0x202, WmCancelMode = 0x1F;
    private const int HtClient = 1, HtSystemMenu = 3, HtMaxButton = 9, HtRight = 11, HtTop = 12, HtTopRight = 14;
    private const uint ScMinimise = 0xF020, ScMaximise = 0xF030, ScRestore = 0xF120, ScClose = 0xF060;
    private HwndSource? _source;
    private string? _maximiseBackground;
    private Window OwnerWindow => Window.GetWindow(this);

    public WorkspaceCaption()
    {
        InitializeComponent();
        LostMouseCapture += (_, _) => SetMaximiseBackground(null);
        Loaded += (_, _) =>
        {
            var resize = OwnerWindow.ResizeMode;
            Minimise.Visibility = resize == ResizeMode.NoResize ? Visibility.Collapsed : Visibility.Visible;
            Maximise.Visibility = resize is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip
                ? Visibility.Visible : Visibility.Collapsed;
            // SizeToContent can load the template before WindowChrome installs
            // its hook. Register last so the caption handles button edges first.
            _ = Dispatcher.InvokeAsync(AttachCaption, DispatcherPriority.Loaded);
        };
        Unloaded += (_, _) =>
        {
            if (_source?.RootVisual is Window window)
            {
                window.StateChanged -= UpdateCaption;
                window.DpiChanged -= UpdateInset;
            }
            _source?.RemoveHook(HitTestCaption);
            _source = null;
        };
    }

    private void AttachCaption()
    {
        if (_source is not null || !IsLoaded || PresentationSource.FromVisual(this) is not HwndSource source) return;
        _source = source;
        source.AddHook(HitTestCaption);
        OwnerWindow.StateChanged += UpdateCaption;
        OwnerWindow.DpiChanged += UpdateInset;
        UpdateCaption(null, EventArgs.Empty);
    }

    private void OnMinimise(object sender, RoutedEventArgs e) => OwnerWindow.WindowState = WindowState.Minimized;
    private void OnClose(object sender, RoutedEventArgs e) => OwnerWindow.Close();

    private void OnMaximise(object sender, RoutedEventArgs e)
    {
        if (OwnerWindow.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(OwnerWindow);
        else SystemCommands.MaximizeWindow(OwnerWindow);
    }

    private void SetMaximiseBackground(string? key)
    {
        if (_maximiseBackground == key) return;
        _maximiseBackground = key;
        if (key is null) Maximise.ClearValue(BackgroundProperty);
        else Maximise.SetResourceReference(BackgroundProperty, key);
    }

    private IntPtr HitTestCaption(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Keep HTMAXBUTTON for Snap Layouts, but don't let Windows draw and track
        // a second caption button at its own (different) coordinates.
        if (Maximise.IsVisible && wParam == HtMaxButton && message is WmNcLButtonDown or WmNcLButtonDoubleClick)
        {
            handled = true;
            if (CaptureMouse()) SetMaximiseBackground("PressedBackground");
            return IntPtr.Zero;
        }
        if (message == WmCancelMode && IsMouseCaptured) ReleaseMouseCapture();
        if (IsMouseCaptured && message is WmMouseMove or WmLButtonUp)
        {
            // Captured messages carry client pixels, including on a scaled display.
            var client = _source!.CompositionTarget.TransformFromDevice.Transform(MousePoint(lParam));
            var inside = InsideButton(Maximise, OwnerWindow.TranslatePoint(client, Maximise));
            handled = true;
            if (message == WmMouseMove) SetMaximiseBackground(inside ? "PressedBackground" : null);
            else
            {
                ReleaseMouseCapture();
                if (inside) Maximise.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            return IntPtr.Zero;
        }
        if (!IsMouseCaptured && message is WmNcMouseMove or WmMouseMove or WmNcMouseLeave)
            SetMaximiseBackground(message == WmNcMouseMove && wParam == HtMaxButton ? "HoverBackground" : null);
        if (message != WmNcHitTest) return IntPtr.Zero;
        var point = PointFromScreen(MousePoint(lParam));
        if (point.Y < 0 || point.Y >= ActualHeight) return IntPtr.Zero;

        // Keep the resize strip available even over the three clickable controls.
        if (Maximise.IsVisible && OwnerWindow.WindowState == WindowState.Normal && point.X >= ActualWidth - 3 * Maximise.ActualWidth)
        {
            var edge = WindowChrome.GetWindowChrome(OwnerWindow).ResizeBorderThickness;
            var right = point.X >= ActualWidth - edge.Right;
            if (point.Y < edge.Top || right)
            {
                handled = true;
                return point.Y >= edge.Top ? HtRight : right ? HtTopRight : HtTop;
            }
        }

        // Return the native code so Windows 11 can show Snap Layouts over maximise/restore.
        if (InsideButton(Maximise, TranslatePoint(point, Maximise)))
        {
            handled = true;
            return HtMaxButton;
        }
        if (InsideButton(Minimise, TranslatePoint(point, Minimise)) ||
            InsideButton(Dismiss, TranslatePoint(point, Dismiss)))
        {
            handled = true;
            return HtClient;
        }
        if (new Rect(AppIcon.RenderSize).Contains(TranslatePoint(point, AppIcon)))
        {
            handled = true;
            return HtSystemMenu;
        }
        return IntPtr.Zero;
    }

    private static Point MousePoint(IntPtr value) => new((short)value.ToInt64(), (short)(value.ToInt64() >> 16));

    // Rect.Contains includes the right edge, which is the first pixel of the next button.
    private static bool InsideButton(Button button, Point point) =>
        button.IsVisible && point.X >= 0 && point.X < button.ActualWidth && point.Y >= 0 && point.Y < button.ActualHeight;

    private void UpdateInset(object? sender, EventArgs e)
    {
        // A maximised HWND extends beyond the work area by the invisible sizing frame.
        // Keep the workspace inside that frame, including after moving between DPI scales.
        var window = OwnerWindow;
        double inset = 0;
        if (window.WindowState == WindowState.Maximized)
        {
            const int sizeFrame = 32, paddedBorder = 92;
            var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            var dpi = (uint)Math.Round(96 * scale);
            inset = (GetSystemMetricsForDpi(sizeFrame, dpi) + GetSystemMetricsForDpi(paddedBorder, dpi)) / scale;
        }
        if (VisualTreeHelper.GetParent(this) is Grid frame) frame.Margin = new Thickness(inset);
    }

    private void UpdateCaption(object? sender, EventArgs e)
    {
        if (_source is null) return;
        UpdateInset(sender, e);
        // Read Windows' own translated labels, without menu accelerators or shortcuts.
        var menu = GetSystemMenu(_source.Handle, false);
        SetLabel(Minimise, ScMinimise);
        SetLabel(Maximise, OwnerWindow.WindowState == WindowState.Maximized ? ScRestore : ScMaximise);
        SetLabel(Dismiss, ScClose);

        void SetLabel(Button button, uint command)
        {
            var label = new StringBuilder(128);
            if (GetMenuString(menu, command, label, label.Capacity, 0) > 0)
                AutomationProperties.SetName(button, label.ToString().Split('\t')[0].Replace("&", ""));
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hwnd, bool revert);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetMenuString(IntPtr menu, uint command, StringBuilder label, int capacity, uint flags);
}
