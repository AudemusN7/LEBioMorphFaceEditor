using System.Numerics;
using System.Text;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Editing;
using MorphFaceEditor.Core.Services;
using MorphFaceEditor.ViewModels;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.Services;
using MorphFaceEditor.Infrastructure;
using LegendaryExplorerCore.Unreal;
using LegendaryExplorerCore.Packages;

using static MorphFaceEditor.Tests.UiTestFixtures;

namespace MorphFaceEditor.Tests;

internal static class UiInterchangeTests
{
    internal static IReadOnlyList<TestCase> All { get; } =
    [
        new("compatible RONs use the chosen game and reuse the open workspace", CompatibleRonRouting),
        new("fixed-bake Player mesh hides shape sliders but keeps bones and materials", PlayerMeshControls),
        new("full RON import preserves existing history and lower-LOD sculpt data", MatchingFullRonKeepsHistory),
        new("RON capture protects against source replacement during destination choice", RonDropUsesCapturedFile),
        new("nonfinite RON export preserves its destination and source", RonExportRejectsNonFiniteFields),
        new("Custom material RON preserves slot assignments and ignores unsupported values", CustomMeshMaterialRonIgnoresSlots),
        new("Custom mesh hair controls follow the selected hair without a head material", CustomMeshHairControls),
        new("PSK imports automatically reduce excess bone influences", PskAutomaticallyReducesInfluences)
    ];

    private static void PlayerMeshControls() => RunWithDispatcher(async () =>
    {
        const MorphFaceGame game = MorphFaceGame.LE1;
        const StandalonePlayerSex sex = StandalonePlayerSex.Female;
        var directory = Directory.CreateTempSubdirectory("MFE-PlayerMesh-");
        try
        {
            var export = await new MorphFaceInterchangeService().ExportMeshAsync(
                StandalonePlayerMorphImportService.ResolveInstalledSeed(game),
                StandalonePlayerMorphImportService.ResolvePlayerTemplate(game, sex),
                directory.FullName, MorphMeshFormat.Gltf);
            var mesh = export.ProducedFiles.First(path => Path.GetExtension(path) == ".gltf");
            using var reader = new MorphFacePackageReader();
            var dialogs = new StubEditorDialogs { StandaloneGameChoiceResult = game, StandaloneNameChoiceResult = "BakedHead" };
            using var shell = CreateMainWindowViewModel(reader, dialogs);
            await shell.OpenDroppedFileAsync(mesh);
            TestAssert.True(!shell.HasError && !shell.IsDetachedMeshWorkspace && shell.Editor is { CanEditMorphFeatures: false },
                shell.ErrorMessage ?? "The glTF did not open as a fixed-bake Player head.");
            var meshFace = shell.LoadedFacePath;
            TestAssert.True(!shell.Editor!.HasMorphControls, "The imported head showed disabled shape sliders.");

            var ron = Path.Combine(directory.FullName, "Editable.ron");
            TseHeadMorphRon.Write(ron, new MorphFacePackageContextService().CapturePlayerDefaultHead(game, sex),
                new(RonExportProducer.MFE, game, "HMF", true));
            dialogs.StandaloneNameChoiceResult = "EditableHead";
            await shell.OpenDroppedFileAsync(ron);
            TestAssert.True(!shell.HasError && shell.Faces.Count == 2 && shell.Editor!.Features.Any(f => f.IsEditable),
                shell.ErrorMessage ?? "The sibling RON lost its editable shape sliders.");
            shell.SelectedFace = shell.Faces.Single(face => face.InstancedPath == meshFace);
            await ((AsyncRelayCommand)shell.LoadSelectedFaceCommand).ExecuteAsync();
            var editor = shell.Editor!;
            TestAssert.True(!shell.HasError && shell.LoadedFacePath == meshFace && !editor.HasMorphControls &&
                editor.Categories.SelectMany(c => c.SliderGroups).All(g => g.MorphFeatures.Count == 0),
                shell.ErrorMessage ?? "Reloading the mesh restored disabled shape sliders.");
            TestAssert.True(editor.CanEditBones, "The imported head lost bone editing.");
            var before = editor.CreateDraft();
            editor.Bones.First(b => b.IsAvailable).Value += 0.01f;
            var scalar = editor.Categories.SelectMany(c => c.SliderGroups).SelectMany(g => g.Scalars).First();
            scalar.Value += 0.125f;
            var after = editor.CreateDraft();
            TestAssert.True(!before.FinalSkeleton.SequenceEqual(after.FinalSkeleton) &&
                !before.MaterialOverrides.Scalars.SequenceEqual(after.MaterialOverrides.Scalars) &&
                before.BakedLods[0].SequenceEqual(after.BakedLods[0]) && after.MorphFeatures.Count == 0,
                "Bone and material edits should leave the imported sculpt intact.");
        }
        catch (FileNotFoundException ex) when (string.Equals(Path.GetFileName(ex.FileName), "umodel.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new TestSkippedException("Legendary Explorer's UModel is required to export the Player glTF fixture.");
        }
        finally { directory.Delete(recursive: true); }
    });

    private static void CompatibleRonRouting() => RunWithDispatcher(async () =>
    {
        var ron = Path.Combine(Path.GetTempPath(), $"MFE-CompatibleRon-{Guid.NewGuid():N}.ron");
        try
        {
            var head = new MorphFacePackageContextService().CapturePlayerDefaultHead(MorphFaceGame.LE1, StandalonePlayerSex.Female);
            foreach (var featuresOnly in new[] { false, true })
            {
                void Write(RonExportProvenance metadata)
                {
                    if (featuresOnly) TseHeadMorphRon.WriteMorphFeatures(ron, head.MorphData, metadata);
                    else TseHeadMorphRon.Write(ron, head, metadata);
                }
                Write(new(RonExportProducer.MFE, MorphFaceGame.LE1, "HMF", true));
                using var reader = new MorphFacePackageReader();
                var dialogs = new StubEditorDialogs
                {
                    MorphImportPath = ron,
                    StandaloneGameChoiceResult = MorphFaceGame.LE2,
                    StandaloneNameChoiceResult = "CompatibleHead"
                };
                using var shell = CreateMainWindowViewModel(reader, dialogs);
                await shell.OpenDroppedFileAsync(ron);
                TestAssert.Equal(1, dialogs.StandaloneGameChoiceCount);
                TestAssert.True(!shell.HasError && shell.Editor is not null && shell.SelectedFace?.ProfileKey == "le2-human-female",
                    shell.ErrorMessage ?? "Opening the LE1 RON ignored the selected LE2 game.");
                dialogs.StandaloneNameChoiceResult = "AdditionalHead";
                await ((AsyncRelayCommand)shell.ImportMorphCommand).ExecuteAsync();
                TestAssert.True(!shell.HasError && shell.SelectedFace?.ProfileKey == "le2-human-female",
                    shell.ErrorMessage ?? "The Import menu did not reuse the active game.");
                TestAssert.Equal(1, dialogs.StandaloneGameChoiceCount);
                if (!featuresOnly) TestAssert.Equal(2, shell.Faces.Count);
                var importFace = featuresOnly ? shell.ImportMorphFeaturesRonCommand : shell.ImportMorphFaceRonCommand;
                TestAssert.True(importFace.CanExecute(null), "The open face did not enable RON import.");
                await ((AsyncRelayCommand)importFace).ExecuteAsync();
                TestAssert.True(!shell.HasError, shell.ErrorMessage ?? "Importing the compatible LE1 RON into the LE2 face failed.");
                var draft = shell.Editor!.CreateDraft();
                foreach (var incompatible in new[]
                {
                    new RonExportProvenance(RonExportProducer.MFE, MorphFaceGame.LE3, "HMF", true),
                    new RonExportProvenance(RonExportProducer.MFE, MorphFaceGame.LE1, "HMM", true)
                })
                {
                    Write(incompatible);
                    await ((AsyncRelayCommand)importFace).ExecuteAsync();
                    TestAssert.True(shell.HasError && MorphFaceEditorStateComparer.Equals(draft, shell.Editor!.CreateDraft()),
                        "An incompatible game or head profile changed the active face.");
                }
            }
        }
        finally { if (File.Exists(ron)) File.Delete(ron); }
    });

    private static void MatchingFullRonKeepsHistory() => RunWithDispatcher(async () =>
    {
        static MorphFaceDocument Canonical(MorphFaceDocument draft)
        {
            static AssetIdentity? Reference(AssetIdentity? asset) => asset is null ? null : asset with
            { InstancedPath = TextureCatalogPicker.CanonicalPath(asset.InstancedPath, asset.PackagePath), PackagePath = "", UIndex = 0 };
            return draft with
            {
                HairMeshReference = Reference(draft.HairMeshReference),
                OtherMeshReferences = draft.OtherMeshReferences.Select(Reference).ToArray(),
                MaterialOverrides = draft.MaterialOverrides with
                { Textures = draft.MaterialOverrides.Textures.Select(value => value with { TextureReference = Reference(value.TextureReference) }).ToArray() }
            };
        }
        var directory = Path.Combine(Path.GetTempPath(), $"MFE-RonUndo-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "Career.pcsav");
            File.Copy(PcsavHeadMorphTests.Fixtures().Single(path => Path.GetFileName(path) == "LE3-Male-Custom.pcsav"), source);
            var originalBytes = File.ReadAllBytes(source);
            var ron = Path.Combine(directory, "Head.ron");
            using var reader = new MorphFacePackageReader();
            var dialogs = new StubEditorDialogs { MorphImportPath = ron };
            using var shell = CreateMainWindowViewModel(reader, dialogs);
            await shell.OpenDroppedFileAsync(source);
            TestAssert.True(!shell.HasError && shell.Editor is not null, shell.ErrorMessage ?? "Career setup failed.");
            var editor = shell.Editor!;
            var initial = editor.CreateDraft();
            var feature = editor.Features.First(value => value.IsEditable);
            var scalar = editor.Material.Scalars.First();
            var bone = editor.Bones.First(value => value.IsAvailable);
            feature.Value += 0.03f;
            scalar.Value += 0.125f;
            bone.Value += 0.01f;
            var desired = editor.CreateDraft();
            var head = new HeadMorphPayload(desired.HairMeshReference?.InstancedPath ?? "None",
                desired.OtherMeshReferences.OfType<AssetIdentity>().Select(value => value.InstancedPath).ToArray(),
                new(desired.MorphFeatures, desired.FinalSkeleton, desired.BakedLods),
                new(desired.MaterialOverrides.Scalars, desired.MaterialOverrides.Vectors, desired.MaterialOverrides.Textures));
            TseHeadMorphRon.Write(ron, head, new(RonExportProducer.MFE, MorphFaceGame.LE3, "HMM", true));
            editor.UndoCommand.Execute(null);
            editor.UndoCommand.Execute(null);
            editor.UndoCommand.Execute(null);
            TestAssert.True(MorphFaceEditorStateComparer.Equals(initial, editor.CreateDraft()), "Setup did not undo cleanly.");
            scalar.Value += 0.0625f;
            var beforeImport = editor.CreateDraft();
            var clears = 0;
            shell.PreviewCleared += (_, _) => clears++;
            await ((AsyncRelayCommand)shell.ImportMorphFaceRonCommand).ExecuteAsync();
            TestAssert.True(!shell.HasError, shell.ErrorMessage ?? "Full import failed.");
            TestAssert.True(ReferenceEquals(editor, shell.Editor) && clears == 0,
                "A reproducible full RON import reloaded the editor and discarded history.");
            TestAssert.True(MorphFaceEditorStateComparer.Equals(Canonical(desired), Canonical(editor.CreateDraft())), "Import did not restore the complete head.");
            editor.UndoCommand.Execute(null);
            TestAssert.True(MorphFaceEditorStateComparer.Equals(beforeImport, editor.CreateDraft()), "Full import was not one Undo step.");
            editor.UndoCommand.Execute(null);
            TestAssert.True(MorphFaceEditorStateComparer.Equals(initial, editor.CreateDraft()), "Import lost the preceding edit history.");
            editor.RedoCommand.Execute(null);
            editor.RedoCommand.Execute(null);
            TestAssert.True(MorphFaceEditorStateComparer.Equals(Canonical(desired), Canonical(editor.CreateDraft())), "Redo lost imported head data.");
            TestAssert.True(originalBytes.SequenceEqual(File.ReadAllBytes(source)), "Import wrote to the native save.");
            var sculpted = head.MorphData.BakedLods.Select(lod => lod.ToArray()).ToArray();
            if (sculpted.Length < 2) sculpted = [.. sculpted, [new Vector3(1, 2, 3)]];
            else sculpted[1][0] += new Vector3(1, 0, 0);
            TseHeadMorphRon.Write(ron, head with { MorphData = head.MorphData with { BakedLods = sculpted } },
                new(RonExportProducer.MFE, MorphFaceGame.LE3, "HMM", true));
            var beforeFallback = shell.Editor;
            await ((AsyncRelayCommand)shell.ImportMorphFaceRonCommand).ExecuteAsync();
            TestAssert.True(!shell.HasError && !ReferenceEquals(beforeFallback, shell.Editor), shell.ErrorMessage ?? "A lower-LOD sculpt bypassed full-data import.");
            TestAssert.True(shell.Editor!.CreateDraft().BakedLods[1].SequenceEqual(sculpted[1]), "Fallback discarded the sculpted lower LOD.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    });

    private static void RonDropUsesCapturedFile() => RunWithDispatcher(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"MFE-CapturedRon-{Guid.NewGuid():N}.ron");
        const string changed = "(lod0_vertices: [],)";
        try
        {
            var head = new MorphFacePackageContextService().CapturePlayerDefaultHead(MorphFaceGame.LE2, StandalonePlayerSex.Male);
            TestFixtures.WriteLexRon(path, head, MorphFaceGame.LE2, "HMM", true);
            var legacySyntax = File.ReadAllText(path).Replace(",\r\n", "\r\n").Replace(",\n", "\n");
            File.WriteAllText(path, legacySyntax, Encoding.Unicode);
            using var reader = new MorphFacePackageReader();
            var dialogs = new StubEditorDialogs
            {
                StandaloneGameChoiceResult = MorphFaceGame.LE2,
                StandaloneNameChoiceResult = "MFE_CapturedRon",
                RonImportDestinationChoiceResult = new(RonImportDestination.PlayerWorkspace, null),
                StandaloneGameChoiceAction = () => File.WriteAllText(path, changed)
            };
            using var shell = CreateMainWindowViewModel(reader, dialogs);
            await shell.OpenDroppedFileAsync(path);
            TestAssert.True(!shell.HasError && shell.Editor is not null, shell.ErrorMessage ?? "Captured head did not open.");
            TestAssert.Equal(1, dialogs.StandaloneGameChoiceCount);
            TestAssert.Equal(1, dialogs.RonImportDestinationChoiceCount);
            TestAssert.True(shell.Editor!.CreateDraft().BakedLods[0].SequenceEqual(head.MorphData.BakedLods[0]),
                "Changing the source during destination selection changed the captured import.");
            shell.Editor.Material.Scalars.First().Value += 0.125f;
            await ((AsyncRelayCommand)shell.SaveCommand).ExecuteAsync();
            TestAssert.True(shell.HasError && shell.IsDirty && File.ReadAllText(path) == changed,
                "Saving the captured import overwrote a subsequently changed source.");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    });

    private static void RonExportRejectsNonFiniteFields() => RunWithDispatcher(async () =>
    {
        var root = Path.Combine(Path.GetTempPath(), $"MFE-RonNonFinite-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "Source.pcc");
            File.Copy(Path.GetFullPath(Path.Combine("fixtures", "Global Morphs", "LE1 GlobalMorphs.pcc")), source);
            var facePath = MorphFaceReferenceInspector.Inspect(source).First(face =>
                face.BaseHeadPath?.Contains("HMM", StringComparison.OrdinalIgnoreCase) == true).FacePath;
            using (var package = MEPackageHandler.OpenMEPackage(source, forceLoadFromDisk: true))
            {
                var face = package.FindExport(facePath, "BioMorphFace")!;
                var material = (ExportEntry)face.GetProperty<ObjectProperty>("m_oMaterialOverrides")!.ResolveToEntry(package);
                var scalars = material.GetProperty<ArrayProperty<StructProperty>>("m_aScalarOverrides")!;
                scalars.Add(new StructProperty("ScalarParameter", false,
                    new NameProperty("MFE_NativeNaN", "nName"), new FloatProperty(float.NaN, "sValue")));
                material.WriteProperty(scalars);
                package.Save(source);
            }
            var before = PackageFingerprint.Capture(source);
            var destination = Path.Combine(root, "Head.ron");
            File.WriteAllText(destination, "previous export");
            using var reader = new MorphFacePackageReader();
            using var shell = CreateMainWindowViewModel(reader, new StubEditorDialogs { RonExportPath = destination });
            await shell.OpenDroppedFileAsync(source);
            shell.SelectedFace = shell.Faces.Single(face => face.InstancedPath == facePath);
            TestAssert.True(shell.ExportMorphRonCommand.CanExecute(null), "Fixture did not reach the RON export command.");
            await ((AsyncRelayCommand)shell.ExportMorphRonCommand).ExecuteAsync();
            TestAssert.True(shell.HasError && File.ReadAllText(destination) == "previous export",
                "RON export published unreadable nonfinite values over the previous export.");
            TestAssert.Equal(before, PackageFingerprint.Capture(source));
        }
        finally { Directory.Delete(root, recursive: true); }
    });

    private static void WriteCustomMesh(string meshPath) =>
        new PSK
        {
            Points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)],
            Wedges = [new() { PointIndex = 0 }, new() { PointIndex = 1, U = 1 }, new() { PointIndex = 2, V = 1 }],
            Faces = [new() { WedgeIdx0 = 0, WedgeIdx1 = 1, WedgeIdx2 = 2, MatIndex = 1 },
                new() { WedgeIdx0 = 0, WedgeIdx1 = 1, WedgeIdx2 = 2, MatIndex = 3 }],
            Materials = [new() { Name = "Unused" }, new() { Name = "Head A" }, new() { Name = "Unused" }, new() { Name = "Head B" }],
            Bones = [], Weights = [], VertexNormals = []
        }.ToFile(meshPath);

    private static void CustomMeshHairControls() => RunWithDispatcher(async () =>
    {
        if (!InstalledGameAssetResolver.GetOfficialPackages(MorphFaceGame.LE1)
                .TryGetValue("BIOG_HMM_HIR_PRO_R.pcc", out var package))
            throw new TestSkippedException("Missing LE1 short hair package.");
        var directory = Directory.CreateTempSubdirectory("MFE-CustomHair-");
        try
        {
            var path = Path.Combine(directory.FullName, "Head.psk");
            WriteCustomMesh(path);
            using var reader = new MorphFacePackageReader();
            var evidence = reader.LoadDetachedAttachment(package, "Short02.HMM_HIR_PROShort02_MDL");
            var dialogs = new StubEditorDialogs { StandaloneGameChoiceResult = MorphFaceGame.LE1, StandaloneNameChoiceResult = "Custom" };
            using var shell = CreateMainWindowViewModel(reader, dialogs, customMaterials: new HairCatalogue(evidence.Mesh.Source));
            await shell.OpenDroppedFileAsync(path);
            var editor = shell.Editor ?? throw new Exception(shell.ErrorMessage ?? "Custom mesh did not open.");
            // Registry refresh cancels pending hover loads. Let the empty test registry finish first.
            for (var i = 0; i < 500 && !editor.IsMeshDatabaseUnavailable; i++) await Task.Delay(10);
            var hair = editor.HairMesh.Options.Single(option => option.Identity == evidence.Mesh.Source);
            bool HasHair() => editor.Categories.Any(category => category.Key == "hair");
            TestAssert.True(!HasHair(), "An empty mesh already has hair controls.");
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var expectHair = true;
            shell.PreviewSceneReady += (scene, _) =>
            {
                if (scene.Meshes.Any(mesh => mesh.IsAttachment) == expectHair)
                    ready.TrySetResult();
            };
            editor.HairMesh.Preview(hair);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
            TestAssert.True(!HasHair(), "Hover published hair controls before selection.");
            ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            editor.HairMesh.Commit(hair);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
            TestAssert.True(HasHair(), "Selecting hair without an assigned material did not expose Hair.");
            const string parameter = "HED_Hair_Colour_Vector";
            var colour = editor.Material.Vectors.Single(value =>
                MaterialParameterControlKey.ParameterName(value.Name) == parameter);
            var tint = new Vector4(.7f, .1f, .3f, 1);
            Vector4? preview = null;
            shell.PreviewMaterialReady += update =>
                preview = update.Materials.Values.FirstOrDefault(m => m.Vectors.ContainsKey(parameter))?.Vectors[parameter];
            await editor.MergeMaterialDataAsync(new([], [new(colour.Name, tint)], []));
            TestAssert.Equal(tint, colour.Value);
            TestAssert.Equal<Vector4?>(tint, preview);
            TestAssert.Equal(0, editor.CustomMaterials!.Assignments.Count);
            expectHair = false;
            ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            editor.HairMesh.Commit(editor.HairMesh.Options.First(option => option.Identity is null));
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
            TestAssert.True(!HasHair(), "Removing the last hair material left stale controls.");
        }
        finally { directory.Delete(recursive: true); }
    });

    private static void CustomMeshMaterialRonIgnoresSlots() => RunWithDispatcher(async () =>
    {
        var directory = Path.Combine(Path.GetTempPath(), $"MFE-CustomMaterialDrop-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var meshPath = Path.Combine(directory, "Custom.psk");
            var ronPath = Path.Combine(directory, "Parameters.ron");
            WriteCustomMesh(meshPath);
            var sourceBytes = File.ReadAllBytes(meshPath);
            var template = MaterialTestFixtures.CreateSession().Materials.Materials.Values.First();
            var option = new CustomMaterialAssignmentOption("human-test", "Human", "human", "head", HeadMaterialFamily.Skin, template)
                { ParameterScopeKey = "human", ParameterScopeLabel = "Human" };
            using var reader = new MorphFacePackageReader();
            var dialogs = new StubEditorDialogs { StandaloneGameChoiceResult = MorphFaceGame.LE1, StandaloneNameChoiceResult = "Custom" };
            using var shell = CreateMainWindowViewModel(reader, dialogs, customMaterials: new MaterialDropCatalogue(option));
            await shell.OpenDroppedFileAsync(meshPath);
            var editor = shell.Editor ?? throw new Exception(shell.ErrorMessage ?? "Custom mesh did not open.");
            shell.ExtendedSliders = true;
            foreach (var slot in editor.CustomMaterialSlots)
            {
                slot.Selected = slot.Options.Single(value => value.Assignment == option);
                TestAssert.True(editor.Material.Scalars.Count > 0 && editor.Material.Scalars.All(value => value.Minimum == -value.Maximum),
                    "A material assignment lost the checked Extended Sliders preference.");
            }
            var firstSlot = editor.CustomMaterialSlots.First();
            firstSlot.Selected = firstSlot.Options[0];
            firstSlot.Selected = firstSlot.Options.Single(value => value.Assignment == option);
            TestAssert.True(shell.ExtendedSliders && editor.Material.Scalars.All(value => value.Minimum == -value.Maximum),
                "Replacing a material assignment lost its signed ranges.");
            shell.ExtendedSliders = false;
            TestAssert.True(editor.Material.Scalars.All(value => value.Minimum == value.RandomisationMinimum),
                "Unchecking Extended Sliders did not restore material ranges.");
            shell.ExtendedSliders = true;
            var workspace = editor.CustomMaterials!;
            var assignments = workspace.Assignments.ToArray();
            var original = editor.CreateDraft();
            var before = MaterialRonCodec.WriteMfe(MeshMaterialFileService.Capture(workspace, MorphFaceGame.LE1, "Before",
                editor.Material.CaptureInterchangeData()));
            var values = new MorphFaceMaterialData([new("HED_Norm_Blend", 0.875f), new("Unsupported", 9)],
                [new("SkinTone", new(0.2f, 0.3f, 0.4f, 1)), new("HED_Norm_Blend", Vector4.Zero)],
                [new("HED_Diff", null), new("UnsupportedTexture", new("missing.pcc", "Missing.Texture", 1, "Texture2D"))]);
            var faceFile = FaceMaterialFileService.Capture(MorphFaceGame.LE1, "Face", values);
            var scopedFile = faceFile with { Parameters = new Dictionary<string, MorphFaceMaterialData> { ["human"] = values } };
            var document = scopedFile with
            {
                Slots = [new(0, "Other mesh", "not-installed", "Unused assignment", "human", HeadMaterialFamily.Skin)]
            };
            File.WriteAllText(ronPath, MaterialRonCodec.WriteMfe(document));
            await shell.OpenDroppedFileAsync(ronPath);
            TestAssert.True(!shell.HasError && ReferenceEquals(editor, shell.Editor), shell.ErrorMessage ?? "Material drop replaced the editor.");
            TestAssert.True(assignments.SequenceEqual(workspace.Assignments), "Parameter import changed material assignments.");
            foreach (var material in editor.Material.Materials.Materials.Values)
            {
                TestAssert.Near(0.875f, material.Scalars["HED_Norm_Blend"], 0);
                TestAssert.Equal(new Vector4(0.2f, 0.3f, 0.4f, 1), material.Vectors["SkinTone"]);
                TestAssert.True(!material.Scalars.ContainsKey("Unsupported") && !material.Vectors.ContainsKey("HED_Norm_Blend"),
                    "Import added an unsupported parameter or changed its kind.");
            }
            TestAssert.True(editor.IsDirty && dialogs.LastInformation is null, "Unsupported values produced warnings or import lost dirty state.");
            TestAssert.True(editor.Material.CaptureInterchangeData().Scalars.All(value => !value.Name.Contains("Unsupported")),
                "Ignored parameter was retained for export.");
            editor.UndoCommand.Execute(null);
            TestAssert.Equal(before, MaterialRonCodec.WriteMfe(MeshMaterialFileService.Capture(workspace, MorphFaceGame.LE1,
                "Before", editor.Material.CaptureInterchangeData())));
            TestAssert.True(assignments.SequenceEqual(workspace.Assignments), "Undo changed slot assignments.");
            editor.RedoCommand.Execute(null);
            TestAssert.Near(0.875f, editor.Material.Scalars.Single(value => value.Name == MaterialParameterControlKey.Create("human", "HED_Norm_Blend")).Value, 0);
            editor.UndoCommand.Execute(null);
            TestAssert.True(original.BakedLods[0].SequenceEqual(editor.CreateDraft().BakedLods[0]) && sourceBytes.SequenceEqual(File.ReadAllBytes(meshPath)),
                "Material import changed geometry or the source mesh.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    });

    private static void PskAutomaticallyReducesInfluences() => RunWithDispatcher(async () =>
    {
        var directory = Path.Combine(Path.GetTempPath(), $"MFE-PskWeights-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var targetPath = Path.Combine(directory, "ManyWeights.psk");
            var mesh = new PSK
            {
                Points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)],
                Wedges = [new() { PointIndex = 0 }, new() { PointIndex = 1, U = 1 }, new() { PointIndex = 2, V = 1 }],
                Faces = [new() { WedgeIdx0 = 0, WedgeIdx1 = 1, WedgeIdx2 = 2, MatIndex = 0 }],
                Materials = [new() { Name = "Skin" }],
                Bones = Enumerable.Range(0, 6).Select(i => new LegendaryExplorerCore.Unreal.PSA.PSABone
                    { Name = i == 0 ? "root" : $"bone{i}", ParentIndex = i == 0 ? -1 : 0 }).ToList(),
                Weights = [.. Enumerable.Range(0, 6).Select(i => new PSK.PSKWeight { Point = 0, Bone = i, Weight = (i + 1) / 21f }),
                    new() { Point = 1, Bone = 0, Weight = 1 }, new() { Point = 2, Bone = 0, Weight = 1 }],
                VertexNormals = []
            };
            mesh.ToFile(targetPath);
            var targetBytes = File.ReadAllBytes(targetPath);
            using var reader = new MorphFacePackageReader();
            var dialogs = new StubEditorDialogs { StandaloneGameChoiceResult = MorphFaceGame.LE1, StandaloneNameChoiceResult = "Custom" };
            using var shell = CreateMainWindowViewModel(reader, dialogs);
            MorphFaceEditor.Rendering.HeadPreviewScene? scene = null;
            shell.PreviewSceneReady += (value, _) => scene = value;
            await shell.OpenDroppedFileAsync(targetPath);
            TestAssert.True(!shell.HasError && shell.IsDetachedMeshWorkspace && shell.Editor is { CanEditBones: true },
                shell.ErrorMessage ?? "The PSK did not open as a rigged custom mesh.");
            TestAssert.Equal(Loc.Format("loc_MeshImport_BoneWeightsReduced", 1), dialogs.LastInformation);
            var vertex = scene!.Meshes.Single().Vertices[0];
            var weights = vertex.BoneWeights;
            TestAssert.True(weights.X > 0 && weights.Y > 0 && weights.Z > 0 && weights.W > 0 &&
                Math.Abs(weights.X + weights.Y + weights.Z + weights.W - 1) < 0.0001f,
                "Imported mesh did not retain four normalized influences in the preview.");
            TestAssert.True(new[] { vertex.BoneIndex0, vertex.BoneIndex1, vertex.BoneIndex2, vertex.BoneIndex3 }
                .Order().SequenceEqual(new uint[] { 2, 3, 4, 5 }), "Imported mesh did not retain the strongest four bones.");
            TestAssert.True(targetBytes.SequenceEqual(File.ReadAllBytes(targetPath)), "Import changed the source file.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    });

    private sealed class HairCatalogue(AssetIdentity hair) : ICustomMaterialTemplateCatalog
    {
        public CustomMaterialTemplateCatalogResult Load(MorphFaceGame game) => new([], [], [hair]);
    }

    private sealed class MaterialDropCatalogue(CustomMaterialAssignmentOption option) : ICustomMaterialTemplateCatalog
    {
        public CustomMaterialTemplateCatalogResult Load(MorphFaceGame game) => new([option], [], []);
    }
}
