using MorphFaceEditor.Controls;
using MorphFaceEditor.Core.Domain;
using System.IO;
using Microsoft.Win32;
using System.Windows;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.LegendaryExplorer.TextureRegistry;
using MorphFaceEditor.Views;
using MorphFaceEditor.ViewModels;
using MorphFaceEditor.Infrastructure;

namespace MorphFaceEditor.Services;

public sealed class WpfEditorDialogService : IEditorDialogService
{
    public bool ConfirmCreateCareerMorph(string name) => new EditorMessageWindow(
        Loc.Text("loc_View_MainWindow_OpenPackage"), Loc.Format("loc_Pcsav_ConfirmCreate", name),
        confirmation: true, primaryLabel: Loc.Text("loc_StandaloneImportGameWindow_Continue"),
        secondaryLabel: Loc.Text("loc_Common_Cancel")) { Owner = Application.Current.MainWindow }.ShowFromButton() == true;

    public string? ChooseSaveAsFile(string sourcePath)
    {
        var extension = Path.GetExtension(sourcePath);
        var dialog = new SaveFileDialog
        {
            Title = Loc.Text("loc_FileSave_SaveAs"), FileName = Path.GetFileName(sourcePath),
            DefaultExt = extension, AddExtension = true, OverwritePrompt = true,
            InitialDirectory = Path.GetDirectoryName(sourcePath),
            Filter = $"{extension.TrimStart('.').ToUpperInvariant()} (*{extension})|*{extension}"
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }
    public bool ConfirmDeleteCareerMorph(string name) => new EditorMessageWindow(
        Loc.Text("loc_View_MainWindow_DeleteMorph"), Loc.Format("loc_Pcsav_ConfirmDelete", name),
        confirmation: true, primaryLabel: Loc.Text("loc_View_MainWindow_DeleteMorph"),
        secondaryLabel: Loc.Text("loc_Common_Cancel")) { Owner = Application.Current.MainWindow }.ShowFromButton() == true;
    public MeshSaveChoice? ChooseMeshSaveFormat()
    {
        var window = new MeshSaveFormatWindow { Owner = Application.Current.MainWindow };
        return window.ShowFromButton() == true ? window.Choice : null;
    }
    private readonly TextureRegistrySettingsViewModel _textureRegistrySettings;
    private readonly TextureCatalogService _textureCatalog;

    public WpfEditorDialogService(TextureRegistrySettingsViewModel textureRegistrySettings,
        TextureCatalogService textureCatalog)
    {
        _textureRegistrySettings = textureRegistrySettings;
        _textureCatalog = textureCatalog;
    }
    public string? ChoosePackage(string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Text("loc_WpfEditorDialogService_OpenPackageTitle"),
            Filter = EditorFileDrop.WorkspaceOpenFilter,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }

    public MorphPackageSaveRequest? ChooseMorphPackageDestination(string suggestedFileName, string sourcePackagePath)
    {
        var window = new SaveMorphToPccWindow(suggestedFileName, sourcePackagePath)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.Request : null;
    }

    public string? ChooseMeshPackageDestination(string suggestedFileName, string sourceMeshPath)
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.Text("loc_WpfEditorDialogService_SaveMeshMaterialsTitle"),
            Filter = EditorFileDrop.PackageFilter,
            DefaultExt = ".pcc",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = suggestedFileName,
            InitialDirectory = Directory.Exists(Path.GetDirectoryName(sourceMeshPath))
                ? Path.GetDirectoryName(sourceMeshPath)
                : null
        };
        return dialog.ShowFromButton(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public MorphConversionSaveRequest? ChooseMorphConversionDestination(
        MorphFaceGame sourceGame,
        string suggestedFileName,
        string sourcePackagePath)
    {
        var window = new ConvertMorphWindow(sourceGame, suggestedFileName, sourcePackagePath)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.Request : null;
    }

    public MorphConversionSaveRequest? ChoosePlayerMorphConversionDestination(
        MorphFaceGame sourceGame, string suggestedFileName, string sourceBrowsePath, bool allowBakedShapeTransfer = false)
    {
        var window = new ConvertMorphWindow(sourceGame, suggestedFileName, sourceBrowsePath, playerRonMode: true,
            allowBakedShapeTransfer: allowBakedShapeTransfer)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.Request : null;
    }

    public string? ChooseCloneName(string suggestedName, IReadOnlyCollection<string> existingObjectNames)
    {
        var window = new CloneMorphWindow(suggestedName, existingObjectNames)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.ObjectName : null;
    }

    public string? ChooseMorphImportFile(string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Text("loc_WpfEditorDialogService_ImportMorphTitle"),
            Filter = EditorFileDrop.MorphImportFilter,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }

    public string? ChooseWorkspaceFile(string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Text("loc_WpfEditorDialogService_OpenWorkspaceTitle"),
            Filter = EditorFileDrop.WorkspaceOpenFilter,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }

    public NewPlayerMorphChoice? ChooseNewPlayerMorph()
    {
        var window = new StandaloneImportGameWindow(newPlayerMode: true) { Owner = Application.Current.MainWindow };
        return window.ShowFromButton() == true && window.SelectedGame is { } game
            ? new NewPlayerMorphChoice(game, window.SelectedSex) : null;
    }

    public NewNpcMorphChoice? ChooseNewNpcMorph()
    {
        var window = new StandaloneImportGameWindow(newNpcMode: true, textureCatalog: _textureCatalog)
        { Owner = Application.Current.MainWindow };
        return window.ShowFromButton() == true && window.SelectedGame is { } game && window.SelectedNpcArchetype is { } archetype
            ? new NewNpcMorphChoice(game, archetype) : null;
    }

    public NewPlayerMorphChoice? ChooseMaterialImportTarget(MorphFaceGame? game = null)
    {
        var window = new StandaloneImportGameWindow(materialImportMode: true, importGame: game)
        { Owner = Application.Current.MainWindow };
        return window.ShowFromButton() == true && window.SelectedGame is { } selectedGame
            ? new NewPlayerMorphChoice(selectedGame, window.SelectedSex) : null;
    }

    public string? ChooseNewNpcMorphName(string suggestedName)
    {
        var window = new CloneMorphWindow(suggestedName, [], importMode: true, newNpcMode: true)
        { Owner = Application.Current.MainWindow };
        return window.ShowFromButton() == true ? window.ObjectName : null;
    }

    public MorphFaceGame? ChooseStandaloneImportGame()
    {
        var window = new StandaloneImportGameWindow
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.SelectedGame : null;
    }

    public RonImportDestinationChoice? ChooseRonImportDestination(
        MorphFaceGame targetGame,
        IReadOnlyList<RonNpcArchetypeOption> archetypes,
        bool allowPlayer)
    {
        var window = new RonImportDestinationWindow(targetGame, archetypes, allowPlayer)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true && window.Destination is { } destination
            ? new RonImportDestinationChoice(destination, window.SelectedNpcArchetypeKey)
            : null;
    }

    public string? ChooseNewPlayerMorphName(string suggestedName, IReadOnlyCollection<string> existingObjectNames)
    {
        var window = new CloneMorphWindow(suggestedName, existingObjectNames, importMode: true, newPlayerMode: true)
        { Owner = Application.Current.MainWindow };
        return window.ShowFromButton() == true ? window.ObjectName : null;
    }

    public string? ChooseStandaloneMorphName(
        string suggestedName,
        IReadOnlyCollection<string> existingObjectNames)
    {
        var window = new CloneMorphWindow(suggestedName, existingObjectNames, importMode: true)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.ObjectName : null;
    }

    public string? ChooseRonExportFile(string suggestedFileName, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.Text("loc_WpfEditorDialogService_ExportMorphRonTitle"),
            Filter = EditorFileDrop.RonMorphFilter,
            DefaultExt = ".ron",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = suggestedFileName,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }

    public string? ChooseMaterialImportFile(bool tse, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Text(tse ? "loc_WpfEditorDialogService_ImportTseRonTitle" : "loc_View_MainWindow_ImportMaterials"),
            Filter = tse ? EditorFileDrop.TseRonFilter : EditorFileDrop.RonMaterialFilter,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null,
            Multiselect = false
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }

    public string? ChooseMaterialExportFile(bool tse, string suggestedFileName, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.Text(tse ? "loc_View_MainWindow_ExportTSERON" : "loc_View_MainWindow_ExportMaterials"),
            Filter = tse ? EditorFileDrop.TseRonFilter : EditorFileDrop.RonMaterialFilter,
            DefaultExt = ".ron", AddExtension = true, OverwritePrompt = true,
            FileName = suggestedFileName,
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null
        };
        return dialog.ShowFromButton() == true ? dialog.FileName : null;
    }

    public string? ChooseMeshExportDirectory(string? initialDirectory = null)
    {
        var dialog = new OpenFolderDialog
        {
            Title = Loc.Text("loc_WpfEditorDialogService_UModelExportFolderTitle"),
            InitialDirectory = Directory.Exists(initialDirectory) ? initialDirectory : null,
            Multiselect = false
        };
        return dialog.ShowFromButton() == true ? dialog.FolderName : null;
    }

    public ActorAssignmentCandidate? ChooseActorAssignment(
        ActorAssignmentInventory inventory,
        ActorAssignmentMode mode)
    {
        var window = new ActorAssignmentWindow(inventory, mode)
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowFromButton() == true ? window.SelectedCandidate : null;
    }

    public bool ConfirmDeleteMorph(string facePath, bool hasReferences = false) =>
        new EditorMessageWindow(
            Loc.Text("loc_View_MainWindow_DeleteMorph"),
            Loc.Format(hasReferences
                ? "loc_WpfEditorDialogService_DeleteReferencedMorphMessage"
                : "loc_WpfEditorDialogService_DeleteMorphMessage", facePath),
            confirmation: true,
            primaryLabel: Loc.Text("loc_View_MainWindow_DeleteMorph"),
            secondaryLabel: Loc.Text("loc_Common_Cancel"))
        {
            Owner = Application.Current.MainWindow
        }.ShowFromButton() == true;

    public UnsavedChangesChoice ConfirmUnsavedChanges(
        string assetPath,
        UnsavedChangesScope scope = UnsavedChangesScope.Package)
    {
        var window = new UnsavedChangesWindow(assetPath, scope)
        {
            Owner = Application.Current.MainWindow
        };
        _ = window.ShowFromButton();
        return window.Choice;
    }

    public bool ConfirmHairScalpTextureSwitch(string hairMeshPath) =>
        ConfirmHairScalpTextureSwitch(hairMeshPath, switchMaterialGraph: false);

    public bool ConfirmHairScalpTextureSwitch(string hairMeshPath, bool switchMaterialGraph) =>
        new EditorMessageWindow(
            Loc.Text("loc_WpfEditorDialogService_MatchScalpTexturesTitle"),
            Loc.Format(switchMaterialGraph
                ? "loc_WpfEditorDialogService_MatchScalpTexturesAndMaterialMessage"
                : "loc_WpfEditorDialogService_MatchScalpTexturesMessage", hairMeshPath),
            confirmation: true,
            primaryLabel: Loc.Text("loc_WpfEditorDialogService_SwitchScalp"),
            secondaryLabel: Loc.Text("loc_WpfEditorDialogService_KeepCurrent"))
        {
            Owner = Application.Current.MainWindow
        }.ShowFromButton() == true;

    public void ShowInformation(string title, string message) =>
        _ = new EditorMessageWindow(title, message)
        {
            Owner = Application.Current.MainWindow
        }.ShowFromButton();

    public void ShowTextureRegistrySettings() =>
        _ = new TextureRegistrySettingsWindow(_textureRegistrySettings)
        {
            Owner = Application.Current.MainWindow
        }.ShowFromButton();
}
