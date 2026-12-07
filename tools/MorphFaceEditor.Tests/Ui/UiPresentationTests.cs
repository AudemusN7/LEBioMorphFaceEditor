using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MorphFaceEditor.Infrastructure;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.Services;
using ThemeMode = MorphFaceEditor.Infrastructure.ThemeMode;

namespace MorphFaceEditor.Tests;

internal static class UiPresentationTests
{
    internal static IReadOnlyList<TestCase> All { get; } =
    [
        new("independent preference consumers preserve each other's settings", ApplicationPreferencesPersist),
        new("About library credits include bundled readable licence notices", AboutNotices),
        new("viewport alignment bar matches the lighting stack and snaps to five positions", AlignmentBarSnaps)
    ];

    private static void AlignmentBarSnaps() => WpfTestDispatcher.Invoke(() =>
    {
        using var reader = new MorphFacePackageReader();
        using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
        var window = new MorphFaceEditor.MainWindow(shell);
        try
        {
            var slider = (Slider)window.FindName("ViewportAlignmentScars");
            var preview = (FrameworkElement)window.FindName("PreviewHost");
            var lighting = (ListBox)window.FindName("ViewportLightingPresets");
            // Lay out the viewport offscreen, without showing the editor.
            preview.DataContext = shell;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            TestAssert.Equal(Visibility.Collapsed, slider.Visibility);
            slider.Visibility = Visibility.Visible;
            var bounds = new Rect(0, 0, 700, 570);
            preview.Measure(bounds.Size);
            preview.Arrange(bounds);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            preview.Measure(bounds.Size);
            preview.Arrange(bounds);
            TestAssert.True(lighting.ActualHeight > 300, "The lighting stack did not lay out.");
            TestAssert.Equal(lighting.ActualWidth, slider.ActualWidth);
            TestAssert.Equal(lighting.ActualHeight, slider.ActualHeight);
            TestAssert.Equal(50d, slider.Value);

            var track = (Track)slider.Template.FindName("PART_Track", slider);
            var travel = track.ActualHeight - track.Thumb.ActualHeight;
            TestAssert.True(travel > 0, "The alignment handle has no travel.");
            foreach (var (drag, expected) in new[] { (-0.52, 100), (-0.23, 75), (0.06, 50), (0.23, 25), (0.52, 0) })
            {
                shell.PreviewRenegadePercent = 50;
                preview.Arrange(bounds);
                track.Thumb.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
                track.Thumb.RaiseEvent(new DragDeltaEventArgs(0, drag * travel) { RoutedEvent = Thumb.DragDeltaEvent });
                track.Thumb.RaiseEvent(new DragCompletedEventArgs(0, drag * travel, false) { RoutedEvent = Thumb.DragCompletedEvent });
                TestAssert.Equal(expected, shell.PreviewRenegadePercent);
            }
            TestAssert.Equal(Loc.Format("loc_View_MainWindow_AlignmentBalance", 100, 0), slider.ToolTip);
            TestAssert.True(!shell.IsDirty, "Moving the alignment bar made the workspace dirty.");
        }
        finally { window.Close(); }
    });

    private static void AboutNotices() => WpfTestDispatcher.Invoke(() =>
    {
        TestAssert.True(ThirdPartyNotices.All.Count > 0, "The About library list is empty.");
        foreach (var credit in ThirdPartyNotices.All)
            TestAssert.True(!string.IsNullOrWhiteSpace(credit.Notice), $"Missing licence notice for {credit.Name}.");
        var window = new MorphFaceEditor.Views.AboutWindow();
        window.Close();
    });

    private static void ApplicationPreferencesPersist()
    {
        var root = Path.Combine(Path.GetTempPath(), $"MFE-Preferences-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "preferences.json");
            var colour = new Vector4(.2f, .4f, .6f, 1);
            var recentPath = Path.Combine(root, "face.pcc");
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
            {
                SuppressWelcome = true, Mode = "Light", AccentHue = 285,
                ViewportBackground = new ViewportBackgroundPreference(false, new(colour.X, colour.Y, colour.Z)),
                RecentFiles = new[] { recentPath }, Language = "fr-FR", SidePaneWidths = new SidePaneWidthsPreference(350, 900)
            }));
            var store = new ApplicationPreferencesStore(path);
            var startup = new StartupPreferencesService(store);
            var recent = new RecentFileService(store);
            var independentTheme = new ApplicationPreferencesStore(path);
            startup.SetSuppressWelcome(false);
            independentTheme.Update(preferences => preferences with { Mode = ThemeMode.Dark, AccentHue = 120 });
            recent.Add(Path.Combine(root, "second.pcc"));

            var reloaded = new ApplicationPreferencesStore(path);
            TestAssert.True(!reloaded.Current.SuppressWelcome, "A separate consumer erased startup preferences.");
            TestAssert.Equal(ThemeMode.Dark, reloaded.Current.Mode);
            TestAssert.Equal(120d, reloaded.Current.AccentHue);
            TestAssert.Equal(2, reloaded.Current.RecentFiles!.Length);
            TestAssert.Equal(colour, new StartupPreferencesService(reloaded).BackgroundColor!.Value);
            TestAssert.Equal("fr-FR", reloaded.Current.Language);
            TestAssert.Equal(new SidePaneWidthsPreference(350, 900), reloaded.Current.SidePaneWidths);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
