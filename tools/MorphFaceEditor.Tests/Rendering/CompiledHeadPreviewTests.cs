using System.Numerics;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.Rendering;
using MorphFaceEditor.Services;

namespace MorphFaceEditor.Tests;

internal static class CompiledHeadPreviewTests
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("LE1 player seed draws cooked materials in Unlit", () => RenderPlayerSeedUnlit(MorphFaceGame.LE1)),
        new("LE2 player seed draws cooked materials in Unlit", () => RenderPlayerSeedUnlit(MorphFaceGame.LE2)),
        new("LE3 player seed draws cooked materials in Unlit", () => RenderPlayerSeedUnlit(MorphFaceGame.LE3)),
        new("LE2 Player alignment scars and eye glow use cooked shaders", () => RenderAlignmentScars(MorphFaceGame.LE2)),
        new("LE3 Player alignment scars and eye glow use cooked shaders", () => RenderAlignmentScars(MorphFaceGame.LE3)),
        new("LE3 Shepard cooked shaders draw and follow live material edits", RenderShepard),
        new("LE3 ponytail opaque hair cards occlude rear cards and cutouts stay open", RenderPonytailOverlap),
        new("Legacy TSE Ashley hair remains visible after LE1 and LE2 import", RenderImportedAshleyHair),
        new("Native Salarian lighting responds to the studio rig, room bounce, key shadows and AO", RenderNativeLighting),
        new("rejected optional shaders retain the cooked base pass and use available fallbacks", RejectedOptionalShaders),
        new("Native HMF neck keeps smooth shadow receivers as the head orbits", RenderNativeShadowReceiver),
        new("Native Diana ear keeps continuous shadow coverage during a close overhead orbit", RenderDianaEarShadows)
    ];

    private static void RenderAlignmentScars(MorphFaceGame game)
    {
        var package = StandalonePlayerMorphImportService.ResolveInstalledSeed(game);
        using var reader = new MorphFacePackageReader();
        var references = new PackageReferenceService(reader, TestFixtures.CreateMissingTextureCatalogService());
        var factory = new HeadPreviewSceneFactory();
        foreach (var sex in new[] { "Male", "Female" })
        {
            var loaded = reader.Load(package, $"BIOG_MORPH_FACE.CharacterCreation_Base_{sex}");
            var overlay = PlayerAlignmentScarPreview.LoadAsync(references, game, sex == "Female", CancellationToken.None)
                .GetAwaiter().GetResult();
            var label = $"{game} {sex}";
            TestAssert.True(overlay is not null, $"{label} alignment textures were unavailable.");
            var scene = factory.Create(loaded);
            using var renderer = new HeadPreviewRenderer(256, 256);
            renderer.SetScene(scene);
            var camera = new HeadOrbitCamera();
            camera.Fit(scene.Bounds);
            camera.ResetFront();
            var options = new HeadPreviewOptions(ShowAttachment: false, AmbientOcclusionEnabled: false,
                ShadowsEnabled: false, PostProcessingEnabled: false);
            HeadPreviewFrame? healed = null;
            HeadPreviewFrame? scarred = null;
            HeadPreviewMaterial? scarredEyes = null;
            var names = new[] { PlayerAlignmentScarPreview.Emissive, PlayerAlignmentScarPreview.Normal, PlayerAlignmentScarPreview.Eyes };
            for (var stage = 1; stage <= 5; stage++)
            {
                var materials = overlay!.Apply(loaded, loaded.Materials, (stage - 1) * 25);
                var update = factory.CreateMaterialUpdate(loaded, materials);
                foreach (var name in names)
                {
                    var relevant = materials.Materials.Values.Where(material => material.Supports(name, MaterialParameterKind.Texture) &&
                        loaded.BaseHead.RenderData!.MaterialSlots.Any(slot => materials.Find(slot) == material)).ToArray();
                    TestAssert.True(relevant.Length > 0, $"{label} has no head material for {name}.");
                    TestAssert.True(relevant.Any(material => material.CompiledPreview?.Passes()
                        .Any(pass => pass.Textures.Any(binding => binding.ParameterName == name)) == true),
                        $"{label} has no cooked binding for {name}.");
                    foreach (var material in relevant)
                    {
                        var source = material.Textures[name].Texture.Source.InstancedPath;
                        var family = sex == "Female" ? "HMF" : "HMM";
                        TestAssert.True(source.StartsWith($"BIOG_{family}_HED_Alignment.", StringComparison.OrdinalIgnoreCase) &&
                            source.EndsWith($"_{stage:00}", StringComparison.Ordinal),
                            $"{label} stage {stage} bound {source} to {name}.");
                    }
                }
                var eyes = update.Materials.Values.Single(material => material.Family == HeadMaterialFamily.Eyes);
                TestAssert.Equal(1.5f, eyes.Scalars[PlayerAlignmentScarPreview.EmissiveScalar]);
                renderer.UpdateMaterials(update.Materials);
                var frame = renderer.Render(camera, options, animationTimeSeconds: 0);
                TestAssert.True(frame.NativeMaterialDraws.Any(draw => draw.MaterialKey == eyes.Key && draw.PixelShader.HasValue),
                    $"{label} stage {stage} did not draw the cooked eye shader.");
                if (stage == 1) healed = frame;
                if (stage != 5) continue;
                scarredEyes = eyes;
                scarred = frame;
            }

            TestAssert.True(!healed!.BgraPixels.SequenceEqual(scarred!.BgraPixels),
                $"{label} healed and Renegade stages look identical.");
            var darkEyes = overlay!.Apply(loaded, loaded.Materials, 100, authoredEyeEmissive: 0);
            var eye = factory.CreateMaterialUpdate(loaded, darkEyes).Materials.Values.Single(material => material.Family == HeadMaterialFamily.Eyes);
            TestAssert.Equal(game == MorphFaceGame.LE2 ? 0 : 1.5f, eye.Scalars[PlayerAlignmentScarPreview.EmissiveScalar]);
            var muted = scarredEyes!;
            renderer.UpdateMaterials(new Dictionary<string, HeadPreviewMaterial>
            {
                [muted.Key] = muted with
                {
                    Scalars = new Dictionary<string, float>(muted.Scalars, StringComparer.OrdinalIgnoreCase)
                    {
                        [PlayerAlignmentScarPreview.EmissiveScalar] = 0
                    }
                }
            });
            var unlitEyes = renderer.Render(camera, options, animationTimeSeconds: 0);
            TestAssert.True(!unlitEyes.BgraPixels.SequenceEqual(scarred.BgraPixels),
                $"{label} Renegade eyes did not respond to the cooked emissive scalar.");
        }
    }

    private static void RenderImportedAshleyHair()
    {
        const string diffuse = "BIOG_HMF_HIR_PRO.Ashley.HMF_HIR_PROAshley_Diff";
        var ron = Path.GetFullPath(Path.Combine("fixtures", "RON_Test", "LE1-2_Default_Jane_ashleyhair.ron"));
        foreach (var game in new[] { MorphFaceGame.LE1, MorphFaceGame.LE2 })
        {
            var assets = StandalonePlayerAssetCatalog.ForRon(game, ron, []);
            using var imported = new StandalonePlayerMorphImportService().ImportPlayerRon(game, ron, "AshleyPreviewCheck", assets);
            using var reader = new MorphFacePackageReader();
            var loaded = reader.Load(imported.Workspace.WorkingPath, imported.ImportedFacePath);
            var overrideTexture = loaded.Document.MaterialOverrides.Textures.Single(value =>
                value.Name.Equals("HAIR_Diff", StringComparison.OrdinalIgnoreCase));
            TestAssert.True(string.Equals(diffuse, overrideTexture.TextureReference?.InstancedPath, StringComparison.OrdinalIgnoreCase),
                $"{game} did not save the remastered Ashley diffuse override.");

            var scene = new HeadPreviewSceneFactory().Create(loaded);
            var camera = new HeadOrbitCamera();
            camera.Fit(scene.Bounds);
            camera.ResetThreeQuarter();
            using var renderer = new HeadPreviewRenderer(256, 256);
            renderer.SetScene(scene);
            var options = new HeadPreviewOptions(ShadowsEnabled: false, AmbientOcclusionEnabled: false);
            var visible = renderer.Render(camera, options, animationTimeSeconds: 0);
            var hidden = renderer.Render(camera, options with { ShowAttachment = false }, animationTimeSeconds: 0);
            TestAssert.True(visible.NativeMaterialDraws.Any(value => value.PixelShader.HasValue &&
                value.Mesh.Equals(loaded.HairMesh?.Source.InstancedPath, StringComparison.OrdinalIgnoreCase)),
                $"{game} Ashley hair did not draw with its cooked shader.");
            var changed = 0;
            for (var pixel = 0; pixel < visible.BgraPixels.Length; pixel += 4)
                if (Enumerable.Range(0, 3).Any(channel =>
                        Math.Abs(visible.BgraPixels[pixel + channel] - hidden.BgraPixels[pixel + channel]) > 8))
                    changed++;
            TestAssert.True(changed > 500, $"{game} Ashley hair affected only {changed} pixels.");
        }
    }

    private static void RenderPlayerSeedUnlit(MorphFaceGame game)
    {
        var package = StandalonePlayerMorphImportService.ResolveInstalledSeed(game);
        var path = game == MorphFaceGame.LE1
            ? "BIOG_MORPH_FACE.Player_Base_Female"
            : "BIOG_MORPH_FACE.CharacterCreation_Base_Female";
        using var loader = new MorphFacePreviewLoadService(new(), new(), MorphFaceProfileRegistry.CreateDefault(), new());
        var loaded = loader.LoadAsync(package, path).GetAwaiter().GetResult();
        using var renderer = new HeadPreviewRenderer(192, 192);
        renderer.SetScene(loaded.Scene);
        var camera = new HeadOrbitCamera();
        camera.Fit(loaded.Scene.Bounds);
        camera.ResetThreeQuarter();
        var frame = renderer.Render(camera, new HeadPreviewOptions(
            RenderMode: HeadPreviewRenderMode.Unlit, BackgroundColor: Vector3.Zero,
            AmbientOcclusionEnabled: false, ShadowsEnabled: false, PostProcessingEnabled: false), animationTimeSeconds: 0);
        TestAssert.True(frame.NativeMaterialDraws.Any(draw => draw.VertexShader.HasValue && draw.PixelShader.HasValue),
            $"{game} player seed did not draw a cooked material.");
        var coloured = 0;
        for (var i = 0; i < frame.BgraPixels.Length; i += 4)
        {
            var b = frame.BgraPixels[i]; var g = frame.BgraPixels[i + 1]; var r = frame.BgraPixels[i + 2];
            if (Math.Max(r, Math.Max(g, b)) >= 24 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) >= 8)
                coloured++;
        }
        TestAssert.True(coloured > 50, $"{game} Unlit player seed produced too few visible coloured pixels ({coloured}).");
    }

    private static void RenderNativeShadowReceiver()
    {
        var package = StandalonePlayerMorphImportService.ResolveInstalledSeed(MorphFaceGame.LE2);
        using var loader = new MorphFacePreviewLoadService(new(), new(), MorphFaceProfileRegistry.CreateDefault(), new());
        var loaded = loader.LoadAsync(package, "BIOG_MORPH_FACE.CharacterCreation_Base_Female").GetAwaiter().GetResult();
        const int size = 512;
        using var renderer = new HeadPreviewRenderer(size, size);
        renderer.SetScene(loaded.Scene);
        var options = new HeadPreviewOptions(AmbientOcclusionEnabled: false, PostProcessingEnabled: false);
        foreach (float yaw in new[] { 0.45f, 0.70f })
        {
            var camera = new HeadOrbitCamera();
            camera.Fit(loaded.Scene.Bounds);
            camera.Orbit(yaw, 0.08f);
            camera.Pan(0, -0.43f * loaded.Scene.Bounds.Radius);
            camera.Zoom(620);
            var shadowed = renderer.Render(camera, options, animationTimeSeconds: 0);
            var unshadowed = renderer.Render(camera, options with { ShadowsEnabled = false }, animationTimeSeconds: 0);
            TestAssert.True(shadowed.NativeMaterialDraws.Count > 0 && shadowed.NativeMaterialDraws.All(slot => slot.PixelShader.HasValue),
                "The HMF materials must render with their cooked shaders.");
            // Isolate shadow darkening within the neck, away from the jaw and
            // outer silhouette. The old lookup produced hundreds of abrupt
            // changes across triangle edges within this crop.
            var darkenedPixels = 0;
            var abruptSteps = 0;
            for (var y = 260; y < 325; y++)
            for (var x = 214; x < 355; x++)
            {
                var darkening = RedDarkening(x, y);
                if (darkening >= 15) darkenedPixels++;
                if (Math.Abs(darkening - RedDarkening(x + 1, y)) >= 12) abruptSteps++;
                if (Math.Abs(darkening - RedDarkening(x, y + 1)) >= 12) abruptSteps++;
            }
            TestAssert.True(darkenedPixels > 500, $"The neck lost the cast shadow at yaw {yaw} ({darkenedPixels} darkened pixels).");
            TestAssert.True(abruptSteps < 150, $"The neck shadow exposed triangle edges at yaw {yaw} ({abruptSteps} abrupt steps).");

            int RedDarkening(int x, int y)
            {
                var red = (y * size + x) * 4 + 2;
                return unshadowed.BgraPixels[red] - shadowed.BgraPixels[red];
            }
        }
    }

    private static void RenderDianaEarShadows()
    {
        var package = Path.GetFullPath(Path.Combine("fixtures", "Global Morphs", "LE2 GlobalMorphs.pcc"));
        using var loader = new MorphFacePreviewLoadService(new(), new(), MorphFaceProfileRegistry.CreateDefault(), new());
        var scene = loader.LoadAsync(package, "face_diana").GetAwaiter().GetResult().Scene;
        const int size = 768;
        using var renderer = new HeadPreviewRenderer(size, size);
        renderer.SetScene(scene);
        var camera = new HeadOrbitCamera();
        camera.Fit(scene.Bounds);
        var options = new HeadPreviewOptions(LightingPreset: HeadPreviewLightingPreset.HighContrast,
            AmbientOcclusionEnabled: false, PostProcessingEnabled: false);

        for (var pose = 0; pose < 2; pose++)
        {
            camera.ResetSide();
            camera.Orbit(-MathF.PI - 0.35f + pose * 0.006f, 0.89f);
            camera.Pan(scene.Bounds.Radius * 0.05f, scene.Bounds.Radius * -0.10f);
            camera.Zoom(1250);
            var shadowed = renderer.Render(camera, options, animationTimeSeconds: 0);
            var unshadowed = renderer.Render(camera, options with { ShadowsEnabled = false }, animationTimeSeconds: 0);
            var darkened = 0;
            var abruptSteps = 0;
            // Crop the ear from the raw frame. A coverage hole jumps back to
            // unshadowed red at a triangle edge even deep inside the cast shadow.
            for (var y = 435; y < 650; y++)
            for (var x = 570; x < 735; x++)
            {
                var amount = Darkening(x, y);
                if (amount >= 15) darkened++;
                if (Math.Abs(amount - Darkening(x + 1, y)) >= 12) abruptSteps++;
                if (Math.Abs(amount - Darkening(x, y + 1)) >= 12) abruptSteps++;
            }
            TestAssert.True(darkened >= 20000, $"The ear lost shadow coverage at pose {pose} ({darkened} darkened pixels).");
            TestAssert.True(abruptSteps < 1000, $"The ear shadow exposed triangle edges at pose {pose} ({abruptSteps} abrupt steps).");
            int Darkening(int x, int y)
            {
                var red = (y * size + x) * 4 + 2;
                return unshadowed.BgraPixels[red] - shadowed.BgraPixels[red];
            }
        }
    }

    private static void RejectedOptionalShaders()
    {
        var package = StandalonePlayerMorphImportService.ResolveInstalledSeed(MorphFaceGame.LE2);
        using var loader = new MorphFacePreviewLoadService(new(), new(), MorphFaceProfileRegistry.CreateDefault(), new());
        var scene = loader.LoadAsync(package, "BIOG_MORPH_FACE.CharacterCreation_Base_Female").GetAwaiter().GetResult().Scene;
        var skin = scene.Meshes[0].Sections.First(section => section.Material.Family == HeadMaterialFamily.Skin).Material;
        var shaders = skin.CompiledPreview ?? throw new InvalidDataException(skin.CompiledPreviewFailure);
        var camera = new HeadOrbitCamera();
        camera.Fit(scene.Bounds);
        using var renderer = new HeadPreviewRenderer(96, 96);
        renderer.SetScene(scene);
        var options = new HeadPreviewOptions(ShadowsEnabled: false);

        // A vertex program in the pixel slot is valid shader data of the wrong stage for D3D.
        var rejected = shaders.Color with { PixelId = Guid.NewGuid(), PixelBytecode = shaders.Color.VertexBytecode };
        Check(shaders with { WorldNormal = null }, shaders with { WorldNormal = rejected });
        Check(shaders with { DirectionalLight = null }, shaders with { DirectionalLight = rejected with { PixelId = Guid.NewGuid() } });

        void Check(CompiledHeadMaterial absent, CompiledHeadMaterial invalid)
        {
            var expected = Render(absent);
            var actual = Render(invalid);
            var redraw = renderer.Render(camera, options, animationTimeSeconds: 0);
            TestAssert.True(actual.NativeMaterialDraws.Any(draw => draw.MaterialKey == skin.Key &&
                draw.PixelShader == shaders.Color.PixelId), "Invalid optional shader disabled the skin base pass.");
            TestAssert.True(expected.BgraPixels.SequenceEqual(actual.BgraPixels) && actual.BgraPixels.SequenceEqual(redraw.BgraPixels),
                "A rejected optional shader should render like an absent pass on both the initial frame and redraw.");
        }

        HeadPreviewFrame Render(CompiledHeadMaterial material)
        {
            renderer.UpdateMaterials(new Dictionary<string, HeadPreviewMaterial> { [skin.Key] = skin with { CompiledPreview = material } });
            return renderer.Render(camera, options, animationTimeSeconds: 0);
        }
    }

    private static void RenderNativeLighting()
    {
        var package = Path.GetFullPath(Path.Combine("fixtures", "Global Morphs", "LE3 GlobalMorphs.pcc"));
        var catalog = new MorphFaceCatalogService().ReadAsync(package).GetAwaiter().GetResult();
        var salarian = catalog.Faces.First(face => face.ProfileKey == "le3-salarian");
        using var loader = new MorphFacePreviewLoadService(new(), new(), MorphFaceProfileRegistry.CreateDefault(), new());
        var loaded = loader.LoadAsync(package, salarian.InstancedPath).GetAwaiter().GetResult();
        using var renderer = new HeadPreviewRenderer(320, 320);
        renderer.SetScene(loaded.Scene);
        var camera = new HeadOrbitCamera();
        camera.Fit(loaded.Scene.Bounds);
        camera.ResetThreeQuarter();
        var options = new HeadPreviewOptions();

        var studio = Render(options);
        var noAo = Render(options with { AmbientOcclusionEnabled = false });
        var noShadow = Render(options with { ShadowsEnabled = false, AmbientOcclusionEnabled = false });
        AssertDarker(noShadow, noAo, "key shadow");
        AssertDarker(noAo, studio, "ambient occlusion");

        var blackRoom = new HeadPreviewEnvironment(default, default, default, default, default, default, default, default, default);
        var roomOnlyChange = options with { ShadowsEnabled = false, AmbientOcclusionEnabled = false, PostProcessingEnabled = false };
        var darkRoom = Render(roomOnlyChange with { Environment = blackRoom });
        var studioRoom = Render(roomOnlyChange);
        AssertDarker(studioRoom, darkRoom, "room bounce");
        var warmRig = Render(roomOnlyChange with { Environment = blackRoom, LightingPreset = HeadPreviewLightingPreset.WarmInterior });
        TestAssert.True(darkRoom.BgraPixels.Zip(warmRig.BgraPixels).Count(pixel => Math.Abs(pixel.First - pixel.Second) > 4) > 100,
            "The native direct light passes did not follow the selected viewport rig.");

        HeadPreviewFrame Render(HeadPreviewOptions settings)
        {
            var frame = renderer.Render(camera, settings, animationTimeSeconds: 0);
            TestAssert.True(frame.NativeMaterialDraws.Count == 2 && frame.NativeMaterialDraws.All(slot => slot.PixelShader.HasValue),
                "The Salarian head and eyes must both use their cooked shaders.");
            return frame;
        }

        static void AssertDarker(HeadPreviewFrame baseline, HeadPreviewFrame changed, string feature)
        {
            var darkened = baseline.BgraPixels.Zip(changed.BgraPixels).Count(pixel => pixel.First > pixel.Second + 2);
            TestAssert.True(darkened > 30, $"Native {feature} darkened only {darkened} colour samples.");
        }
    }

    private static void RenderPonytailOverlap()
    {
        const string path = "biog_hmf_hir_pro.Hair_PonyTail.HMF_HIR_Ptl_MDL";
        var meshes = StandalonePlayerAssetCatalog.ResolveInstalledSkeletalMeshes(MorphFaceGame.LE3, [path]);
        if (!meshes.TryGetValue(path, out var asset))
            throw new TestSkippedException("Installed LE3 ponytail mesh is unavailable.");
        using var reader = new MorphFacePackageReader();
        var resolved = reader.LoadMeshMaterialEvidence(asset.PackagePath, asset.UIndex.ToString()).Slots[0].Material;
        var shaders = resolved.CompiledPreview
            ?? throw new InvalidDataException(resolved.CompiledPreviewFailure ?? "Ponytail shaders are unavailable.");
        const string parameter = "HAIR_ADDN_Diff";
        TestAssert.True(shaders.Color.Textures.Any(binding => binding.ParameterName == parameter),
            "The cooked ponytail shader must sample its diffuse and opacity parameter.");
        var bounds = new HeadPreviewBounds(new Vector3(-1), new Vector3(1));
        var camera = new HeadOrbitCamera();
        camera.Fit(bounds);
        using var renderer = new HeadPreviewRenderer(96, 96);
        var options = new HeadPreviewOptions(PostProcessingEnabled: false, ShadowsEnabled: false);

        uint[] front = [0, 2, 1, 0, 3, 2];
        uint[] back = [4, 6, 5, 4, 7, 6];
        var vertices = Card(0.3f, 0.25f).Concat(Card(-0.3f, 0.75f)).ToArray();
        var near = Render(front);
        var far = Render(back);
        TestAssert.True(near != far, "The overlapping cards must have visibly different colours.");
        TestAssert.True(near == Render([.. front, .. back]), "The rear card drew over an opaque front card.");
        TestAssert.True(near == Render([.. back, .. front]), "Reversing card submission changed the visible front card.");
        TestAssert.True(far == Render([.. front, .. back], 0), "A transparent front card hid the rear card.");
        camera.Orbit(MathF.PI, 0);
        var nearFromBehind = Render(back);
        TestAssert.True(nearFromBehind == Render([.. back, .. front]),
            "After orbiting behind the hair, the original front card drew over the now-closer card.");

        (byte B, byte G, byte R) Render(uint[] indices, byte frontAlpha = 255)
        {
            var pixels = Enumerable.Range(0, 16)
                .SelectMany(x => x % 8 < 4 ? new byte[] { 255, 60, 30, frontAlpha } : [30, 60, 255, 255])
                .ToArray();
            var texture = new HeadPreviewTexture($"Ponytail overlap {frontAlpha}", parameter, 8, 2, pixels,
                TextureRole.Diffuse, TextureColorSpace.Srgb);
            var material = new HeadPreviewMaterial(resolved.Key, resolved.Source.InstancedPath, resolved.Family,
                shaders.BlendMode, shaders.TwoSided, resolved.Scalars, resolved.Vectors,
                new Dictionary<string, HeadPreviewTexture> { [parameter] = texture })
                { CompiledPreview = shaders };
            var mesh = new HeadPreviewMesh("Ponytail cards", vertices, indices, [new(0, indices.Length, 0, material)]);
            renderer.SetScene(new("Ponytail overlap", [mesh], bounds));
            var frame = renderer.Render(camera, options, animationTimeSeconds: 0);
            TestAssert.True(frame.NativeMaterialDraws.Single().PixelShader.HasValue, "Ponytail colour fell back.");
            var pixel = (48 * frame.Width + 48) * 4;
            return (frame.BgraPixels[pixel], frame.BgraPixels[pixel + 1], frame.BgraPixels[pixel + 2]);
        }

        static IEnumerable<HeadPreviewVertex> Card(float z, float u) =>
            new Vector2[] { new(-0.8f, -0.8f), new(0.8f, -0.8f), new(0.8f, 0.8f), new(-0.8f, 0.8f) }
                .Select(point => new HeadPreviewVertex(new Vector3(point, z), Vector3.UnitZ, new Vector4(1, 0, 0, 1),
                    new Vector2(u, 0.5f), 0, 0, 0, 0, Vector4.UnitX));
    }

    private static void RenderShepard()
    {
        var fixture = Path.GetFullPath(Path.Combine("fixtures", "PCSAV_Test", "LE3-Female-Custom.pcsav"));
        if (!File.Exists(fixture))
            throw new TestSkippedException("The local LE3 custom Shepard career fixture is unavailable.");

        LegendaryExplorerCoreRuntime.Initialize();
        var save = PcsavHeadMorphWorkspace.Open(fixture);
        var assets = StandalonePlayerAssetCatalog.ForHead(MorphFaceGame.LE3, save.Head, []);
        var editable = save.PrepareEditingHead(assets, out _);
        using var draft = new StandalonePlayerMorphImportService().ImportPlayerHead(
            MorphFaceGame.LE3, editable, "NativeShaderCheck", assets);
        using var loader = new MorphFacePreviewLoadService(new(), new(), MorphFaceProfileRegistry.CreateDefault(), new());
        var loaded = loader.LoadAsync(draft.Workspace.WorkingPath, draft.ImportedFacePath).GetAwaiter().GetResult();

        var camera = new HeadOrbitCamera();
        camera.Fit(loaded.Scene.Bounds);
        var options = new HeadPreviewOptions();
        using var renderer = new HeadPreviewRenderer(192, 192);
        renderer.SetScene(loaded.Scene);
        var initial = renderer.Render(camera, options, animationTimeSeconds: 0);
        foreach (var slot in initial.NativeMaterialDraws)
            Console.WriteLine($"  {slot.Mesh} [{slot.Slot}] {slot.Material} · {slot.PixelShader?.ToString() ?? slot.FallbackReason}");

        TestAssert.Equal(5, initial.NativeMaterialDraws.Count);
        TestAssert.True(initial.NativeMaterialDraws.All(slot => slot.VertexShader.HasValue && slot.PixelShader.HasValue),
            "The career fixture did not use game shaders on every visible material slot.");
        AssertVisibleHead(initial, "Default preview");
        AssertVisibleHead(renderer.Render(camera, options with { PostProcessingEnabled = false },
            animationTimeSeconds: 0), "Post-processing disabled");
        var sections = loaded.Scene.Meshes.SelectMany(mesh => mesh.Sections).Where(section => section.IndexCount > 0).ToArray();
        foreach (var family in new[] { HeadMaterialFamily.Skin, HeadMaterialFamily.Eyes, HeadMaterialFamily.Hair })
        {
            var names = sections.Where(section => section.Material.Family == family)
                .Select(section => section.Material.Name).ToHashSet();
            TestAssert.True(initial.NativeMaterialDraws.Any(slot => names.Contains(slot.Material) && slot.VertexShader.HasValue),
                $"No {family} section drew with its cooked game shaders.");
        }

        var skin = sections.First(section => section.Material.Family == HeadMaterialFamily.Skin).Material;
        const string tint = "SkinTone";
        AssertEdit(skin with
        {
            Vectors = new Dictionary<string, Vector4>(skin.Vectors, StringComparer.OrdinalIgnoreCase)
            {
                [tint] = new Vector4(0.08f, 0.8f, 0.1f, 1f)
            }
        }, tint);

        const string diffuse = "HED_Diff";
        var replacement = skin.Textures[diffuse] with
        {
            Key = "NativeShaderCheck|HED_Diff|SolidCyan", Width = 1, Height = 1, Rgba8 = [0, 255, 255, 255], Mips = null
        };
        AssertEdit(skin with
        {
            Textures = new Dictionary<string, HeadPreviewTexture>(skin.Textures, StringComparer.OrdinalIgnoreCase)
            {
                [diffuse] = replacement
            }
        }, diffuse);

        const string lips = "HED_Lips_Tint_Scalar";
        const string makeupMask = "HED_Makeup_Mask";
        var makeup = skin with
        {
            Textures = new Dictionary<string, HeadPreviewTexture>(skin.Textures, StringComparer.OrdinalIgnoreCase)
            {
                [makeupMask] = replacement with
                {
                    // The lips mask uses alpha and is gated by the inverse of blue.
                    Key = "NativeShaderCheck|HED_Makeup_Mask|Lips", ParameterName = makeupMask, Rgba8 = [0, 0, 0, 255]
                }
            },
            Vectors = new Dictionary<string, Vector4>(skin.Vectors, StringComparer.OrdinalIgnoreCase)
            {
                ["HED_Lips_Tint_Vector"] = new Vector4(1, 0.01f, 1, 1)
            }
        };
        var withoutLipTint = RenderEdit(WithLipTint(0), lips);
        var withLipTint = RenderEdit(WithLipTint(1), lips);
        AssertPixelsChanged(withoutLipTint, withLipTint, lips);

        HeadPreviewMaterial WithLipTint(float amount) => makeup with
        {
            Scalars = new Dictionary<string, float>(skin.Scalars, StringComparer.OrdinalIgnoreCase)
            {
                [lips] = amount
            }
        };

        void AssertEdit(HeadPreviewMaterial edited, string parameter) =>
            AssertPixelsChanged(initial, RenderEdit(edited, parameter), parameter);

        HeadPreviewFrame RenderEdit(HeadPreviewMaterial edited, string parameter)
        {
            renderer.UpdateMaterials(new Dictionary<string, HeadPreviewMaterial> { [skin.Key] = edited });
            var changed = renderer.Render(camera, options, animationTimeSeconds: 0);
            TestAssert.True(initial.NativeMaterialDraws.SequenceEqual(changed.NativeMaterialDraws),
                $"{parameter} changed the shader selection or lost native coverage.");
            return changed;
        }

        static void AssertPixelsChanged(HeadPreviewFrame before, HeadPreviewFrame after, string parameter) =>
            TestAssert.True(before.BgraPixels.Zip(after.BgraPixels).Count(pair => Math.Abs(pair.First - pair.Second) > 4) > 50,
                $"Changing {parameter} did not visibly change the native frame.");

        static void AssertVisibleHead(HeadPreviewFrame frame, string settings)
        {
            // Sample the cheek, which is fully covered by the face material in this fixture.
            var cheek = (90 * frame.Width + 90) * 4;
            TestAssert.True(frame.BgraPixels[cheek + 3] == 255,
                $"{settings}: the face pixel has alpha {frame.BgraPixels[cheek + 3]}. WPF will blend it into the background.");
            TestAssert.True(frame.BgraPixels[cheek + 2] > 45 &&
                            frame.BgraPixels[cheek + 2] > frame.BgraPixels[cheek] + 20,
                $"{settings}: the face pixel is missing its skin colour.");
        }
    }
}
