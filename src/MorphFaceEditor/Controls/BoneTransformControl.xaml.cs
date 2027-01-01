using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MorphFaceEditor.Infrastructure;
using MorphFaceEditor.ViewModels;

namespace MorphFaceEditor.Controls;

public partial class BoneTransformControl : UserControl
{
    private readonly ContinuousEditGesture _gesture = new();
    private readonly object _wheelGesture = new();
    private BoneTransformEditorViewModel? _model;
    private Window? _selectionOwner;
    private Point _pressPoint;
    private bool _movingPuck;

    private static readonly DependencyPropertyKey IsPadSelectedKey = DependencyProperty.RegisterReadOnly(
        nameof(IsPadSelected), typeof(bool), typeof(BoneTransformControl), new PropertyMetadata(false));
    public static readonly DependencyProperty IsPadSelectedProperty = IsPadSelectedKey.DependencyProperty;
    public bool IsPadSelected => (bool)GetValue(IsPadSelectedProperty);

    public BoneTransformControl()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        CompleteInteraction();
        DetachModel();
        AttachModel(e.NewValue as BoneTransformEditorViewModel);
        RenderValues();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_model is null) AttachModel(DataContext as BoneTransformEditorViewModel);
        RenderValues();
    }

    private void AttachModel(BoneTransformEditorViewModel? model)
    {
        _model = model;
        if (_model is not null)
        {
            _model.X.PropertyChanged += OnAxisPropertyChanged;
            _model.Y.PropertyChanged += OnAxisPropertyChanged;
            _model.Z.PropertyChanged += OnAxisPropertyChanged;
        }
    }

    private void OnAxisPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BoneAxisEditorViewModel.Value) or
            nameof(BoneAxisEditorViewModel.Minimum) or
            nameof(BoneAxisEditorViewModel.Maximum))
        {
            RenderValues();
        }
    }

    private void OnPadMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_model is null || !_model.IsAvailable)
        {
            return;
        }
        Pad.Focus();
        if (!IsPadSelected)
        {
            SetValue(IsPadSelectedKey, true);
            _selectionOwner = Window.GetWindow(this);
            if (_selectionOwner is not null)
            {
                // Clicks on non-focusable controls also end wheel editing.
                _selectionOwner.PreviewMouseDown += OnWindowMouseDown;
                _selectionOwner.Deactivated += OnWindowDeactivated;
            }
        }
        _pressPoint = e.GetPosition(PuckCanvas);
        _movingPuck = false;
        _gesture.Begin(Pad, _model.BeginPuckEdit, _model.EndPuckEdit);
        Pad.CaptureMouse();
        e.Handled = true;
    }

    private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Pad.IsMouseOver) DeselectPad();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => DeselectPad();
    private void OnPadLostFocus(object sender, KeyboardFocusChangedEventArgs e) => DeselectPad();

    private void OnPadKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !IsPadSelected) return;
        DeselectPad();
        e.Handled = true;
    }

    private void DeselectPad()
    {
        if (!IsPadSelected) return;
        ClearValue(IsPadSelectedKey);
        if (_selectionOwner is not null)
        {
            _selectionOwner.PreviewMouseDown -= OnWindowMouseDown;
            _selectionOwner.Deactivated -= OnWindowDeactivated;
            _selectionOwner = null;
        }
        if (Pad.IsMouseCaptured) Pad.ReleaseMouseCapture();
        _gesture.Complete(Pad);
        _gesture.Complete(_wheelGesture);
    }

    private void OnPadMouseMove(object sender, MouseEventArgs e)
    {
        if (_gesture.IsActiveFor(Pad) && e.LeftButton == MouseButtonState.Pressed)
        {
            var point = e.GetPosition(PuckCanvas);
            _movingPuck |= Math.Abs(point.X - _pressPoint.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                           Math.Abs(point.Y - _pressPoint.Y) >= SystemParameters.MinimumVerticalDragDistance;
            if (_movingPuck) ApplyPadPosition(point);
            e.Handled = true;
        }
    }

    private void OnPadMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_gesture.IsActiveFor(Pad))
        {
            return;
        }
        if (_movingPuck) ApplyPadPosition(e.GetPosition(PuckCanvas));
        Pad.ReleaseMouseCapture();
        _gesture.Complete(Pad);
        e.Handled = true;
    }

    private void OnPadMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!IsPadSelected || _model is null || !_model.IsAvailable || e.Delta == 0)
        {
            return;
        }
        var dragging = _gesture.IsActiveFor(Pad);
        if (!dragging && !_gesture.IsActiveFor(_wheelGesture))
        {
            _gesture.Begin(Pad, _model.BeginPuckEdit, _model.EndPuckEdit, _wheelGesture);
        }
        else if (!dragging)
        {
            _model.BeginPuckEdit();
        }
        var increment = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)
            ? 10f
            : Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 1f : 0.1f;
        _model.X.Value = NumericWheelValue.Adjust(_model.X.Value, increment, Math.Sign(e.Delta));
        if (!dragging)
        {
            _gesture.RestartWheelTimeout();
        }
        e.Handled = true;
    }

    private void OnDepthMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_model is null || !_model.IsAvailable)
        {
            return;
        }
        _gesture.Begin(DepthTrack, _model.BeginPuckEdit, _model.EndPuckEdit);
        DepthTrack.CaptureMouse();
        ApplyDepthPosition(e.GetPosition(DepthTrack));
        e.Handled = true;
    }

    private void OnDepthMouseMove(object sender, MouseEventArgs e)
    {
        if (_gesture.IsActiveFor(DepthTrack))
        {
            ApplyDepthPosition(e.GetPosition(DepthTrack));
            e.Handled = true;
        }
    }

    private void OnDepthMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_gesture.IsActiveFor(DepthTrack))
        {
            return;
        }
        ApplyDepthPosition(e.GetPosition(DepthTrack));
        DepthTrack.ReleaseMouseCapture();
        _gesture.Complete(DepthTrack);
        e.Handled = true;
    }

    private void ApplyDepthPosition(Point point)
    {
        if (_model is null || DepthTrack.ActualWidth <= 0)
        {
            return;
        }
        var (minimum, maximum) = _model.X.DisplayRange;
        // The thumb reaches the endpoints inside the rail. Captured drags can
        // continue outside it without stretching the scale or moving the thumb.
        var within = Math.Clamp(point.X, 0, DepthTrack.ActualWidth);
        var amount = Math.Clamp((within - DepthThumb.Width / 2) / DepthTravel, 0, 1)
            + (point.X - within) / DepthTravel;
        _model.X.Value = Interpolate(minimum, maximum, amount);
    }

    private double DepthTravel => Math.Max(1, DepthCanvas.ActualWidth - DepthThumb.Width);

    private (double Inset, double Travel, double MaxDiameter) PadGeometry()
    {
        var side = Math.Min(PuckCanvas.ActualWidth, PuckCanvas.ActualHeight);
        // Limit the endpoint once, before interpolation. A fixed inset keeps Y/Z
        // stationary when the puck grows, even at the corners of the pad.
        var diameter = Math.Min(side * .25, Math.Clamp(DepthTravel * .12, 32, 72));
        var inset = Math.Max(diameter / 2 + 2, side * .07);
        return (inset, Math.Max(1, side - 2 * inset), diameter);
    }

    private void ApplyPadPosition(Point point)
    {
        if (_model is null || PuckCanvas.ActualWidth <= 0 || PuckCanvas.ActualHeight <= 0)
        {
            return;
        }
        var (inset, travel, _) = PadGeometry();
        var horizontal = Math.Clamp((point.X - inset) / travel, 0, 1);
        var vertical = Math.Clamp((point.Y - inset) / travel, 0, 1);
        _model.Y.Value = Interpolate(_model.Y.Minimum, _model.Y.Maximum, horizontal);
        _model.Z.Value = Interpolate(_model.Z.Maximum, _model.Z.Minimum, vertical);
    }

    private void RenderValues()
    {
        if (_model is null || PuckCanvas.ActualWidth <= 0 || PuckCanvas.ActualHeight <= 0)
        {
            return;
        }
        var (minimum, maximum) = _model.X.DisplayRange;
        var x = Normalize(_model.X.Value, minimum, maximum);
        var y = Normalize(_model.Y.Value, _model.Y.Minimum, _model.Y.Maximum);
        var z = Normalize(_model.Z.Value, _model.Z.Minimum, _model.Z.Maximum);
        var (inset, travel, maxDiameter) = PadGeometry();
        var diameter = maxDiameter * (.5 + .5 * x);
        Puck.Width = diameter;
        Puck.Height = diameter;
        Canvas.SetLeft(Puck, inset + y * travel - diameter / 2);
        Canvas.SetTop(Puck, inset + (1 - z) * travel - diameter / 2);
        var thumbLeft = x * DepthTravel;
        Canvas.SetLeft(DepthThumb, thumbLeft);
        DepthFill.Width = thumbLeft + DepthThumb.Width / 2;
    }

    private void OnControlSizeChanged(object sender, SizeChangedEventArgs e) => RenderValues();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CompleteInteraction();
        DetachModel();
    }

    private void CompleteInteraction()
    {
        DeselectPad();
        if (DepthTrack.IsMouseCaptured)
        {
            DepthTrack.ReleaseMouseCapture();
        }
        _gesture.Complete();
    }

    private void DetachModel()
    {
        if (_model is null)
        {
            return;
        }
        _model.X.PropertyChanged -= OnAxisPropertyChanged;
        _model.Y.PropertyChanged -= OnAxisPropertyChanged;
        _model.Z.PropertyChanged -= OnAxisPropertyChanged;
        _model = null;
    }

    private static float Interpolate(float minimum, float maximum, double amount) =>
        MathF.Round(minimum + (maximum - minimum) * (float)amount, 6);

    private static double Normalize(float value, float minimum, float maximum) =>
        maximum <= minimum ? 0.5 : Math.Clamp((value - minimum) / (maximum - minimum), 0, 1);
}
