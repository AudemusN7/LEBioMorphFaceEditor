using System.ComponentModel;
using System.Numerics;
using MorphFaceEditor.ViewModels;

namespace MorphFaceEditor.Infrastructure;

/// <summary>Follows the active workspace and keeps the default viewport background in step with the theme.</summary>
internal sealed class ThemeViewportBinding : IDisposable
{
    private readonly ThemeManager _themes;
    private readonly MainWindowViewModel _viewModel;

    internal ThemeViewportBinding(ThemeManager themes, MainWindowViewModel viewModel)
    {
        _themes = themes;
        _viewModel = viewModel;
        _themes.SetWorkspaceGame(viewModel.WorkspaceGame);
        _viewModel.PropertyChanged += OnWorkspaceChanged;
        _themes.Changed += Apply;
        Apply(null, EventArgs.Empty);
    }

    private void OnWorkspaceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainWindowViewModel.WorkspaceGame))
            _themes.SetWorkspaceGame(_viewModel.WorkspaceGame);
    }

    private void Apply(object? sender, EventArgs args)
    {
        var colour = _themes.ViewportBackground;
        _viewModel.ApplyThemeBackgroundColor(new Vector4(colour.R / 255f, colour.G / 255f, colour.B / 255f, 1));
    }

    public void Dispose()
    {
        _viewModel.PropertyChanged -= OnWorkspaceChanged;
        _themes.Changed -= Apply;
    }
}
