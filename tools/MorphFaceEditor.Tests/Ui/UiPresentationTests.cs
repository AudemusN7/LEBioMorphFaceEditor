using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MorphFaceEditor.Infrastructure;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.Services;
using MorphFaceGame = MorphFaceEditor.Core.Domain.MorphFaceGame;
using ThemeMode = MorphFaceEditor.Infrastructure.ThemeMode;

namespace MorphFaceEditor.Tests;

internal static class UiPresentationTests
{
    internal static IReadOnlyList<TestCase> All { get; } =
    [
        new("independent preference consumers preserve each other's settings", ApplicationPreferencesPersist),
        new("About library credits include bundled readable licence notices", AboutNotices),
        new("Mass Effect is the default and all five presets update live editor surfaces", ThemeSurfaces),
        new("Mass Effect Fonts switches live and persists independently of themes and colours", FontPreference),
        new("legacy System mode follows Windows until an explicit preset is selected", SystemTheme),
        new("Game Adaptive follows the workspace and remembers its last preset and colours", GameAdaptiveTheme),
        new("highlight and accent colours preview, persist and reset independently across themes", HighlightColour),
        new("theme pickers preview exact wheel and hex colours and restore the full colour on cancel", ThemeColourPickers),
        new("HDR preview text follows swatch brightness independently of the theme", HdrPreviewContrast),
        new("complete accent and highlight colours persist separately for each preset", ThemeColourPersistence),
        new("feature categories fill the row and use the workspace tab selection", FeatureCategories),
        new("empty Features shows disabled controls and the full human category list", EmptyFeaturePanel),
        new("Features and Bones share the editor width and switch the controls below them", EditorTabs),
        new("compact bone editor fits its viewport and scrolls by pixels", BoneViewport),
        new("File uses the open highlight while dropdown headers keep their accent outline", OpenHeaders),
        new("mesh and texture previews use the face browser highlight and marker", PickerPreviewRows),
        new("slider fills and handles highlight only during a drag and scrollbar handles stay opaque", DragHandles),
        new("plain tooltips inherit the editor palette, use Segoe UI and wrap long hints", ThemedToolTips),
        new("Live Preview offers the existing open and create commands only without a workspace", PreviewStartActions),
        new("viewport alignment bar matches the lighting stack and snaps to five positions", AlignmentBarSnaps)
    ];

    private static void FeatureCategories() => WpfTestDispatcher.Invoke(() =>
    {
        var panel = new MorphFaceEditor.Controls.FeatureCategoryPanel();
        panel.Resources["ActiveTab"] = panel.FindResource("Dark.ActiveTab");
        var style = (Style)panel.FindResource("FeatureCategoryTab");
        foreach (var label in new[] { "Facial Structure", "Head", "Eyes", "Nose", "Mouth", "Neck / Jaw", "Additions", "Hair" })
            panel.Children.Add(new TabItem { Style = style, Header = new TextBlock { Text = label, FontFamily = (FontFamily)panel.FindResource("ControlFont") } });

        var selected = (TabItem)panel.Children[1];
        selected.IsSelected = true;
        const int width = 573;
        panel.Measure(new Size(width, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height));
        var tabs = panel.Children.Cast<TabItem>().ToArray();
        TestAssert.Near(0, (float)tabs[0].TranslatePoint(new Point(), panel).X, .1f);
        TestAssert.Near(width, (float)tabs[^1].TranslatePoint(new Point(tabs[^1].ActualWidth, 0), panel).X, .1f);
        TestAssert.True(tabs.All(t => t.ActualHeight == panel.ActualHeight), "English categories wrapped at the standard editor width.");
        var frame = (Border)VisualTreeHelper.GetChild(selected, 0);
        TestAssert.Equal((Brush)panel.FindResource("ActiveTab"), frame.Background);
        TestAssert.Equal((Brush)panel.FindResource("Accent"), frame.BorderBrush);
        TestAssert.Equal(new Thickness(1), frame.BorderThickness);
        foreach (var tab in tabs.Where(tab => !tab.IsSelected))
        {
            var resting = (Border)VisualTreeHelper.GetChild(tab, 0);
            TestAssert.Equal((Brush)panel.FindResource("BorderBrush"), resting.BorderBrush);
            TestAssert.Equal(frame.BorderThickness, resting.BorderThickness);
        }
    });

    private static void EmptyFeaturePanel() => WpfTestDispatcher.Invoke(() =>
    {
        using var reader = new MorphFacePackageReader();
        using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
        var window = new MorphFaceEditor.MainWindow(shell);
        try
        {
            var tabs = (TabControl)window.FindName("EditorTabs");
            var categories = (TabControl)window.FindName("FeatureCategories");
            var attachments = (StackPanel)window.FindName("AttachmentMeshPanel");
            var randomisation = (Grid)window.FindName("RandomisationControls");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            tabs.Measure(new Size(575, 700));
            tabs.Arrange(new Rect(0, 0, 575, 700));
            TestAssert.Equal(8, categories.Items.Count);
            TestAssert.Equal(0, categories.SelectedIndex);
            TestAssert.Equal(2, attachments.Children.OfType<ItemsControl>().Single().Items.Count);
            TestAssert.True(shell.Editor is null && tabs.IsAncestorOf(categories) &&
                !categories.IsEnabled && !attachments.IsEnabled && !randomisation.IsEnabled,
                "Empty features should be visible without an active editing session.");
        }
        finally { window.Close(); }
    });

    private static void EditorTabs() => WpfTestDispatcher.Invoke(() =>
    {
        using var reader = new MorphFacePackageReader();
        using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
        using var editor = UiTestFixtures.CreateEditor(reader);
        var window = new MorphFaceEditor.MainWindow(shell);
        try
        {
            var tabs = (TabControl)window.FindName("EditorTabs");
            var features = (TabItem)window.FindName("FeaturesTab");
            var bones = (TabItem)window.FindName("BonesTab");
            var randomisation = (Grid)window.FindName("RandomisationControls");
            var attachments = (StackPanel)window.FindName("AttachmentMeshPanel");
            var boneList = (ListBox)window.FindName("BoneList");
            bones.DataContext = new { Editor = editor };

            void Layout()
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                var size = new Size(576, 800);
                tabs.Measure(size);
                tabs.Arrange(new Rect(size));
            }

            Layout();
            TestAssert.True(features.IsSelected && bones.IsEnabled, "The editor did not start on Features with a valid rig.");
            TestAssert.Near((float)features.ActualWidth, (float)bones.ActualWidth, 1);
            TestAssert.True(features.ActualWidth + bones.ActualWidth >= tabs.ActualWidth - 8,
                "The two editor tabs no longer span the pane.");
            TestAssert.True(tabs.IsAncestorOf(randomisation) && tabs.IsAncestorOf(attachments),
                "The Features tab lost its randomisation or attachment controls.");

            tabs.SelectedItem = bones;
            Layout();
            TestAssert.True(tabs.IsAncestorOf(boneList) && !tabs.IsAncestorOf(randomisation) && !tabs.IsAncestorOf(attachments),
                "The Bones tab still shares space with feature controls.");

            tabs.IsEnabled = false;
            Layout();
            TestAssert.True(bones.IsSelected, "Temporarily disabling the editor switched away from Bones.");
            tabs.IsEnabled = true;
            bones.DataContext = new { Editor = new { CanEditBones = false } };
            Layout();
            TestAssert.True(features.IsSelected && !bones.IsEnabled && tabs.IsAncestorOf(randomisation),
                "Loading a face without a usable rig left the editor on Bones.");
        }
        finally { window.Close(); }
    });

    private static void BoneViewport() => WpfTestDispatcher.Invoke(() =>
    {
        using var reader = new MorphFacePackageReader();
        using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
        using var editor = UiTestFixtures.CreateEditor(reader);
        var window = new MorphFaceEditor.MainWindow(shell);
        try
        {
            var list = (ListBox)window.FindName("BoneList");
            ((Panel)list.Parent).Children.Remove(list);
            using var source = new HwndSource(new HwndSourceParameters("MFE compact bones")
                { WindowStyle = 0, Width = 560, Height = 370 });
            source.RootVisual = list;
            // Lay out one real editor and one more row to scroll to, without a loaded package.
            list.ClearValue(Selector.SelectedItemProperty);
            list.ItemsSource = new object[] { editor.BoneTransforms.First(), new ListBoxItem { Height = 36 } };
            list.SelectedIndex = 0;

            void Layout()
            {
                var size = new Size(560, 370);
                list.Measure(size);
                list.Arrange(new Rect(size));
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                list.UpdateLayout();
            }
            Layout();
            TestAssert.Equal(0, list.SelectedIndex);
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
            var viewer = (ScrollViewer)((Border)VisualTreeHelper.GetChild(list, 0)).Child;
            TestAssert.True(row.ActualHeight > 200 && row.ActualHeight <= viewer.ActualHeight + 1,
                $"Expanded bone row height {row.ActualHeight} does not fit {viewer.ActualHeight}.");
            viewer.LineDown();
            Layout();
            var top = row.TranslatePoint(new Point(), viewer).Y;
            TestAssert.True(top < 0 && top > -row.ActualHeight, "One scroll step skipped the expanded bone.");
        }
        finally { window.Close(); }
    });

    private static void PickerPreviewRows() => WpfTestDispatcher.Invoke(() =>
    {
        // PickerInteraction sets IsSelected on the temporary mouse or keyboard preview.
        foreach (var picker in new UserControl[] { new MorphFaceEditor.Controls.SearchableMeshPicker(),
                                                  new MorphFaceEditor.Controls.SearchableTexturePicker() })
        {
            var list = (ListBox)picker.FindName("CandidateList");
            var candidate = new ListBoxItem { Style = list.ItemContainerStyle };
            candidate.ApplyTemplate();
            var row = (Border)candidate.Template.FindName("Row", candidate);
            var resting = row.Background;
            candidate.IsSelected = true;
            TestAssert.Equal((Brush)picker.FindResource("SelectedFaceBackground"), row.Background);
            TestAssert.Equal((Brush)picker.FindResource("FaceMarker"), row.BorderBrush);
            candidate.IsSelected = false;
            TestAssert.Equal(resting, row.Background);
        }
    });

    private static void OpenHeaders() => WpfTestDispatcher.Invoke(() =>
    {
        var file = new MenuItem { Header = "File", Items = { new MenuItem { Header = "Open" } } };
        var combo = new ComboBox { Items = { "One", "Two" }, SelectedIndex = 0 };
        var picker = new ToggleButton { Style = (Style)Application.Current.FindResource("SearchablePickerButton") };
        var panel = new StackPanel { Children = { new Menu { Items = { file } }, combo, picker } };
        // WPF delays opening menus until Loaded. Give them a hidden presentation source
        // and keep the actual popups closed so the test never displays a menu.
        using var source = new HwndSource(new HwndSourceParameters("MFE menu visuals")
            { WindowStyle = 0, Width = 400, Height = 150 });
        source.RootVisual = panel;
        panel.Measure(new Size(400, 150));
        panel.Arrange(new Rect(0, 0, 400, 150));
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        Check(file, MenuItem.IsSubmenuOpenProperty);
        Check(combo, ComboBox.IsDropDownOpenProperty);
        Check(picker, ToggleButton.IsCheckedProperty);

        static void Check(Control header, DependencyProperty openProperty)
        {
            var frame = (Border)header.Template.FindName("Chrome", header);
            if (header.Template.FindName("PART_Popup", header) is Popup popup) popup.IsOpen = false;
            var active = (Brush)header.FindResource("OpenBackground");
            TestAssert.True(frame.Background != active, $"{header.GetType().Name} started highlighted.");
            try
            {
                header.SetCurrentValue(openProperty, true);
                if (header is MenuItem)
                {
                    TestAssert.Equal(active, frame.Background);
                    TestAssert.Equal((Brush)header.FindResource("OpenBorder"), frame.BorderBrush);
                }
                else
                {
                    TestAssert.True(frame.Background != active, $"{header.GetType().Name} used the menu highlight.");
                    TestAssert.Equal((Brush)header.FindResource("Accent"), frame.BorderBrush);
                }
            }
            finally { header.SetCurrentValue(openProperty, false); }
            TestAssert.True(frame.Background != active, $"{header.GetType().Name} stayed highlighted after close.");
        }
    });

    private static void DragHandles() => WpfTestDispatcher.Invoke(() =>
    {
        using var source = new HwndSource(new HwndSourceParameters("MFE handle visuals")
            { WindowStyle = 0, Width = 240, Height = 240 });
        var host = new Border();
        source.RootVisual = host;
        // Raising DragStarted alone doesn't change the read-only IsDragging property.
        // Exercise its protected setter on the real template thumb without capturing the mouse.
        var dragging = typeof(Thumb).GetProperty(nameof(Thumb.IsDragging))
            ?? throw new InvalidOperationException("Thumb.IsDragging is unavailable.");
        var highlight = (Brush)Application.Current.FindResource("Highlight");
        var accent = (Brush)Application.Current.FindResource("Accent");
        foreach (var axis in new[] { Orientation.Vertical, Orientation.Horizontal })
        {
            var size = axis == Orientation.Vertical ? new Size(20, 240) : new Size(240, 20);
            var slider = new Slider { Orientation = axis, Style = (Style)Application.Current.FindResource("EditorSlider") };
            var bar = new ScrollBar { Orientation = axis, Maximum = 100, ViewportSize = 20,
                Style = (Style)Application.Current.FindResource(typeof(ScrollBar)) };
            foreach (var control in new RangeBase[] { slider, bar })
            {
                host.Child = control;
                host.Measure(size);
                host.Arrange(new Rect(size));
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                if (control.Template?.FindName("PART_Track", control) is not Track { Thumb: { } thumb } track)
                    throw new InvalidOperationException($"{axis} {control.GetType().Name} did not create a track and handle.");
                TestAssert.Equal(axis, track.Orientation);
                var resting = thumb.Background;
                TestAssert.True(resting != highlight, $"{axis} {control.GetType().Name} started highlighted.");
                if (control is ScrollBar) TestAssert.Equal(1d, thumb.Opacity);
                if (control is Slider) TestAssert.Equal(accent, track.DecreaseRepeatButton.Background);
                dragging.SetValue(thumb, true);
                TestAssert.Equal(highlight, thumb.Background);
                if (control is Slider) TestAssert.Equal(highlight, track.DecreaseRepeatButton.Background);
                dragging.SetValue(thumb, false);
                TestAssert.Equal(resting, thumb.Background);
                if (control is Slider) TestAssert.Equal(accent, track.DecreaseRepeatButton.Background);
            }
        }
    });

    private static void ThemedToolTips() => WpfTestDispatcher.Invoke(() =>
    {
        var available = new Size(900, 600);
        ToolTip MeasureHint(string text)
        {
            var hint = new ToolTip { Content = text };
            hint.Measure(available);
            hint.Arrange(new Rect(hint.DesiredSize));
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            hint.Measure(available);
            return hint;
        }
        var tip = MeasureHint("Short hint");
        TestAssert.Equal("Segoe UI", tip.FontFamily.Source);
        TestAssert.Equal((Brush)tip.FindResource("PanelBackground"), tip.Background);
        TestAssert.Equal((Brush)tip.FindResource("PrimaryText"), tip.Foreground);
        TestAssert.Equal((Brush)tip.FindResource("BorderBrush"), tip.BorderBrush);
        var longer = MeasureHint(string.Concat(Enumerable.Repeat("A longer description of a material setting. ", 6)));
        TestAssert.True(longer.DesiredSize.Width <= longer.MaxWidth && longer.DesiredSize.Height > tip.DesiredSize.Height,
            $"Expected a wrapped tooltip. Short hint {tip.DesiredSize}, long hint {longer.DesiredSize}.");
    });

    private static void ThemeSurfaces() => WpfTestDispatcher.Invoke(() =>
    {
        // The caption resolves its static colour source during window construction.
        // Install a temporary palette first and restore the test application afterwards.
        var palette = new ResourceDictionary
        {
            Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
        };
        var root = Directory.CreateTempSubdirectory("MFE-Theme-");
        using var reader = new MorphFacePackageReader();
        using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        dictionaries.Add(palette);
        MorphFaceEditor.MainWindow? window = null;
        try
        {
            window = new MorphFaceEditor.MainWindow(shell);
            var preferences = new ApplicationPreferencesStore(Path.Combine(root.FullName, "preferences.json"));
            using var themes = new ThemeManager(palette, preferences, new WindowsThemeSource());
            TestAssert.Equal(ThemeMode.MassEffect, themes.Mode);
            TestAssert.Equal(Color.FromRgb(0x79, 0xE3, 0xFD), themes.AuthoredAccent);
            TestAssert.Equal(Color.FromRgb(0xFF, 0x9C, 0x50), themes.AuthoredHighlight);
            var settings = new MorphFaceEditor.Views.SettingsWindow(shell, themes, preferences);
            try
            {
                var selector = (ComboBox)settings.FindName("ThemeSelector");
                TestAssert.Equal(ThemeMode.MassEffect, (ThemeMode)selector.SelectedValue);
                var choices = selector.Items.Cast<ComboBoxItem>().Select(item => (ThemeMode)item.Tag);
                TestAssert.True(choices.SequenceEqual([ThemeMode.MassEffect, ThemeMode.Cerberus, ThemeMode.Alliance,
                    ThemeMode.GameAdaptive, ThemeMode.Dark, ThemeMode.Light]), "Unexpected Settings theme order.");
                Color Colour(string key) => ((SolidColorBrush)window.FindResource(key)).Color;
                // Existing controls retain these brush instances across live changes.
                var sliderAccent = (SolidColorBrush)palette["Accent"];
                var sliderHighlight = (SolidColorBrush)palette["Highlight"];
                var pairs = new HashSet<(Color, Color)>();
                foreach (var mode in new[] { ThemeMode.MassEffect, ThemeMode.Light, ThemeMode.Cerberus, ThemeMode.Alliance, ThemeMode.Dark })
                {
                    selector.SelectedValue = mode;
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                    TestAssert.Equal(mode, themes.Mode);
                    TestAssert.Equal(mode, themes.EffectiveMode);
                    var defaults = ThemeManager.ReadColours(mode.ToString());
                    foreach (var (role, key) in new[] { ("WindowBackground", "Window"), ("PrimaryText", "Primary"),
                                 ("Accent", "Accent"), ("Highlight", "Highlight"), ("OpenBorder", "Highlight"),
                                 ("FaceMarker", "FaceMarker"), ("SelectedFaceBackground", "FaceHighlight") })
                        TestAssert.Equal(defaults["Palette." + key], Colour(role));
                    TestAssert.Equal(defaults["Palette.PreviewHost"], themes.ViewportBackground);
                    var accent = sliderAccent.Color;
                    var highlight = sliderHighlight.Color;
                    TestAssert.Equal(themes.AuthoredAccent, accent);
                    TestAssert.Equal(themes.AuthoredHighlight, highlight);
                    TestAssert.True(pairs.Add((accent, highlight)), $"{mode} reused another preset's colour pair.");
                    if (mode is ThemeMode.Dark or ThemeMode.Light)
                    {
                        var panel = Colour("PanelBackground");
                        TestAssert.True(Math.Abs(panel.R - panel.G) < 12 && Math.Abs(panel.B - panel.G) < 12 &&
                            accent.B > accent.R && highlight.B > highlight.R, $"{mode} lost its neutral panels and blue controls.");
                        TestAssert.Equal(mode == ThemeMode.Dark ? Color.FromRgb(0x2F, 0x90, 0xFF) : Color.FromRgb(0x00, 0x14, 0x7C), accent);
                        TestAssert.Equal(mode == ThemeMode.Dark ? Color.FromRgb(0x6E, 0xD6, 0xFF) : Color.FromRgb(0x60, 0x7A, 0xB1), highlight);
                        TestAssert.Equal(highlight, Colour("FaceMarker"));
                    }
                    if (mode == ThemeMode.Cerberus)
                        TestAssert.True(accent.R > accent.G && accent.G > accent.B &&
                            highlight.G > highlight.R && highlight.G > highlight.B, "Cerberus lost its orange and green.");
                    if (mode == ThemeMode.Alliance)
                        TestAssert.True(accent.B > accent.R && highlight.R > highlight.B && highlight.G <= highlight.B,
                            "Alliance needs a blue accent and a red drag highlight without an orange cast.");

                    if (mode == ThemeMode.Light)
                    {
                        TestAssert.Equal(ThemeManager.ReadColours("MassEffect")["Palette.Window"], Colour("LogoBacking"));
                        foreach (var key in new[] { "NavigationBackground", "PanelBackground", "ActiveTab",
                                     "ParagonRail", "RenegadeRail", "SelectedFaceBackground", "UpdateBackground" })
                            TestAssert.True(window.FindResource(key) is SolidColorBrush, $"Light mode left a gradient on {key}.");
                        continue;
                    }

                    var bar = (LinearGradientBrush)window.FindResource("NavigationBackground");
                    TestAssert.Equal(Colour("NavyCaption"), bar.GradientStops.First().Color);
                    TestAssert.Equal(Colour("PanelBackground"), bar.GradientStops.Last().Color);
                    TestAssert.Equal(Colors.Transparent, Colour("LogoBacking"));
                    TestAssert.True(palette["ActiveTab"] is LinearGradientBrush, $"{mode} tabs and bone puck lost their shading.");
                    TestAssert.Equal(Colour("SelectedFaceBackground"), Colour("UpdateBackground"));
                }

                selector.ApplyTemplate();
                selector.SelectedValue = ThemeMode.Alliance;
                themes.PreviewAccentHue(120);
                themes.CommitAccentHue();
                TestAssert.Equal("Systems Alliance (Custom)", selector.SelectionBoxItem);
                themes.PreviewHighlightHue(75);
                themes.PreviewAccentHue(null);
                themes.CommitAccentHue();
                TestAssert.Equal("Systems Alliance (Custom)", selector.SelectionBoxItem);
                themes.CommitHighlightHue();
                selector.SelectedValue = ThemeMode.MassEffect;
                themes.PreviewAccentHue(15);
                TestAssert.Equal("Mass Effect (Custom)", selector.SelectionBoxItem);
                themes.PreviewAccentHue(null);
                TestAssert.Equal("Mass Effect (Default)", selector.SelectionBoxItem);
                themes.SetWorkspaceGame(MorphFaceGame.LE3);
                selector.SelectedValue = ThemeMode.GameAdaptive;
                TestAssert.Equal("Game Adaptive (Custom)", selector.SelectionBoxItem);
                themes.PreviewHighlightHue(null);
                themes.CommitHighlightHue();
                TestAssert.Equal("Game Adaptive", selector.SelectionBoxItem);
                selector.SelectedValue = ThemeMode.Alliance;
                TestAssert.Equal("Systems Alliance", selector.SelectionBoxItem);
            }
            finally { settings.Close(); }
        }
        finally
        {
            window?.Close();
            dictionaries.Remove(palette);
            root.Delete(recursive: true);
        }
    });

    private static void FontPreference() => WpfTestDispatcher.Invoke(() =>
    {
        var root = Directory.CreateTempSubdirectory("MFE-Fonts-");
        var path = Path.Combine(root.FullName, "preferences.json");
        static ResourceDictionary NewPalette() => new()
        {
            Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
        };
        var palette = NewPalette();
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        dictionaries.Add(palette);
        try
        {
            using var reader = new MorphFacePackageReader();
            using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
            // Preferences saved before the checkbox existed should keep the original typefaces.
            File.WriteAllText(path, """{"Mode":"Dark","AccentHue":115,"HighlightHue":220}""");
            var preferences = new ApplicationPreferencesStore(path);
            using var themes = new ThemeManager(palette, preferences, new TestThemeSource());
            var window = new MorphFaceEditor.MainWindow(shell);
            var settings = new MorphFaceEditor.Views.SettingsWindow(shell, themes, preferences);
            try
            {
                var check = (CheckBox)settings.FindName("MassEffectFontsCheckBox");
                var actions = (StackPanel)window.FindName("PreviewStartActions");
                var heading = ((StackPanel)actions.Parent).Children.OfType<TextBlock>().First();
                var button = (Button)actions.Children[0];
                void CheckFonts(bool enabled)
                {
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                    TestAssert.Equal(enabled, check.IsChecked == true);
                    TestAssert.True(heading.FontFamily.Source.Contains(enabled ? "#Biomass_jpn" : "Segoe UI Bold"), "Heading did not switch fonts.");
                    TestAssert.True(button.FontFamily.Source.Contains(enabled ? "#Domyouji" : "Segoe UI Semibold"), "Button did not switch fonts.");
                    TestAssert.Equal(button.FontFamily, check.FontFamily);

                    var row = (Panel)check.Parent;
                    var accent = (Button)settings.FindName("AccentColourButton");
                    var highlight = (Button)settings.FindName("HighlightColourButton");
                    var label = row.Children.OfType<TextBlock>().Last();
                    foreach (var width in new[] { 556, 476 })
                    {
                        row.Measure(new Size(width, double.PositiveInfinity));
                        row.Arrange(new Rect(0, 0, width, row.DesiredSize.Height));
                        var leftGap = label.TranslatePoint(new Point(), accent).X - accent.ActualWidth;
                        var rightGap = check.TranslatePoint(new Point(), highlight).X - highlight.ActualWidth;
                        TestAssert.True(leftGap > 0 && Math.Abs(leftGap - rightGap) < 1, "Uneven theme control spacing.");
                    }
                }

                CheckFonts(true);
                check.IsChecked = false;
                CheckFonts(false);
                TestAssert.Equal(ThemeMode.Dark, themes.Mode);
                TestAssert.Equal(115d, themes.AccentHue);
                TestAssert.Equal(220d, themes.HighlightHue);
                themes.SetMode(ThemeMode.GameAdaptive);
                themes.SetWorkspaceGame(MorphFaceGame.LE3);
                CheckFonts(false);
                TestAssert.True(!themes.IsCustom(ThemeMode.Alliance), "Fonts marked the palette as custom.");
                var fresh = NewPalette();
                using var reopened = new ThemeManager(fresh, new ApplicationPreferencesStore(path), new TestThemeSource());
                TestAssert.True(!reopened.UseMassEffectFonts, "Adaptive theme change lost the font choice.");
                TestAssert.Equal("Segoe UI Semibold", ((FontFamily)fresh["ControlFont"]).Source);
                check.IsChecked = true;
                CheckFonts(true);
                TestAssert.True(new ApplicationPreferencesStore(path).Current.UseMassEffectFonts, "Re-enabling fonts did not persist.");
            }
            finally { settings.Close(); window.Close(); }
        }
        finally
        {
            dictionaries.Remove(palette);
            root.Delete(recursive: true);
        }
    });

    private sealed class TestThemeSource : IWindowsThemeSource
    {
        public ThemeMode Mode { get; private set; } = ThemeMode.Light;
        public event EventHandler? Changed;
        public void Set(ThemeMode mode)
        {
            Mode = mode;
            Changed?.Invoke(this, EventArgs.Empty);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }
        public void Dispose() { }
    }

    private static void SystemTheme() => WpfTestDispatcher.Invoke(() =>
    {
        var root = Directory.CreateTempSubdirectory("MFE-SystemTheme-");
        try
        {
            var path = Path.Combine(root.FullName, "preferences.json");
            File.WriteAllText(path, """{"Mode":"System"}""");
            var source = new TestThemeSource();
            var palette = new ResourceDictionary
            {
                Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
            };
            using var theme = new ThemeManager(palette, new ApplicationPreferencesStore(path), source);
            TestAssert.Equal(ThemeMode.System, theme.Mode);
            TestAssert.Equal(ThemeMode.Light, theme.EffectiveMode);
            source.Set(ThemeMode.Dark);
            TestAssert.Equal(ThemeMode.Dark, theme.EffectiveMode);
            TestAssert.Equal(ThemeMode.System, new ApplicationPreferencesStore(path).Current.Mode);
            theme.SetMode(ThemeMode.Alliance);
            source.Set(ThemeMode.Light);
            TestAssert.Equal(ThemeMode.Alliance, theme.EffectiveMode);
        }
        finally { root.Delete(recursive: true); }
    });

    private static void GameAdaptiveTheme() => WpfTestDispatcher.Invoke(() =>
    {
        var root = Directory.CreateTempSubdirectory("MFE-AdaptiveTheme-");
        try
        {
            var path = Path.Combine(root.FullName, "preferences.json");
            ThemeManager Open() => new(new ResourceDictionary
            {
                Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
            }, new ApplicationPreferencesStore(path), new TestThemeSource());

            using (var theme = Open())
            {
                theme.SetMode(ThemeMode.Dark);
                theme.SetMode(ThemeMode.GameAdaptive);
                TestAssert.Equal(ThemeMode.Dark, theme.EffectiveMode);
                theme.SetMode(ThemeMode.Cerberus);
                theme.PreviewAccentHue(210, .5, .8);
                theme.CommitAccentHue();
                theme.SetMode(ThemeMode.Light);
                theme.SetWorkspaceGame(MorphFaceGame.LE2);
                TestAssert.Equal(ThemeMode.Light, theme.EffectiveMode);

                // Enabling the setting with a workspace already open must take effect immediately.
                theme.SetMode(ThemeMode.GameAdaptive);
                TestAssert.Equal(ThemeMode.Cerberus, theme.EffectiveMode);
                TestAssert.Equal(new ThemeTint(210, .5, .8), theme.AccentOverride);
                theme.SetWorkspaceGame(MorphFaceGame.LE1);
                TestAssert.Equal(ThemeMode.MassEffect, theme.EffectiveMode);
                TestAssert.Equal<ThemeTint?>(null, theme.AccentOverride);
                theme.SetWorkspaceGame(MorphFaceGame.LE3);
                TestAssert.Equal(ThemeMode.Alliance, theme.EffectiveMode);
                theme.PreviewHighlightHue(345, .8, .9);
                theme.CommitHighlightHue();
                theme.SetWorkspaceGame(MorphFaceGame.Unsupported);
                TestAssert.Equal(ThemeMode.Alliance, theme.EffectiveMode);
                theme.SetWorkspaceGame(null);
                TestAssert.Equal(ThemeMode.Alliance, theme.EffectiveMode);
                TestAssert.Equal(ThemeMode.GameAdaptive, theme.Mode);
            }

            using var reopened = Open();
            TestAssert.Equal(ThemeMode.GameAdaptive, reopened.Mode);
            TestAssert.Equal(ThemeMode.Alliance, reopened.EffectiveMode);
            TestAssert.Equal(new ThemeTint(345, .8, .9), reopened.HighlightOverride);
            reopened.SetWorkspaceGame(MorphFaceGame.LE2);
            TestAssert.Equal(ThemeMode.Cerberus, reopened.EffectiveMode);
            TestAssert.Equal<ThemeTint?>(null, reopened.HighlightOverride);
            reopened.SetMode(ThemeMode.Alliance);
            TestAssert.Equal(new ThemeTint(345, .8, .9), reopened.HighlightOverride);
        }
        finally { root.Delete(recursive: true); }
    });

    private static void HighlightColour() => WpfTestDispatcher.Invoke(() =>
    {
        var palette = new ResourceDictionary
        {
            Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
        };
        Color Colour(string key) => ((SolidColorBrush)palette[key]).Color;
        void FlushBindings() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        var root = Directory.CreateTempSubdirectory("MFE-Highlight-");
        try
        {
            // An existing installation can have a custom accent and no highlight preference.
            var path = Path.Combine(root.FullName, "preferences.json");
            File.WriteAllText(path, """{"Mode":"Dark","AccentHue":285}""");
            using var theme = new ThemeManager(palette, new ApplicationPreferencesStore(path), new WindowsThemeSource());
            FlushBindings();
            TestAssert.Equal(ThemeMode.Dark, theme.Mode);
            TestAssert.Equal(285d, theme.AccentHue);
            TestAssert.Equal(theme.AuthoredHighlight, Colour("Highlight"));
            var accent = Colour("Accent");
            var statuses = new[] { "StatusReady", "StatusPending", "StatusFailed", "WarningText" }.ToDictionary(k => k, Colour);
            var roles = new[] { "OpenBackground", "OpenText", "OpenBorder", "Highlight",
                "SelectedFaceBackground", "FaceMarker", "UpdateBackground", "UpdateOutline" };
            var original = roles.ToDictionary(key => key, Colour);

            // Close the picker without applying. The live colours must revert and nothing is saved.
            var beforePreview = File.ReadAllText(path);
            var picker = new MorphFaceEditor.Views.AccentColorPickerWindow(theme, highlight: true);
            try
            {
                ((MorphFaceEditor.Controls.ColorWheelControl)picker.FindName("Wheel")).Hue = 120;
                FlushBindings();
                foreach (var key in roles)
                    TestAssert.True(original[key] != Colour(key), $"{key} ignored the live highlight preview.");
                TestAssert.Equal(accent, Colour("Accent"));
                foreach (var (key, colour) in statuses) TestAssert.Equal(colour, Colour(key));
            }
            finally { picker.Close(); }
            FlushBindings();
            foreach (var key in roles) TestAssert.Equal(original[key], Colour(key));
            TestAssert.Equal(beforePreview, File.ReadAllText(path));

            theme.PreviewHighlightHue(120);
            theme.CommitHighlightHue();
            FlushBindings();
            foreach (var key in new[] { "Highlight", "FaceMarker", "SelectedFaceBackground" })
                TestAssert.Near(120, (float)ThemeManager.Hsv(Colour(key)).Hue, 1);
            foreach (var mode in new[] { ThemeMode.MassEffect, ThemeMode.Cerberus, ThemeMode.Alliance, ThemeMode.Light })
            {
                theme.SetMode(mode);
                FlushBindings();
                TestAssert.Equal<double?>(null, theme.AccentHue);
                TestAssert.Equal<double?>(null, theme.HighlightHue);
                TestAssert.Equal(theme.AuthoredAccent, Colour("Accent"));
                TestAssert.Equal(theme.AuthoredHighlight, Colour("Highlight"));
            }

            theme.PreviewAccentHue(165);
            theme.CommitAccentHue();
            theme.PreviewHighlightHue(340);
            theme.CommitHighlightHue();

            using var reopened = new ThemeManager(palette, new ApplicationPreferencesStore(path), new WindowsThemeSource());
            TestAssert.Equal(ThemeMode.Light, reopened.Mode);
            TestAssert.Equal(165d, reopened.AccentHue);
            TestAssert.Equal(340d, reopened.HighlightHue);
            reopened.PreviewHighlightHue(null);
            FlushBindings();
            TestAssert.Near(165, (float)ThemeManager.Hsv(Colour("Accent")).Hue, 1);
            TestAssert.Equal(reopened.AuthoredHighlight, Colour("Highlight"));
            var light = ThemeManager.ReadColours("Light");
            TestAssert.Equal(light["Palette.FaceMarker"], Colour("FaceMarker"));
            TestAssert.Equal(light["Palette.FaceHighlight"], Colour("SelectedFaceBackground"));
            reopened.CommitHighlightHue();
            reopened.SetMode(ThemeMode.Dark);
            FlushBindings();
            TestAssert.Equal(120d, reopened.HighlightHue);
            TestAssert.Equal(285d, reopened.AccentHue);
            TestAssert.Equal(accent, Colour("Accent"));
            reopened.PreviewAccentHue(null);
            reopened.CommitAccentHue();
            FlushBindings();
            TestAssert.Equal(reopened.AuthoredAccent, Colour("Accent"));
            TestAssert.Near(120, (float)ThemeManager.Hsv(Colour("Highlight")).Hue, 1);
            reopened.SetMode(ThemeMode.Light);
            TestAssert.Equal(165d, reopened.AccentHue);
            TestAssert.Equal<double?>(null, reopened.HighlightHue);
            reopened.SetMode(ThemeMode.Dark);
            TestAssert.Equal<double?>(null, reopened.AccentHue);
            TestAssert.Equal(120d, reopened.HighlightHue);
        }
        finally { root.Delete(recursive: true); }
    });

    private static void HdrPreviewContrast() => WpfTestDispatcher.Invoke(() =>
    {
        var picker = new MorphFaceEditor.Views.HdrColorPickerWindow("Test", new Vector4(0, 0, 0, 1));
        try
        {
            void Check(Brush expected)
            {
                foreach (var name in new[] { "PreviewHeading", "PreviewCaption" })
                    TestAssert.Equal(expected, ((TextBlock)picker.FindName(name)).Foreground);
            }
            Check(Brushes.White);
            ((Slider)picker.FindName("BrightnessSlider")).Value = 1;
            Check(Brushes.Black);
            ((Slider)picker.FindName("RedSlider")).Value = 0;
            ((Slider)picker.FindName("GreenSlider")).Value = 0;
            ((Slider)picker.FindName("IntensitySlider")).Value = 8;
            Check(Brushes.White);
        }
        finally { picker.Close(); }
    });

    private static void ThemeColourPickers() => WpfTestDispatcher.Invoke(() =>
    {
        var palette = new ResourceDictionary
        {
            Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
        };
        Color Colour(string key)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            return ((SolidColorBrush)palette[key]).Color;
        }

        var root = Directory.CreateTempSubdirectory("MFE-ColourPickers-");
        try
        {
            var path = Path.Combine(root.FullName, "preferences.json");
            using var theme = new ThemeManager(palette, new ApplicationPreferencesStore(path), new TestThemeSource());
            theme.PreviewAccentHue(210, .5, .8);
            theme.CommitAccentHue();
            theme.PreviewHighlightHue(60, .5, .6);
            theme.CommitHighlightHue();
            var saved = File.ReadAllText(path);
            foreach (var highlight in new[] { false, true })
            {
                var role = highlight ? "Highlight" : "Accent";
                var other = highlight ? "Accent" : "Highlight";
                var original = Colour(role);
                var untouched = Colour(other);
                var picker = new MorphFaceEditor.Views.AccentColorPickerWindow(theme, highlight);
                try
                {
                    var wheel = (MorphFaceEditor.Controls.ColorWheelControl)picker.FindName("Wheel");
                    var brightness = (Slider)picker.FindName("BrightnessSlider");
                    var hex = (TextBox)picker.FindName("HexTextBox");
                    var apply = (Button)picker.FindName("ApplyButton");
                    TestAssert.Equal(0d, brightness.Minimum);
                    TestAssert.Equal(1d, brightness.Maximum);

                    wheel.Hue = 120;
                    wheel.Saturation = 1;
                    brightness.Value = .6;
                    TestAssert.Equal(Color.FromRgb(0, 153, 0), Colour(role));
                    TestAssert.True(string.Equals("009900", hex.Text.TrimStart('#'), StringComparison.OrdinalIgnoreCase),
                        $"The {role} wheel left a stale hex value.");

                    hex.Text = "a12cfe";
                    var exact = Color.FromRgb(0xA1, 0x2C, 0xFE);
                    TestAssert.Equal(exact, Colour(role));
                    foreach (var invalid in new[] { "#ABC", "12XY56" })
                    {
                        hex.Text = invalid;
                        TestAssert.Equal(exact, Colour(role));
                        TestAssert.True(!apply.IsEnabled, $"The {role} picker accepted {invalid}.");
                    }
                    hex.Text = "#808080";
                    TestAssert.Equal(Color.FromRgb(128, 128, 128), Colour(role));
                    TestAssert.True(apply.IsEnabled, $"The {role} picker did not recover after invalid input.");
                    TestAssert.Near(0, (float)wheel.Saturation, .001f);
                    TestAssert.Near(128f / 255, (float)brightness.Value, .001f);
                    TestAssert.Equal(untouched, Colour(other));
                }
                finally { picker.Close(); }
                TestAssert.Equal(original, Colour(role));
                TestAssert.Equal(untouched, Colour(other));
                TestAssert.Equal(saved, File.ReadAllText(path));
            }
        }
        finally { root.Delete(recursive: true); }
    });

    private static void ThemeColourPersistence() => WpfTestDispatcher.Invoke(() =>
    {
        var root = Directory.CreateTempSubdirectory("MFE-ThemeColours-");
        try
        {
            var palette = new ResourceDictionary
            {
                Source = new Uri("/MorphFaceEditor;component/Themes/EditorPalette.xaml", UriKind.Relative)
            };
            var path = Path.Combine(root.FullName, "preferences.json");
            ThemeManager Open() => new(palette, new ApplicationPreferencesStore(path), new TestThemeSource());
            void AssertColours(Color accent, Color highlight)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
                TestAssert.Equal(accent, ((SolidColorBrush)palette["Accent"]).Color);
                TestAssert.Equal(highlight, ((SolidColorBrush)palette["Highlight"]).Color);
            }

            using (var theme = Open())
            {
                theme.SetMode(ThemeMode.Cerberus);
                theme.PreviewAccentHue(210, .5, .8);
                theme.CommitAccentHue();
                theme.PreviewHighlightHue(60, 0, .4);
                theme.CommitHighlightHue();
                theme.SetMode(ThemeMode.Alliance);
                AssertColours(theme.AuthoredAccent, theme.AuthoredHighlight);
                // The same hues with different saturation and brightness must remain distinct.
                theme.PreviewAccentHue(210, 1, .4);
                theme.CommitAccentHue();
                theme.PreviewHighlightHue(60, .5, .8);
                theme.CommitHighlightHue();
            }
            using var reopened = Open();
            TestAssert.Equal(ThemeMode.Alliance, reopened.Mode);
            AssertColours(Color.FromRgb(0, 51, 102), Color.FromRgb(204, 204, 102));
            reopened.SetMode(ThemeMode.Cerberus);
            AssertColours(Color.FromRgb(102, 153, 204), Color.FromRgb(102, 102, 102));
            reopened.PreviewHighlightHue(null);
            reopened.CommitHighlightHue();
            reopened.SetMode(ThemeMode.Alliance);
            AssertColours(Color.FromRgb(0, 51, 102), Color.FromRgb(204, 204, 102));
            reopened.SetMode(ThemeMode.Cerberus);
            AssertColours(Color.FromRgb(102, 153, 204), reopened.AuthoredHighlight);
        }
        finally { root.Delete(recursive: true); }
    });

    private static void PreviewStartActions() => WpfTestDispatcher.Invoke(() =>
    {
        using var reader = new MorphFacePackageReader();
        using var shell = UiTestFixtures.CreateMainWindowViewModel(reader);
        var window = new MorphFaceEditor.MainWindow(shell);
        try
        {
            var actions = (Panel)window.FindName("PreviewStartActions");
            actions.DataContext = shell;
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            TestAssert.Equal(Visibility.Visible, actions.Visibility);
            foreach (var command in new[] { shell.OpenPackageCommand, shell.NewPlayerMorphCommand, shell.NewNpcMorphCommand })
            {
                var button = actions.Children.OfType<Button>().Single(b => b.Command == command);
                TestAssert.True(button.IsHitTestVisible && button.IsEnabled, $"Live Preview blocked {button.Content}.");
            }

            // A PCC can be open before any face has been loaded. Exercise that state without a game fixture.
            actions.DataContext = new { HasWorkspace = true, HasPreview = false,
                shell.OpenPackageCommand, shell.NewPlayerMorphCommand, shell.NewNpcMorphCommand };
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            TestAssert.Equal(Visibility.Collapsed, actions.Visibility);
        }
        finally { window.Close(); }
    });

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
                SuppressWelcome = true, Mode = "Light", AccentHue = 285, HighlightHue = 65,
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
            TestAssert.Equal(65d, reloaded.Current.HighlightHue);
            TestAssert.Equal(2, reloaded.Current.RecentFiles!.Length);
            TestAssert.Equal(colour, new StartupPreferencesService(reloaded).BackgroundColor!.Value);
            TestAssert.Equal("fr-FR", reloaded.Current.Language);
            TestAssert.Equal(new SidePaneWidthsPreference(350, 900), reloaded.Current.SidePaneWidths);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
