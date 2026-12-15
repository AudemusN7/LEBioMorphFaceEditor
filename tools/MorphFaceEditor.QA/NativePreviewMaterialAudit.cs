using System.Text.Json;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.LegendaryExplorer.TextureRegistry;
using MorphFaceEditor.Rendering;
using MorphFaceEditor.Services;

namespace MorphFaceEditor.QA;

internal static class NativePreviewMaterialAudit
{
    public static int Run(string output, string? registryDirectory, bool includeCorpus = true)
    {
        output = Path.GetFullPath(output);
        if (File.Exists(output)) throw new IOException("Choose a new path for the corpus material results.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        LegendaryExplorerCoreRuntime.Initialize();

        var root = QaContext.FindWorkspace();
        var corpus = Path.Combine(root, "fixtures", "Global Morphs");
        var materials = new Dictionary<string, MaterialCheck>(StringComparer.OrdinalIgnoreCase);
        var omissions = new List<SourceOmission>();
        var sources = new List<SourceCount>();
        var scenes = new HeadPreviewSceneFactory();
        var registry = registryDirectory is null ? null :
            new TextureCatalogService(new TextureRegistryStore(new TextureRegistryPaths(registryDirectory)));
        var options = new HeadPreviewOptions(PostProcessingEnabled: false, ShadowsEnabled: false);
        using var renderer = new HeadPreviewRenderer(128, 128);
        foreach (var game in QaCases.Archetypes.Select(spec => spec.Game).Distinct())
        {
            using var reader = new MorphFacePackageReader();
            var seed = StandalonePlayerMorphImportService.ResolveInstalledSeed(game);
            var playerSelectors = QaCases.Archetypes.Where(spec => spec.Game == game && spec.IsPlayer)
                .Select(spec => spec.Selector).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (includeCorpus)
            {
                AuditPackage(Path.Combine(corpus, $"{game} GlobalMorphs.pcc"), reader);
                AuditPackage(Path.Combine(corpus, "BAF", $"BAF {game}.pcc"), reader);
                AuditPackage(Path.Combine(corpus, "TUF", $"{game} TUF.pcc"), reader);
                AuditPackage(seed, reader, playerSelectors);
            }
            if (registry is not null)
                AuditAttachments(game, seed, playerSelectors.First(), reader, registry);
        }
        return 0;

        void AuditPackage(string package, MorphFacePackageReader reader, IReadOnlySet<string>? selectors = null)
        {
            var references = MorphFaceReferenceInspector.Inspect(package);
            var groups = references
                .Where(face => !QaCoverageSelection.KnownUnusedCorpusFacePaths.Contains(face.FacePath) &&
                    (selectors is null || selectors.Contains(face.FacePath)))
                .GroupBy(face => selectors is not null ? face.FacePath :
                    string.Join('|', [face.BaseHeadPath, face.HairMeshPath, .. face.OtherMeshPaths]),
                    StringComparer.OrdinalIgnoreCase).ToArray();
            var existing = materials.Count;
            foreach (var group in groups)
            {
                foreach (var face in group)
                {
                    try
                    {
                        var metadata = reader.Load(package, face.FacePath, decodeTextures: false);
                        var pending = metadata.Materials.Materials.Values.Where(material =>
                            !materials.ContainsKey(AuditKey(face.Game, material.Source))).ToArray();
                        if (pending.Length != 0)
                            DrawMaterials(face.Game, face.FacePath, reader.Load(face.PackagePath, face.FacePath), pending);
                        foreach (var warning in metadata.Warnings)
                            omissions.Add(new(package, face.FacePath, warning));
                        break;
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        omissions.Add(new(package, face.FacePath, error.Message));
                    }
                }
            }
            sources.Add(new(package, groups.Length, materials.Count - existing));
            Console.WriteLine($"{Path.GetFileName(package)} · {groups.Length} mesh combinations · {materials.Count - existing} additional slots");
            Save();
        }

        void AuditAttachments(MorphFaceGame game, string seed, string playerSelector, MorphFacePackageReader reader,
            TextureCatalogService catalog)
        {
            var result = catalog.ReadAsync(game).GetAwaiter().GetResult();
            var label = $"{game} attachment picker";
            if (!result.IsAvailable)
            {
                omissions.Add(new(label, "", result.RegistryStatus.ErrorMessage ?? result.RegistryStatus.State.ToString()));
                Save();
                return;
            }
            var template = reader.Load(seed, playerSelector, decodeTextures: false);
            var existing = materials.Count;
            foreach (var candidate in result.AttachmentMeshes)
            {
                var source = candidate.EffectiveOccurrence;
                try
                {
                    var mesh = reader.LoadMeshMaterialSources(source.PackagePath, source.ExportUIndex.ToString());
                    if (mesh.Slots.All(slot => materials.ContainsKey(AuditKey(game, slot.Source)))) continue;
                    var loaded = reader.LoadDetachedAttachment(source.PackagePath, source.InstancedPath);
                    var head = template with { BaseHead = loaded.Mesh, HairMesh = null, OtherMeshes = [], Materials = loaded.Materials };
                    var usedKeys = mesh.Slots.Select(slot => MaterialIdentityKey.Create(slot.Source)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var pending = loaded.Materials.Materials.Values.Where(material =>
                        usedKeys.Contains(material.Key) && !materials.ContainsKey(AuditKey(game, material.Source))).ToArray();
                    DrawMaterials(game, candidate.CanonicalPath, head, pending);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    omissions.Add(new(source.PackagePath, candidate.CanonicalPath, error.Message));
                }
            }
            sources.Add(new(label, result.AttachmentMeshes.Count, materials.Count - existing));
            Console.WriteLine($"{label} · {result.AttachmentMeshes.Count} candidates · {materials.Count - existing} additional slots");
            Save();
        }

        void Save()
        {
            File.WriteAllText(output, JsonSerializer.Serialize(new
            {
                Sources = sources, Materials = materials.Values.OrderBy(row => row.Game).ThenBy(row => row.Material), Omissions = omissions
            }, new JsonSerializerOptions { WriteIndented = true }));
        }

        void DrawMaterials(MorphFaceGame game, string occurrence, LoadedMorphFace loaded, ResolvedHeadMaterial[] pending)
        {
            // The audit checks material draws on the actual bind mesh. An incompatible
            // authored morph bake cannot disqualify an otherwise valid material slot.
            loaded = loaded with { IgnoresAuthoredGeometry = true, UsesNativeAttachmentBindPose = true };
            var outstanding = pending.ToDictionary(material => material.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var lod in loaded.BaseHead.Lods)
            {
                if (outstanding.Count == 0) break;
                var scene = scenes.Create(loaded, lod.LodIndex);
                var camera = new HeadOrbitCamera();
                camera.Fit(scene.Bounds);
                renderer.SetScene(scene);
                var frame = renderer.Render(camera, options, animationTimeSeconds: 0);
                foreach (var material in outstanding.Values.ToArray())
                {
                    var draw = frame.NativeMaterialDraws.FirstOrDefault(slot =>
                        slot.MaterialKey.Equals(material.Key, StringComparison.OrdinalIgnoreCase));
                    if (draw is null) continue;
                    Add(material, draw, lod.LodIndex);
                    outstanding.Remove(material.Key);
                }
            }
            foreach (var material in outstanding.Values)
                Add(material, null, null);

            void Add(ResolvedHeadMaterial material, HeadPreviewMaterialDraw? draw, int? lod) =>
                materials[AuditKey(game, material.Source)] = new(game.ToString(), material.MasterMaterialName,
                    material.Source.InstancedPath, material.Source.PackagePath, material.Source.UIndex, occurrence, lod,
                    draw?.VertexShader, draw?.PixelShader, draw?.FallbackReason ?? (draw is null ? "No matching rendered section" : null),
                    draw?.UnboundTextures, draw?.OptionalTextureSource);
        }
    }

    private static string AuditKey(MorphFaceGame game, AssetIdentity source) => $"{game}|{MaterialIdentityKey.Create(source)}";

    private sealed record SourceCount(string File, int MeshCombinations, int AdditionalMaterials);
    private sealed record SourceOmission(string File, string Face, string Reason);
    private sealed record MaterialCheck(string Game, string Master, string Material, string Package, int UIndex,
        string Face, int? LOD, Guid? VertexShader, Guid? PixelShader, string? FallbackReason, string? UnboundTextures,
        string? OptionalTextureSource);
}
