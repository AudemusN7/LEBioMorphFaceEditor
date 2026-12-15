using MorphFaceEditor.Core.Deformation;
using System.Numerics;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Editing;
using MorphFaceEditor.Core.Services;
using MorphFaceEditor.ViewModels;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.Services;
using MorphFaceEditor.Infrastructure;
using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Unreal;
using LegendaryExplorerCore.Unreal.BinaryConverters;
using MorphFaceEditor.LegendaryExplorer.TextureRegistry;

using static MorphFaceEditor.Tests.UiTestFixtures;

namespace MorphFaceEditor.Tests;

internal static class UiProfileTests
{
    internal static IReadOnlyList<TestCase> All { get; } =
    [
        new("unsupported profiles keep unsafe geometry controls unavailable", UnsupportedProfilesKeepGeometryClosed),
        new("Female Batarian preview and RON use the resolved head fingerprint", FemaleBatarianUsesVerifiedHead),
        new("Female Batarian cross-game RON uses the destination morph head", FemaleBatarianCrossGameRon),
        new("TUF face with mismatched bake remains a material preview", LegacyTufPlaceholderRemainsMaterialPreview),
        new("native Turian and Krogan loads preserve unknown authored rows without controls", UnknownAuthoredRowsRemainLoadable),
        new("ALN loads preserve authored bakes without a target set, including static faces", TargetlessAlnPreservesAuthoredGeometry),
        new("malformed LE3 HMF hair and inert HMM eye metadata remain hidden", MalformedAndInertTargetsStayHidden),
        new("human hair material controls have their own category", HumanHairMaterialCategory),
        new("Custom exposes the authored LE1 hair diffuse sampler", CustomExposesNativeHairDiffuse)
    ];

    private static void CustomExposesNativeHairDiffuse()
    {
        var profile = new DetachedMeshFeatureMetadataCatalog();
        TestAssert.True(profile.IsMaterialVisible(HeadMorphMaterialParameterPolicy.AnonymousHairDiffuseParameter,
                MaterialParameterKind.Texture), "The authored hair diffuse sampler was hidden in Custom Mode.");
        TestAssert.True(!profile.IsMaterialVisible("MaterialExpressionTextureSampleParameter2D_63",
                MaterialParameterKind.Texture), "An unrelated anonymous texture gained a Custom control.");
    }

    private static void HumanHairMaterialCategory()
    {
        foreach (var game in new[] { MorphFaceGame.LE1, MorphFaceGame.LE2, MorphFaceGame.LE3 })
        foreach (IHeadEditorUiProfile profile in new IHeadEditorUiProfile[]
                 { MorphFaceMetadataCatalogRegistry.HumanMaleFor(game), MorphFaceMetadataCatalogRegistry.HumanFemaleFor(game) })
        {
            TestAssert.Equal(1, profile.Categories.Count(category => category.Key == HumanMaleFeatureMetadataCatalog.Hair));
            foreach (var (name, kind) in new[]
                     {
                         ("HED_Hair_Colour_Vector", MaterialParameterKind.Vector),
                         ("Highlight1Color", MaterialParameterKind.Vector),
                         ("Hightlight1Intensity", MaterialParameterKind.Scalar),
                         ("Hair_Spec_Aniso_Exp_Scalar", MaterialParameterKind.Scalar),
                         ("HAIR_Diff", MaterialParameterKind.Texture),
                         ("HAIR_ADDN_Diff", MaterialParameterKind.Texture),
                         ("Hair_Stack", MaterialParameterKind.Texture)
                     })
            {
                TestAssert.Equal(HumanMaleFeatureMetadataCatalog.Hair, profile.GetMaterialCategory(name, kind));
                TestAssert.Equal("hair", profile.GetMaterialSubcategory(name, kind));
                TestAssert.True(profile.IsMaterialVisible(name, kind), $"{game}: {name} was hidden by the profile.");
            }
            foreach (var name in new[] { "HED_Scalp_Mask_Scalar", "HAIR_Mask_Alpha_Scalar", "HED_Scalp_BuzzCut_Alpha_Scalar" })
            {
                TestAssert.Equal(HumanMaleFeatureMetadataCatalog.Additions,
                    profile.GetMaterialCategory(name, MaterialParameterKind.Scalar));
                TestAssert.Equal("scalp", profile.GetMaterialSubcategory(name, MaterialParameterKind.Scalar));
            }
        }
        TestAssert.True(MorphFaceMetadataCatalogRegistry.AsariParent.Categories.All(category => category.Key != "hair"),
            "The human hair category leaked into the Asari profile.");
    }

    private static void LegacyTufPlaceholderRemainsMaterialPreview() => WpfTestDispatcher.Invoke(() => RunWithDispatcher(async () =>
    {
        var path = TufInstalledDonorFixture.CreateMismatchedBakeCopy();
        try
        {
            var originalHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path));
            var catalog = await new MorphFaceCatalogService().ReadAsync(path);
            var face = catalog.Faces.Single(value => value.ProfileKey == "le3-female-turian" && value.ObjectName == "TUF_Authored_Neutral");
            var original = new MorphFacePackageContextService().CaptureMorphData(path, face.InstancedPath);
            using var reader = new MorphFacePackageReader();
            using var shell = CreateMainWindowViewModel(reader);
            await shell.OpenDroppedFileAsync(path);
            shell.SelectedFace = shell.Faces.Single(value => value.InstancedPath == face.InstancedPath);
            await ((AsyncRelayCommand)shell.LoadSelectedFaceCommand).ExecuteAsync();
            var editor = shell.Editor ?? throw new Exception(shell.ErrorMessage ?? "Legacy TUF face failed to load.");
            TestAssert.True(shell.HasPreview && !shell.HasError, "Legacy TUF face did not publish a material preview.");
            TestAssert.True(!editor.CanEditMorphFeatures && editor.Bones.Count == 0 && editor.Features.Count == 0,
                "Legacy TUF placeholder geometry became editable.");
            TestAssert.True(editor.AllowsMaterialRandomisation, "Legacy TUF placeholder lost material editing.");
            var draft = editor.CreateDraft();
            PackageTestFixtures.AssertMorphEqual(original, new MorphFaceMorphData(draft.MorphFeatures, draft.FinalSkeleton, draft.BakedLods));
            TestAssert.True(originalHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))),
                "Loading the legacy TUF face changed its source PCC.");
        }
        finally { File.Delete(path); }
    }));

    private static void UnknownAuthoredRowsRemainLoadable()
    {
        const string unknown = "UnrecognisedAuthoredFeature";
        var fixturePath = PackageTestFixtures.FixturePath("LE2 GlobalMorphs.pcc");
        var original = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fixturePath));
        foreach (var archetype in new[] { "turian", "krogan" })
            PackageTestFixtures.WithPackageCopy("LE2 GlobalMorphs.pcc", path => RunWithDispatcher(async () =>
            {
                var catalog = await new MorphFaceCatalogService().ReadAsync(path);
                var selected = catalog.Faces.First(face => face.ProfileKey == "le2-" + archetype);
                using (var package = MEPackageHandler.OpenMEPackage(path, forceLoadFromDisk: true))
                {
                    var face = package.FindExport(selected.InstancedPath, "BioMorphFace")!;
                    var properties = face.GetProperties();
                    properties.GetProp<ArrayProperty<StructProperty>>("m_aMorphFeatures")!.Add(
                        new StructProperty("MorphFeature", false,
                            new NameProperty(unknown, "sFeatureName"), new FloatProperty(0, "Offset")));
                    face.WriteProperties(properties);
                    package.Save();
                }
                var authoredSource = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path));
                using var reader = new MorphFacePackageReader();
                using var shell = CreateMainWindowViewModel(reader);
                TestAssert.True(shell.CanOpenDroppedFile(path), "The authored PCC was not accepted by normal file drop.");
                await shell.OpenDroppedFileAsync(path);
                shell.SelectedFace = shell.Faces.Single(face => face.InstancedPath == selected.InstancedPath);
                TestAssert.True(shell.LoadSelectedFaceCommand.CanExecute(null), "The authored face could not be selected for loading.");
                await ((AsyncRelayCommand)shell.LoadSelectedFaceCommand).ExecuteAsync();
                var editor = shell.Editor ?? throw new Exception(shell.ErrorMessage ?? "The authored face failed to load.");
                TestAssert.True(shell.HasPreview && !shell.HasError, "The authored face did not publish a usable preview.");
                TestAssert.Equal(0f, editor.CreateDraft().MorphFeatures.Single(value => value.Name == unknown).Offset);
                TestAssert.True(editor.Features.All(value => value.Name != unknown), "An unresolved authored row became a morph control.");
                TestAssert.True(authoredSource.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))),
                    "Loading the authored face changed its source PCC.");
            }));
        TestAssert.True(original.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fixturePath))),
            "The native fixture changed during authored-row loading.");
    }

    private static void UnsupportedProfilesKeepGeometryClosed()
    {
        using var reader = new MorphFacePackageReader();
        const string key = "le2-vorcha";
        var profile = MorphFaceProfileRegistry.CreateDefault().Profiles.Single(value => value.Key == key);
        using var editor = CreateEditor(reader, profile.GetUiProfile(), key);
        TestAssert.Equal(0, editor.Features.Count);
        TestAssert.True(editor.Bones.Count > 0, "Vorcha lost its valid rig.");
        TestAssert.True(!editor.AllowsMorphRandomisation && !editor.RandomiseMorphs,
            "Vorcha exposed unsafe morph randomisation.");
        editor.RandomiseMorphs = true;
        TestAssert.True(!editor.RandomiseMorphs, "Vorcha accepted unsafe morph randomisation.");
        TestAssert.True(editor.AllowsMaterialRandomisation, "Vorcha lost material editing.");
    }

    private static void FemaleBatarianUsesVerifiedHead() => WpfTestDispatcher.Invoke(() => RunWithDispatcher(async () =>
    {
        const MorphFaceGame game = MorphFaceGame.LE2;
        var source = PackageTestFixtures.FixturePath(Path.Combine("BAF", "BAF LE2.pcc"));
        if (!File.Exists(source)) throw new TestSkippedException($"Missing approved BAF fixture: {source}");
        var directory = Directory.CreateTempSubdirectory("MFE-BAF-UI-").FullName;
        try
        {
            var valid = Path.Combine(directory, "Verified.pcc");
            var wrong = Path.Combine(directory, "DifferentMesh.pcc");
            var legacy = Path.Combine(directory, "Legacy.pcc");
            foreach (var path in new[] { valid, wrong, legacy }) File.Copy(source, path);
            var facePath = MorphFaceReferenceInspector.Inspect(valid).Single(f =>
                f.FacePath.EndsWith(".BAF_Authored_Neutral", StringComparison.OrdinalIgnoreCase)).FacePath;
            using (var package = MEPackageHandler.OpenMEPackage(wrong, forceLoadFromDisk: true))
            {
                var mesh = package.Exports.Single(e => e.ClassName == "SkeletalMesh" && e.ObjectName.Name == "BAF_HED_PROMorph_MDL");
                var binary = mesh.GetBinaryData<SkeletalMesh>();
                binary.LODModels[0].VertexBufferGPUSkin.VertexData[0].Position.X += 0.125f;
                mesh.WriteBinary(binary);
                package.Save(compress: false);
            }
            using (var package = MEPackageHandler.OpenMEPackage(legacy, forceLoadFromDisk: true))
            {
                var head = package.Exports.Single(e => e.ClassName == "SkeletalMesh" && e.ObjectName.Name == "BAF_HED_PROBase_MDL");
                package.FindExport(facePath, "BioMorphFace")!.WriteProperty(new ObjectProperty(head.UIndex, "m_oBaseHead"));
                package.Save(compress: false);
            }

            foreach (var (path, editable) in new[] { (valid, true), (legacy, false), (wrong, false) })
            {
                using var reader = new MorphFacePackageReader();
                using var shell = CreateMainWindowViewModel(reader);
                await shell.OpenDroppedFileAsync(path);
                shell.SelectedFace = shell.Faces.Single(f => f.InstancedPath == facePath);
                TestAssert.Equal(editable, shell.SelectedFace.SupportsMorphRonExport);
                await ((AsyncRelayCommand)shell.LoadSelectedFaceCommand).ExecuteAsync();
                var editor = shell.Editor ?? throw new Exception(shell.ErrorMessage ?? "BAF failed to load.");
                TestAssert.True(shell.HasPreview && !shell.HasError && editor.AllowsMaterialRandomisation,
                    $"{Path.GetFileName(path)} lost the material preview.");
                TestAssert.Equal(editable, editor.CanEditMorphFeatures);
                TestAssert.Equal(editable, editor.CanEditBones);
                TestAssert.Equal(editable, editor.Features.Any(f => f.Name == "eyes_Back"));
                TestAssert.Equal(editable, editor.Bones.Count > 0);
                TestAssert.Equal(editable, shell.ExportMorphRonCommand.CanExecute(null));
                TestAssert.Equal(editable, shell.ExportMorphFeaturesRonCommand.CanExecute(null));
            }

            var store = new TextureRegistryStore(new TextureRegistryPaths(Path.Combine(directory, "registry")));
            var snapshot = new TextureRegistrySnapshot(TextureRegistrySnapshot.CurrentSchemaVersion, game,
                DateTimeOffset.UtcNow, 1, []);
            store.WriteAtomic(snapshot);
            MorphFaceTemplateCandidate Candidate(string path, int priority)
            {
                var reference = MorphFaceReferenceInspector.Inspect(path).Single(f => f.FacePath == facePath);
                return new(path, reference.FaceUIndex, facePath, reference.BaseHeadPath, priority, TextureCatalogOrigin.Mod);
            }
            var changed = Candidate(wrong, 20);
            var stale = changed with { FacePath = "BAF.RemovedByUpdate", ExportUIndex = 1 };
            var candidates = new[] { stale, changed, Candidate(legacy, 19), Candidate(valid, 10) };
            var profiles = MorphFaceProfileRegistry.CreateDefault();
            var resolver = new RonNpcDonorResolver(profiles);
            TestAssert.Equal(valid, resolver.Resolve(game, "BAF", candidates, []).PackagePath);
            TestAssert.Equal(wrong, resolver.ResolveMaterialDefault(game, "le2-female-batarian", [changed], [])!.PackagePath);
            var catalog = new TextureCatalogService(store);
            async Task CheckChooser(bool includeVerified)
            {
                var choices = includeVerified ? candidates : candidates[..^1];
                store.WriteModsAtomic(snapshot with { MorphFaceTemplates = choices, MountedPackagePaths = choices.Select(c => c.PackagePath).ToArray() });
                var window = new MorphFaceEditor.Views.StandaloneImportGameWindow(newNpcMode: true, textureCatalog: new TextureCatalogService(store));
                try
                {
                    ((MorphFaceEditor.Controls.GameSelector)window.FindName("TargetGameSelector")).SelectedItem = game;
                    await (Task)typeof(MorphFaceEditor.Views.StandaloneImportGameWindow)
                        .GetMethod("RefreshArchetypesAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                        .Invoke(window, null)!;
                    var box = (System.Windows.Controls.ComboBox)window.FindName("ArchetypeBox");
                    TestAssert.Equal(includeVerified, box.Items.Cast<RonNpcArchetypeOption>().Any(o => o.Key == "BAF"));
                    TestAssert.True(box.Items.Cast<RonNpcArchetypeOption>().Any(o => o.Key == "HMM"),
                        "A stale BAF entry hid unrelated archetypes.");
                }
                finally { window.Close(); }
            }
            await CheckChooser(false);
            await CheckChooser(true);
            using var npcReader = new MorphFacePackageReader();
            var dialogs = new StubEditorDialogs { NewNpcMorphChoiceResult = new(game, "BAF"), StandaloneNameChoiceResult = "BAF_New" };
            using var npc = CreateMainWindowViewModel(npcReader, dialogs, catalog);
            await ((AsyncRelayCommand)npc.NewNpcMorphCommand).ExecuteAsync();
            TestAssert.True(!npc.HasError && npc.Editor is { CanEditMorphFeatures: true, CanEditBones: true },
                npc.ErrorMessage ?? "BAF New NPC did not open an editable face.");

            var ron = Path.Combine(directory, "Features.ron");
            dialogs.RonExportPath = ron;
            npc.Editor!.Features.Single(f => f.Name == "eyes_Back").Value = 0.5f;
            await ((AsyncRelayCommand)npc.ExportMorphFeaturesRonCommand).ExecuteAsync();
            TestAssert.True(!npc.HasError && File.Exists(ron), npc.ErrorMessage ?? "BAF features export failed.");
            using var importReader = new MorphFacePackageReader();
            using var imported = CreateMainWindowViewModel(importReader, new StubEditorDialogs { StandaloneGameChoiceResult = game }, catalog);
            await imported.OpenDroppedFileAsync(ron);
            TestAssert.True(!imported.HasError && imported.Editor is { CanEditMorphFeatures: true },
                imported.ErrorMessage ?? "Features-only RON did not use the verified donor.");
            TestAssert.Equal(0.5f, imported.Editor!.CreateDraft().GetFeatureOffset("eyes_Back"));

            var le1 = PackageTestFixtures.FixturePath(Path.Combine("BAF", "BAF LE1.pcc"));
            if (!File.Exists(le1)) throw new TestPartialException("Missing LE1 BAF source for automatic conversion.");
            store.WriteAtomic(snapshot with { Game = MorphFaceGame.LE1 });
            var conversion = new MorphFaceConversionService(profiles, new MorphTargetCatalog(), new MorphFacePackageContextService(), catalog);
            var converted = conversion.Convert(new(le1, facePath, game, Path.Combine(directory, "Converted.pcc"), true, null));
            using var convertedReader = new MorphFacePackageReader();
            var reopened = convertedReader.Load(converted.SaveResult.PackagePath, converted.SaveResult.FaceInstancedPath, decodeTextures: false);
            TestAssert.True(convertedReader.GetGeometryEditBlockReason(profiles.Require(game, facePath, reopened.BaseHead.Source.InstancedPath),
                reopened.BaseHead) is null, "Automatic conversion did not use the verified donor.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }), TimeSpan.FromMinutes(2));

    private static void FemaleBatarianCrossGameRon() => WpfTestDispatcher.Invoke(() => RunWithDispatcher(async () =>
    {
        var directory = Directory.CreateTempSubdirectory("MFE-BAF-RON-").FullName;
        try
        {
            var store = new TextureRegistryStore(new TextureRegistryPaths(Path.Combine(directory, "registry")));
            var sources = new Dictionary<MorphFaceGame, MorphFaceMeshReferences>();
            foreach (var game in new[] { MorphFaceGame.LE1, MorphFaceGame.LE2 })
            {
                var path = PackageTestFixtures.FixturePath(Path.Combine("BAF", $"BAF {game}.pcc"));
                if (!File.Exists(path)) throw new TestSkippedException($"Missing approved BAF fixture: {path}");
                var donor = MorphFaceReferenceInspector.Inspect(path).Single(face =>
                    face.FacePath.EndsWith(".BAF_Authored_Neutral", StringComparison.OrdinalIgnoreCase));
                sources.Add(game, donor);
                var snapshot = new TextureRegistrySnapshot(TextureRegistrySnapshot.CurrentSchemaVersion, game,
                    DateTimeOffset.UtcNow, 1, []);
                store.WriteAtomic(snapshot);
                store.WriteModsAtomic(snapshot with { MountedPackagePaths = [path], MorphFaceTemplates =
                    [new(path, donor.FaceUIndex, donor.FacePath, donor.BaseHeadPath, 100, TextureCatalogOrigin.Mod)] });
            }
            var catalog = new TextureCatalogService(store);
            foreach (var (sourceGame, targetGame) in new[]
                     { (MorphFaceGame.LE1, MorphFaceGame.LE2), (MorphFaceGame.LE2, MorphFaceGame.LE1) })
            {
                var source = sources[sourceGame];
                var path = Path.Combine(directory, $"{sourceGame}.ron");
                var context = new MorphFacePackageContextService();
                context.ExportRon(source.PackagePath, source.FacePath, path,
                    new RonExportProvenance(RonExportProducer.MFE, sourceGame, "BAF", false));
                var original = TseHeadMorphRon.Read(path).MorphData;
                var dialogs = new StubEditorDialogs { StandaloneGameChoiceResult = targetGame,
                    StandaloneNameChoiceResult = "BAF_CrossGame", MorphImportPath = path };
                using var reader = new MorphFacePackageReader();
                using var shell = CreateMainWindowViewModel(reader, dialogs, catalog);
                await ((AsyncRelayCommand)shell.ImportMorphCommand).ExecuteAsync();
                TestAssert.True(!shell.HasError && shell.Editor is { CanEditMorphFeatures: true, CanEditBones: true },
                    shell.ErrorMessage ?? "Cross-game BAF RON did not open an editable head.");
                var draft = shell.Editor!.CreateDraft();
                var reopened = reader.Load(draft.Source.PackagePath, draft.Source.InstancedPath, decodeTextures: false);
                TestAssert.Equal(targetGame, reopened.Game);
                var profile = MorphFaceProfileRegistry.CreateDefault().Require(targetGame, draft.Source.InstancedPath,
                    reopened.BaseHead.Source.InstancedPath);
                TestAssert.Equal("female-batarian", profile.Archetype);
                TestAssert.True(reader.GetGeometryEditBlockReason(profile, reopened.BaseHead) is null,
                    "Cross-game RON did not bind to the approved destination head.");
                PackageTestFixtures.AssertMorphEqual(original, new MorphFaceMorphData(reopened.Document.MorphFeatures,
                    reopened.Document.FinalSkeleton, reopened.Document.BakedLods));
                TestAssert.True(original.BakedLods[2].Length != reopened.BaseHead.FindLod(2)!.Positions.Length,
                    "Expected a preserved cross-game LOD2 with a different native destination layout.");
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }), TimeSpan.FromMinutes(2));

    private static void TargetlessAlnPreservesAuthoredGeometry()
    {
        var hasNativeOffsetBake = false;
        foreach (var game in new[] { MorphFaceGame.LE2, MorphFaceGame.LE3 })
        PackageTestFixtures.WithPackageCopy($"{game} GlobalMorphs.pcc", path =>
        {
            var profiles = MorphFaceProfileRegistry.CreateDefault();
            var targets = new MorphTargetCatalog();
            var reader = new MorphFacePackageReader();
            using var loader = new MorphFacePreviewLoadService(new HeadPreviewSceneFactory(), targets, profiles, reader);
            var candidates = MorphFaceReferenceInspector.Inspect(path)
                .Where(face => profiles.Find(face.Game, face.FacePath, face.BaseHeadPath)?.Archetype == "vorcha")
                .Select(face => reader.Load(path, face.FacePath, decodeTextures: false))
                .ToArray();
            var authored = candidates.FirstOrDefault(face => face.Document.BakedLods.Count > 0 &&
                               !face.Document.BakedLods[0].SequenceEqual(face.BaseHead.Positions)) ?? candidates.First();
            var offsetCount = candidates.Count(face => face.Document.BakedLods.Count > 0 &&
                !face.Document.BakedLods[0].SequenceEqual(face.BaseHead.Positions));
            hasNativeOffsetBake |= offsetCount > 0;
            Console.WriteLine($"{game} ALN native fixtures: {candidates.Length} faces, " +
                $"{candidates.Count(face => face.Document.BakedLods.Count > 0)} baked, {offsetCount} offset-baked.");
            var loaded = loader.LoadAsync(path, authored.Document.Source.InstancedPath).GetAwaiter().GetResult();
            var session = loaded.EditingSession;
            TestAssert.True(loaded.Profile.TargetSetName is null && targets.Load(loaded.Profile).Count == 0,
                $"{game} ALN still depends on a reconstructed target bundle.");
            if (authored.Document.BakedLods.Count == 0)
            {
                TestAssert.True(!session.CanEditMorphFeatures && !session.CanFixMorph,
                    "A native static ALN face exposed target-based geometry edits.");
                AssertPreviewPositions(authored.BaseHead.Positions, loaded.Scene.Meshes[0].Vertices);
                AssertAuthoredAln(authored.Document, session.CreateDraft(authored.Document.HairMeshReference,
                    authored.Document.OtherMeshReferences, loaded.MaterialEditingSession.CreateOverrides()));
                AssertAlnConversionUnavailable(path, authored.Document.Source.InstancedPath);
                return;
            }
            TestAssert.Equal(MorphFaceGeometryMode.FixedBake, session.GeometryMode);
            TestAssert.True(!session.CanEditMorphFeatures && !session.CanFixMorph,
                $"{game} ALN exposed morph editing or destructive target-based repair.");
            TestAssert.True(session.CanEditBones, $"{game} ALN lost its valid bone rig.");
            AssertPreviewPositions(authored.Document.BakedLods[0], loaded.Scene.Meshes[0].Vertices);
            var explicitRelative = loader.LoadAsync(path, authored.Document.Source.InstancedPath,
                geometryMode: MorphFaceGeometryMode.RelativeBake).GetAwaiter().GetResult();
            TestAssert.Equal(MorphFaceGeometryMode.FixedBake, explicitRelative.EditingSession.GeometryMode);
            TestAssert.True(!explicitRelative.EditingSession.CanEditMorphFeatures &&
                !explicitRelative.EditingSession.CanFixMorph && explicitRelative.EditingSession.CanEditBones,
                "An explicit RON geometry mode bypassed ALN's fixed-bake capabilities.");
            AssertAuthoredAln(authored.Document, explicitRelative.EditingSession.CreateDraft(
                authored.Document.HairMeshReference, authored.Document.OtherMeshReferences,
                explicitRelative.MaterialEditingSession.CreateOverrides()));

            var draft = session.CreateDraft(authored.Document.HairMeshReference,
                authored.Document.OtherMeshReferences, loaded.MaterialEditingSession.CreateOverrides());
            AssertAuthoredAln(authored.Document, draft);
            var bone = session.FinalSkeleton.First();
            session.SetBoneAxis(bone.BoneName, 0, bone.Translation.X + 0.125f);
            draft = session.CreateDraft(draft.HairMeshReference, draft.OtherMeshReferences, draft.MaterialOverrides);
            var expected = authored.Document with { FinalSkeleton = session.FinalSkeleton.ToArray() };
            AssertAuthoredAln(expected, draft);
            new MorphFacePackageWriter().SaveExisting(draft);
            reader.InvalidatePackage(path);
            var saved = reader.Load(path, draft.Source.InstancedPath, decodeTextures: false).Document;
            AssertAuthoredAln(expected, saved);
            AssertAlnConversionUnavailable(path, saved.Source.InstancedPath);

            // Empty feature arrays must not make an absent target set appear safe
            // to edit or offer repair which would erase an authored topography.
            foreach (var baked in new[] { saved.BakedLods, authored.BaseHead.Lods.Select(lod => lod.Positions).ToArray() })
            {
                var noFeatures = saved with { MorphFeatures = [], BakedLods = baked };
                var targetless = new MorphFaceEditingSession(noFeatures, authored.BaseHead, [],
                    metadataOnlyFeatures: loaded.Profile.MetadataOnlyFeatures);
                TestAssert.True(!targetless.CanEditMorphFeatures && !targetless.CanFixMorph,
                    "An empty feature list enabled targetless editing or repair.");
                AssertAuthoredAln(noFeatures, targetless.CreateDraft(noFeatures.HairMeshReference,
                    noFeatures.OtherMeshReferences, noFeatures.MaterialOverrides));
                var relative = new MorphFaceEditingSession(noFeatures, authored.BaseHead, [],
                    metadataOnlyFeatures: loaded.Profile.MetadataOnlyFeatures,
                    geometryMode: MorphFaceGeometryMode.RelativeBake);
                TestAssert.True(!relative.CanEditMorphFeatures && !relative.CanFixMorph && relative.CanEditBones,
                    "A targetless relative-bake session exposed morph controls or lost its valid rig.");
                AssertAuthoredAln(noFeatures, relative.CreateDraft(noFeatures.HairMeshReference,
                    noFeatures.OtherMeshReferences, noFeatures.MaterialOverrides));
            }

            using (var package = MEPackageHandler.OpenMEPackage(path, forceLoadFromDisk: true))
            {
                package.FindExport(draft.Source.InstancedPath, "BioMorphFace")!
                    .WriteBinary(new BioMorphFace { LODs = [] });
                package.Save();
            }
            reader.InvalidatePackage(path);
            var staticFace = loader.LoadAsync(path, draft.Source.InstancedPath).GetAwaiter().GetResult();
            TestAssert.True(!staticFace.EditingSession.CanEditMorphFeatures && !staticFace.EditingSession.CanFixMorph,
                "A static ALN face exposed target-based geometry edits.");
            TestAssert.Equal(0, staticFace.Loaded.Document.BakedLods.Count);
            TestAssert.True(saved.FinalSkeleton.SequenceEqual(staticFace.Loaded.Document.FinalSkeleton),
                "Loading a static ALN face changed its stored skeleton.");
            AssertPreviewPositions(authored.BaseHead.Positions, staticFace.Scene.Meshes[0].Vertices);
        });
        TestAssert.True(hasNativeOffsetBake, "The ALN preservation regression did not exercise a native offset bake.");
    }

    private static void AssertAlnConversionUnavailable(string path, string facePath) =>
        WpfTestDispatcher.Invoke(() => RunWithDispatcher(async () =>
        {
            using var reader = new MorphFacePackageReader();
            using var shell = CreateMainWindowViewModel(reader);
            await shell.OpenDroppedFileAsync(path);
            shell.SelectedFace = shell.Faces.Single(face => face.InstancedPath == facePath);
            TestAssert.True(!shell.ConvertMorphCommand.CanExecute(null),
                "An unloaded ALN face offered approximate morph conversion.");
            await ((AsyncRelayCommand)shell.LoadSelectedFaceCommand).ExecuteAsync();
            TestAssert.True(shell.Editor is not null, shell.ErrorMessage ?? "The ALN face did not load.");
            TestAssert.Equal(0, shell.Editor!.Features.Count);
            TestAssert.True(!shell.ConvertMorphCommand.CanExecute(null),
                "A loaded ALN face offered approximate morph conversion.");
        }));

    private static void AssertPreviewPositions(IReadOnlyList<Vector3> expected,
        IReadOnlyList<MorphFaceEditor.Rendering.HeadPreviewVertex> actual)
    {
        TestAssert.Equal(expected.Count, actual.Count);
        for (var index = 0; index < expected.Count; index++)
            TestAssert.Near(new Vector3(expected[index].Y, expected[index].Z, expected[index].X), actual[index].Position, 0);
    }

    private static void AssertAuthoredAln(MorphFaceDocument expected, MorphFaceDocument actual)
    {
        TestAssert.True(expected.MorphFeatures.SequenceEqual(actual.MorphFeatures), "ALN authored features changed.");
        TestAssert.True(expected.FinalSkeleton.SequenceEqual(actual.FinalSkeleton), "ALN authored skeleton changed.");
        TestAssert.Equal(expected.BakedLods.Count, actual.BakedLods.Count);
        for (var lod = 0; lod < expected.BakedLods.Count; lod++)
            TestAssert.True(expected.BakedLods[lod].SequenceEqual(actual.BakedLods[lod]), $"ALN authored LOD {lod} changed.");
        TestAssert.True(expected.MaterialOverrides.Scalars.OrderBy(value => value.Name)
            .SequenceEqual(actual.MaterialOverrides.Scalars.OrderBy(value => value.Name)), "ALN scalar overrides changed.");
        TestAssert.True(expected.MaterialOverrides.Vectors.OrderBy(value => value.Name)
            .SequenceEqual(actual.MaterialOverrides.Vectors.OrderBy(value => value.Name)), "ALN colour overrides changed.");
        TestAssert.True(expected.MaterialOverrides.Textures.OrderBy(value => value.Name)
            .Select(value => (value.Name, value.TextureReference?.InstancedPath))
            .SequenceEqual(actual.MaterialOverrides.Textures.OrderBy(value => value.Name)
                .Select(value => (value.Name, value.TextureReference?.InstancedPath))), "ALN texture references changed.");
    }

    private static void MalformedAndInertTargetsStayHidden()
    {
        var profiles = MorphFaceProfileRegistry.CreateDefault().Profiles;
        var male = profiles.Single(value => value.Key == "le3-human-male").GetUiProfile();
        foreach (var name in new[] { "eyes_Large", "eyeShape_droop", "eyeShape_sleepy" })
            TestAssert.True(!ProfileFeature(male, name, metadataOnly: true).IsVisible,
                $"Inert metadata {name} became editable.");

        var female = profiles.Single(value => value.Key == "le3-human-female").GetUiProfile();
        var target = TestFixtures.CreateTarget();
        var malformedHair = new MorphTargetAsset(target.Source,
            [new MorphTargetLod(0, 3, []),
             new MorphTargetLod(1, 3, [new MorphVertexDelta(0, Vector3.UnitX * 0.02f, Vector3.Zero)])], []);
        foreach (var name in new[] { "HAIR_centerPart", "HAIR_pulledBackBig", "HAIR_pulledBackSlick",
                     "HAIR_sidePart", "HAIR_slickWidowsPeak", "HAIR_splitSide" })
            TestAssert.True(!ProfileFeature(female, name, target: malformedHair).IsVisible,
                $"Malformed LE3 hair target {name} became editable.");
    }

    private static MorphFeatureMetadata ProfileFeature(IHeadEditorUiProfile profile, string name,
        bool metadataOnly = false, MorphTargetAsset? target = null) =>
        profile.Describe(new ResolvedMorphFeature(new MorphFeatureValue(name, 0),
            metadataOnly ? null : target ?? TestFixtures.CreateTarget(),
            metadataOnly ? MorphFeatureResolutionKind.MetadataOnly : MorphFeatureResolutionKind.DirectTarget, null), true);
}
