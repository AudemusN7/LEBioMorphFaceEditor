using System.Diagnostics;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using LegendaryExplorerCore.Helpers;
using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Unreal;
using MorphFaceEditor.Core.Deformation;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.LegendaryExplorer.Interchange;
using SharpGLTF.Schema2;
using BinarySkeletalMesh = LegendaryExplorerCore.Unreal.BinaryConverters.SkeletalMesh;

namespace MorphFaceEditor.LegendaryExplorer;

public enum MorphMeshFormat
{
    Psk,
    Gltf
}

public sealed record MorphMeshExportResult(
    MorphMeshFormat Format,
    IReadOnlyList<string> ProducedFiles,
    string ToolOutput)
{
    public IReadOnlyList<string> IncompleteMaterials { get; init; } = [];
}

/// <summary>
/// Owns external mesh interchange: LEC/UModel export and position-only parsing
/// for the PSK and glTF formats accepted by the inverse morph solver.
/// </summary>
public sealed class MorphFaceInterchangeService
{
    private const int MinimumUModelBuild = 1589;
    internal const string CurrentGltfTangentBasis = "GltfGreenUp";

    public async Task<MorphMeshExportResult> ExportMeshAsync(
        string packagePath,
        string facePath,
        string outputDirectory,
        MorphMeshFormat format,
        CancellationToken cancellationToken = default,
        bool includeTextures = false,
        LoadedMorphFace? previewSource = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        LegendaryExplorerCoreRuntime.Initialize();
        // Publish the head, attachments and optional material files as one set.
        // The existing head path keeps its proven pose and recovery sidecar.
        var stagingDirectory = Path.Combine(Path.GetTempPath(), $"MorphFaceEditor.ExportSet.{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            using var reader = previewSource is null ? new MorphFacePackageReader() : null;
            var loaded = previewSource ?? (includeTextures
                ? reader!.Load(packagePath, facePath)
                : reader!.LoadExportGeometry(packagePath, facePath));
            var head = await ExportHeadMeshAsync(packagePath, facePath, stagingDirectory, format, cancellationToken);
            var files = head.ProducedFiles.ToList();
            var textureCache = new Dictionary<string, string>(StringComparer.Ordinal);
            var incompleteMaterials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddMaterials(string meshName, SkeletalMeshAsset mesh, IReadOnlyList<string> meshFiles)
            {
                if (!includeTextures) return;
                try
                {
                    files.AddRange(MorphMeshMaterialExporter.Write(meshName, mesh, loaded.Materials, meshFiles,
                        format, textureCache, loaded.Game, incompleteMaterials));
                }
                catch (Exception exception) when (UserFacingMessage.FromException(exception) is null)
                {
                    throw UserFacingMessage.CreateError("loc_MeshExport_MaterialsFailed", exception.ToString());
                }
            }

            AddMaterials(facePath.Split('.').Last(), loaded.BaseHead, head.ProducedFiles);

            var attachments = new List<(string Role, SkeletalMeshAsset Mesh)>();
            if (loaded.HairMesh is { } hair) attachments.Add(("Hair", hair));
            attachments.AddRange(loaded.OtherMeshes.Select((mesh, index) => ($"Accessory_{index + 1}", mesh)));
            foreach (var (role, mesh) in attachments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var directory = Path.Combine(stagingDirectory, role);
                var meshName = role + "_" + mesh.Source.InstancedPath.Split('.').Last();
                var pose = loaded.UsesNativeAttachmentBindPose ? [] : loaded.Document.FinalSkeleton;
                var attachment = await ExportAttachmentAsync(mesh, pose, directory, meshName, format, cancellationToken);
                files.AddRange(attachment);
                AddMaterials(meshName, mesh, attachment);
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new MorphMeshExportResult(format,
                PublishMeshFiles(files, stagingDirectory, outputDirectory, cancellationToken), head.ToolOutput)
            { IncompleteMaterials = incompleteMaterials.ToArray() };
        }
        finally
        {
            if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, recursive: true);
        }
    }

    private static async Task<string[]> ExportAttachmentAsync(SkeletalMeshAsset mesh,
        IReadOnlyList<BoneTranslation> pose, string directory, string meshName, MorphMeshFormat format,
        CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var packagePath = CreateAttachmentMeshPackage(mesh, pose, directory, meshName);
            var (files, _) = await ExportStagedMeshAsync(packagePath, meshName, directory, format, cancellationToken);
            var completed = new List<string>();
            foreach (var file in files)
            {
                var target = Path.Combine(directory, Path.GetFileName(file));
                File.Move(file, target);
                completed.Add(target);
            }
            return completed.ToArray();
        }
        catch (Exception exception) when (exception is not OperationCanceledException &&
                                         UserFacingMessage.FromException(exception) is null)
        {
            throw UserFacingMessage.CreateError("loc_MeshExport_AttachmentFailed", exception.ToString(), mesh.Source.InstancedPath);
        }
    }

    private async Task<MorphMeshExportResult> ExportHeadMeshAsync(
        string packagePath,
        string facePath,
        string outputDirectory,
        MorphMeshFormat format,
        CancellationToken cancellationToken)
    {
        var executable = UModelPath();
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException(
                "UModel is not installed. Run Legendary Explorer's mesh export once so it can install the supported UModel build, then retry.",
                executable);
        }
        var build = await GetUModelBuildAsync(executable, cancellationToken);
        if (build < MinimumUModelBuild)
        {
            throw new InvalidOperationException(
                $"Legendary Explorer's UModel build is {build}; build {MinimumUModelBuild} or newer is required.");
        }

        var tempPackagePath = CreateAppliedMeshPackage(packagePath, facePath, outputDirectory,
            out var meshName, out var exportPositions, out _, out var fitPrior);
        var (produced, toolOutput) = await ExportStagedMeshAsync(tempPackagePath, meshName,
            outputDirectory, format, cancellationToken);
        var primary = produced.First(path => Path.GetFileNameWithoutExtension(path)
            .Equals(meshName, StringComparison.OrdinalIgnoreCase) && IsPrimaryExtension(path, format));
        var sidecar = TryWriteVertexMapSidecar(primary, format, exportPositions, fitPrior);
        if (sidecar is null && format == MorphMeshFormat.Gltf)
        {
            var mappingOutput = Path.Combine(outputDirectory, "psk-map");
            var (mappingFiles, _) = await ExportStagedMeshAsync(tempPackagePath, meshName,
                mappingOutput, MorphMeshFormat.Psk, cancellationToken);
            var pskPath = mappingFiles.First(path => Path.GetFileNameWithoutExtension(path)
                .Equals(meshName, StringComparison.OrdinalIgnoreCase));
            sidecar = TryWriteGltfVertexMapSidecar(primary, pskPath, exportPositions, fitPrior);
        }
        // A posed head requires its recovery map to avoid applying its pose twice on import.
        return new MorphMeshExportResult(format, [.. produced, RequireVertexMapSidecar(sidecar)], toolOutput);
    }

    private static async Task<(string[] Files, string ToolOutput)> ExportStagedMeshAsync(
        string packagePath, string meshName, string outputDirectory, MorphMeshFormat format,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDirectory);
        var arguments = new List<string> { "-export", "-lods" };
        if (format == MorphMeshFormat.Gltf)
        {
            arguments.Add("-gltf");
        }
        arguments.Add($"-out={outputDirectory}");
        arguments.Add(packagePath);
        arguments.Add(meshName);
        arguments.Add("SkeletalMesh");
        var run = await RunAsync(UModelPath(), arguments, cancellationToken);
        if (run.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"UModel exited with code {run.ExitCode}. {LastUsefulLine(run.Output)}");
        }

        var extensions = format switch
        {
            MorphMeshFormat.Psk => new[] { ".psk", ".pskx" },
            MorphMeshFormat.Gltf => new[] { ".gltf", ".bin" },
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        var produced = Directory.EnumerateFiles(outputDirectory, "*", SearchOption.AllDirectories)
            .Where(path => extensions.Contains(
                           Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) &&
                           IsMeshLodFile(path, meshName))
            .ToArray();
        if (!produced.Any(path => IsPrimaryExtension(path, format)))
        {
            throw new InvalidDataException(
                $"UModel completed but did not produce a {format} mesh. {LastUsefulLine(run.Output)}");
        }
        if (format == MorphMeshFormat.Gltf)
        {
            using var stagedPackage = MEPackageHandler.OpenMEPackage(packagePath, forceLoadFromDisk: true);
            var stagedMesh = stagedPackage.Exports.Single().GetBinaryData<BinarySkeletalMesh>();
            GltfExportTangentRestorer.Restore(stagedMesh, meshName,
                produced.Where(path => IsPrimaryExtension(path, format)).ToArray());
        }
        return (produced, run.Output);
    }

    internal static string[] PublishMeshFiles(IReadOnlyList<string> sources, string sourceDirectory,
        string outputDirectory, CancellationToken cancellationToken = default)
    {
        var outputs = sources.Select(source => Path.Combine(outputDirectory,
            Path.GetRelativePath(sourceDirectory, source))).ToArray();
        var candidates = outputs.Select(path => path + $".{Guid.NewGuid():N}.tmp").ToArray();
        var backups = outputs.Select(path => path + $".{Guid.NewGuid():N}.backup").ToArray();
        var installed = new List<int>();
        var complete = false;
        try
        {
            for (var index = 0; index < sources.Count; index++)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputs[index])!);
                File.Copy(sources[index], candidates[index]);
            }
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = 0; index < sources.Count; index++)
            {
                if (File.Exists(outputs[index]))
                    File.Replace(candidates[index], outputs[index], backups[index], ignoreMetadataErrors: true);
                else
                    File.Move(candidates[index], outputs[index]);
                installed.Add(index);
            }
            complete = true;
            return outputs;
        }
        catch (Exception exception)
        {
            var rollbackErrors = new List<Exception>();
            foreach (var index in installed.AsEnumerable().Reverse())
            {
                try
                {
                    if (File.Exists(backups[index]))
                        File.Move(backups[index], outputs[index], overwrite: true);
                    else
                        File.Delete(outputs[index]);
                }
                catch (Exception rollbackError) { rollbackErrors.Add(rollbackError); }
            }
            if (rollbackErrors.Count > 0) throw new AggregateException([exception, .. rollbackErrors]);
            throw;
        }
        finally
        {
            foreach (var candidate in candidates)
                if (File.Exists(candidate)) File.Delete(candidate);
            if (complete)
                foreach (var backup in backups)
                    if (File.Exists(backup)) File.Delete(backup);
        }
    }

    public IReadOnlyList<MorphMeshPositionCandidate> ReadMeshPositions(string path, SkeletalMeshAsset baseHead) =>
        ReadMeshPositions(path)(baseHead);

    // Decode the file once; correspondence and vertex-count choices remain specific to each candidate base.
    internal Func<SkeletalMeshAsset, IReadOnlyList<MorphMeshPositionCandidate>> ReadMeshPositions(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Imported morph mesh was not found.", path);
        }
        Func<MeshPositionReference, IReadOnlyList<MorphMeshPositionCandidate>> project;
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".gltf" or ".glb")
        {
            var model = ImportedMeshDecoder.LoadGltf(path);
            if (ImportedMeshDecoder.TryReadLexHead(path, model) is { } head)
            {
                // LEX already baked the pose. A neighbouring MFE sidecar belongs
                // to a different export, even when it names the same base head.
                return template => MorphMeshTopologyMatcher.Match(head, template) is { } match
                    ? [new MorphMeshPositionCandidate(match.CoordinateSystem, match.CanonicalOrderPositions)]
                    : [];
            }
            project = ReadGltf(model);
        }
        else if (extension is ".psk" or ".pskx")
            project = ReadPsk(path);
        else
            throw new NotSupportedException("Morph mesh import supports PSK/PSKX and glTF/GLB files.");

        var sidecar = ReadVertexMapSidecar(path);
        return baseHead => ApplyVertexMapSidecar(sidecar,
            project(new MeshPositionReference(baseHead.Positions, baseHead.RenderData?.TextureCoordinates)),
            baseHead.Positions.Length);
    }

    /// <summary>Reads complete detached render geometry, preserving optional rig data.</summary>
    public ImportedMeshAsset ReadMesh(string path) => ImportedMeshDecoder.Read(path);

    internal static string CreateAppliedMeshPackage(
        string packagePath,
        string facePath,
        string temporaryDirectory,
        out string meshName,
        out Vector3[] exportPositions,
        out string baseHeadPath,
        out MorphMeshFitPrior fitPrior)
    {
        using var sourcePackage = MEPackageHandler.OpenMEPackage(packagePath, forceLoadFromDisk: true);
        var face = sourcePackage.Exports.SingleOrDefault(export =>
                       export.ClassName == "BioMorphFace" &&
                       export.InstancedFullPath.Equals(facePath, StringComparison.OrdinalIgnoreCase))
                   ?? throw new KeyNotFoundException($"BioMorphFace '{facePath}' was not found in the open PCC.");
        var baseHeadReference = face.GetProperty<ObjectProperty>("m_oBaseHead")?.ResolveToEntry(sourcePackage)
                                ?? throw new InvalidDataException(
                                    $"BioMorphFace '{facePath}' has no resolvable base head.");
        using var packageCache = new PackageCache();
        var baseHeadExport = new GamePackageReferenceResolver(packageCache).Require(
            baseHeadReference,
            $"BioMorphFace '{facePath}' base head");
        baseHeadPath = baseHeadExport.InstancedFullPath;
        var appliedHead = baseHeadExport.GetBinaryData<BinarySkeletalMesh>()
                          ?? throw new InvalidDataException(
                              $"BioMorphFace '{facePath}' base head has no SkeletalMesh binary.");
        var sourceMorph = MorphFacePackageCodec.ReadMorphData(face);
        var bakedLods = sourceMorph.BakedLods;
        if (bakedLods.Count == 0 || bakedLods[0].Length == 0)
        {
            throw new InvalidDataException($"BioMorphFace '{facePath}' has no baked mesh LODs.");
        }

        var vertexCount = appliedHead.LODModels[0].VertexBufferGPUSkin?.VertexData.Length
                          ?? appliedHead.LODModels[0].ME1VertexBufferGPUSkin.Length;
        if (bakedLods[0].Length != vertexCount)
        {
            throw new InvalidDataException(
                $"BioMorphFace '{facePath}' LOD 0 has {bakedLods[0].Length} vertices; " +
                $"its base head has {vertexCount}.");
        }
        exportPositions = MorphMeshExportPose.Apply(appliedHead, bakedLods, sourceMorph.FinalSkeleton);
        fitPrior = new MorphMeshFitPrior(baseHeadPath, sourceMorph.MorphFeatures, sourceMorph.FinalSkeleton, bakedLods);
        meshName = face.ObjectName.Instanced;
        return WriteGeometryPackage(appliedHead, face.Game,
            Path.Combine(temporaryDirectory, "MorphFaceExport.pcc"), face.ObjectName);
    }

    internal static string CreateAttachmentMeshPackage(SkeletalMeshAsset source,
        IReadOnlyList<BoneTranslation> finalSkeleton, string temporaryDirectory, string meshName)
    {
        using var sourcePackage = MEPackageHandler.OpenMEPackage(source.Source.PackagePath, forceLoadFromDisk: true);
        var entry = sourcePackage.FindEntry(source.Source.InstancedPath, "SkeletalMesh")
            ?? throw new InvalidDataException($"SkeletalMesh '{source.Source.InstancedPath}' was not found in its source package.");
        using var cache = new PackageCache();
        var resolved = entry is ExportEntry export ? export
            : new GamePackageReferenceResolver(cache).Require(entry, "attachment mesh");
        var mesh = resolved.GetBinaryData<BinarySkeletalMesh>();
        // The staging package uses identity LOD maps; retain the preview's resolved slots.
        if (mesh.LODModels.Length != source.Lods.Count)
            throw new InvalidDataException("Attachment mesh LODs no longer match the loaded geometry.");
        for (var i = 0; i < mesh.LODModels.Length; i++)
        {
            var lod = source.FindLod(i) ?? throw new InvalidDataException("Attachment mesh LOD is missing.");
            var sections = mesh.LODModels[i].Sections;
            if (sections.Length != lod.Topology.Sections.Count)
                throw new InvalidDataException("Attachment mesh sections no longer match the loaded geometry.");
            for (var j = 0; j < sections.Length; j++)
            {
                var slot = lod.Topology.Sections[j].MaterialIndex;
                if (slot < 0 || slot >= mesh.Materials.Length || slot > ushort.MaxValue)
                    throw new InvalidDataException("Attachment mesh section has an invalid material slot.");
                sections[j].MaterialIndex = (ushort)slot;
                sections[j].NumTriangles = lod.Topology.Sections[j].TriangleCount;
            }
        }
        MorphMeshExportPose.Apply(mesh, [], finalSkeleton);
        return WriteGeometryPackage(mesh, resolved.Game,
            Path.Combine(temporaryDirectory, "AttachmentExport.pcc"), meshName);
    }

    private static string WriteGeometryPackage(BinarySkeletalMesh mesh, MEGame game, string path, NameReference meshName)
    {
        MEPackageHandler.CreateAndSavePackage(path, game);
        using var temporaryPackage = MEPackageHandler.OpenMEPackage(path, forceLoadFromDisk: true);

        // UModel only needs the SkeletalMesh binary. Cloning the base head's full
        // dependency graph also clones MICs whose texture parameters can retain
        // valid negative import UIndexes. UModel 1589 then tries to load those
        // imports as exports and aborts before reaching the mesh. Keep the staging
        // package geometry-only and preserve the number of material slots as nulls.
        Array.Fill(mesh.Materials, 0);
        var clonedHead = ExportCreator.CreateExport(temporaryPackage, meshName, "SkeletalMesh", indexed: false);
        clonedHead.WriteProperty(MeshHelper.GetLodInfoForSkeletalMesh(mesh, game));
        clonedHead.WriteBinary(mesh);
        // ObjectNameString exposes only the base FName text. Preserve its
        // numeric instance suffix because UModel selects the exported object
        // by the full instance name (for example, Skel_HMM_1).
        temporaryPackage.Save(path);
        return path;
    }

    internal static string? TryWriteVertexMapSidecar(
        string meshPath,
        MorphMeshFormat format,
        IReadOnlyList<Vector3> exportPositions,
        MorphMeshFitPrior fitPrior)
    {
        var baseHead = new MeshPositionReference(exportPositions);
        var candidates = format switch
        {
            MorphMeshFormat.Psk => ReadPsk(meshPath)(baseHead),
            MorphMeshFormat.Gltf => ReadGltf(meshPath)(baseHead),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        foreach (var candidate in candidates.Where(value =>
                     value.IsFileOrder))
        {
            if (!TryMatchExactVertexSet(candidate.Positions, exportPositions, out var exportedToBase))
            {
                continue;
            }
            var sidecarPath = meshPath + ".mfe.json";
            return WriteSidecar(sidecarPath, candidate, exportedToBase, fitPrior,
                format == MorphMeshFormat.Gltf ? CurrentGltfTangentBasis : null);
        }
        return null;
    }

    internal static string? TryWriteGltfVertexMapSidecar(
        string gltfPath,
        string pskPath,
        IReadOnlyList<Vector3> exportPositions,
        MorphMeshFitPrior fitPrior)
    {
        var baseHead = new MeshPositionReference(exportPositions);
        var pskCandidates = ReadPsk(pskPath)(baseHead);
        var gltfCandidates = ReadGltf(gltfPath)(baseHead);
        foreach (var candidate in pskCandidates.Where(value =>
                     value.IsFileOrder))
        {
            if (!TryMatchExactVertexSet(candidate.Positions, exportPositions, out var pskToBase))
            {
                continue;
            }
            foreach (var gltfCandidate in gltfCandidates.Where(value =>
                          value.IsFileOrder))
            {
                // The two UModel exporters need not use the same vertex order.
                // Prove correspondence before borrowing the PSK-to-bake map;
                // corrections must never conceal a reflected basis or a reorder.
                if (!TryMatchExactVertexSet(gltfCandidate.Positions, candidate.Positions, out var gltfToPsk))
                {
                    continue;
                }
                var exportedToBase = gltfToPsk.Select(index => pskToBase[index]).ToArray();
                if (gltfCandidate.Positions.Where((position, index) =>
                        Vector3.DistanceSquared(position, exportPositions[exportedToBase[index]]) >
                        VertexMapTolerance * VertexMapTolerance).Any())
                {
                    continue;
                }
                return WriteSidecar(gltfPath + ".mfe.json", gltfCandidate, exportedToBase, fitPrior, CurrentGltfTangentBasis);
            }
        }
        return null;
    }

    private static string WriteSidecar(
        string sidecarPath,
        MorphMeshPositionCandidate candidate,
        int[] exportedToBase,
        MorphMeshFitPrior fitPrior,
        string? tangentBasis)
    {
        var corrections = exportedToBase.SelectMany((baseIndex, exportedIndex) =>
        {
            // Correspondence was proven against the posed export. Restore the
            // original unposed bake before reapplying its retained final bones.
            var value = fitPrior.BakedLods[0][baseIndex] - candidate.Positions[exportedIndex];
            return new[] { value.X, value.Y, value.Z };
        }).ToArray();
        WriteSidecarFile(sidecarPath, new VertexMapSidecar(
            3,
            candidate.CoordinateSystem,
            exportedToBase,
            corrections,
            fitPrior.BaseHeadPath,
            fitPrior.MorphFeatures.Select(value =>
                new SidecarMorphFeature(value.Name, value.Offset)).ToArray(),
            fitPrior.FinalSkeleton.Select(value => new SidecarBoneTranslation(
                value.BoneName,
                value.Translation.X,
                value.Translation.Y,
                value.Translation.Z)).ToArray(),
            EncodeBakedLods(fitPrior.BakedLods),
            tangentBasis));
        return sidecarPath;
    }

    internal static string RequireVertexMapSidecar(string? sidecar) => sidecar
        ?? throw UserFacingMessage.CreateError("loc_MeshExport_UnverifiedRoundTrip",
            "Generated mesh has no proven posed-to-authored vertex map.");

    private static void WriteSidecarFile(string path, VertexMapSidecar sidecar) =>
        File.WriteAllText(path, JsonSerializer.Serialize(
            sidecar,
            new JsonSerializerOptions { WriteIndented = true }));

    private static float[][] EncodeBakedLods(IReadOnlyList<Vector3[]> bakedLods) =>
        bakedLods.Select(lod => lod.SelectMany(value => new[]
        {
            value.X,
            value.Y,
            value.Z
        }).ToArray()).ToArray();

    private static Vector3[][] DecodeBakedLods(IReadOnlyList<float[]> bakedLods) =>
        bakedLods.Select((lod, lodIndex) =>
        {
            if (lod.Length % 3 != 0)
            {
                throw new InvalidDataException(
                    $"Mesh sidecar baked LOD {lodIndex} does not contain XYZ triplets.");
            }
            return Enumerable.Range(0, lod.Length / 3)
                .Select(index => new Vector3(lod[index * 3], lod[index * 3 + 1], lod[index * 3 + 2]))
                .ToArray();
        }).ToArray();

    private static VertexMapSidecar? ReadVertexMapSidecar(string meshPath)
    {
        var path = meshPath + ".mfe.json";
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<VertexMapSidecar>(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
    }

    internal static bool IsLegacyGltfTangentExport(string meshPath, string? generator, IReadOnlyList<Vector3> positions)
    {
        if (generator?.StartsWith("UE Viewer (umodel) build ", StringComparison.Ordinal) != true ||
            positions.Count == 0 || positions.Count > int.MaxValue / 3)
            return false;

        VertexMapSidecar? sidecar;
        try { sidecar = ReadVertexMapSidecar(meshPath); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (JsonException) { return false; }
        if (sidecar is not
            {
                Version: 3, TangentBasis: null,
                CoordinateSystem: "glTF stream 1, XZY, file order",
                ExportedToBase: not null, Corrections: not null,
                MorphFeatures: not null, FinalSkeleton: not null, BakedLods: { Length: > 0 }
            } || string.IsNullOrWhiteSpace(sidecar.BaseHeadPath))
            return false;

        var count = positions.Count;
        var mapping = sidecar.ExportedToBase;
        var corrections = sidecar.Corrections;
        var lods = sidecar.BakedLods;
        if (mapping.Length != count || corrections.Length != count * 3 ||
            mapping.Any(index => index < 0 || index >= count) || mapping.Distinct().Count() != count ||
            lods[0] is null || lods[0].Length != count * 3 ||
            lods.Any(lod => lod is null || lod.Length % 3 != 0 || lod.Any(value => !float.IsFinite(value))) ||
            corrections.Any(value => !float.IsFinite(value)) ||
            sidecar.MorphFeatures.Any(value => value is null || string.IsNullOrWhiteSpace(value.Name) || !float.IsFinite(value.Offset)) ||
            sidecar.FinalSkeleton.Any(value => value is null || string.IsNullOrWhiteSpace(value.BoneName) ||
                !float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z)))
            return false;

        for (var i = 0; i < count; i++)
        {
            var position = positions[i];
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return false;
            var correction = new Vector3(corrections[i * 3], corrections[i * 3 + 1], corrections[i * 3 + 2]);
            var baseOffset = mapping[i] * 3;
            var baked = new Vector3(lods[0][baseOffset], lods[0][baseOffset + 1], lods[0][baseOffset + 2]);
            var distance = Vector3.DistanceSquared(position + correction, baked);
            if (!float.IsFinite(distance) || distance > VertexMapTolerance * VertexMapTolerance) return false;
        }
        return true;
    }

    private static IReadOnlyList<MorphMeshPositionCandidate> ApplyVertexMapSidecar(
        VertexMapSidecar? sidecar,
        IReadOnlyList<MorphMeshPositionCandidate> candidates,
        int expectedVertexCount)
    {
        if (sidecar is null) return candidates;
        var prior = sidecar is
            { Version: 3, BaseHeadPath: not null, MorphFeatures: not null, FinalSkeleton: not null, BakedLods: not null }
            ? new MorphMeshFitPrior(
                sidecar.BaseHeadPath,
                sidecar.MorphFeatures.Select(value =>
                    new MorphFeatureValue(value.Name, value.Offset)).ToArray(),
                sidecar.FinalSkeleton.Select(value => new BoneTranslation(
                    value.BoneName,
                    new Vector3(value.X, value.Y, value.Z))).ToArray(),
                DecodeBakedLods(sidecar.BakedLods))
            : null;
        var candidatesWithPrior = candidates
            .Select(candidate => candidate with { Prior = prior })
            .ToArray();
        var source = sidecar is { Version: 1 or 2 or 3 } &&
                     sidecar.ExportedToBase.Length == expectedVertexCount
            ? candidatesWithPrior.FirstOrDefault(value =>
                value.CoordinateSystem.Equals(sidecar.CoordinateSystem, StringComparison.Ordinal))
            : null;
        if (source is null || source.Positions.Count != expectedVertexCount ||
            sidecar!.ExportedToBase.Distinct().Count() != expectedVertexCount ||
            sidecar.ExportedToBase.Any(index => index < 0 || index >= expectedVertexCount))
        {
            return candidatesWithPrior;
        }
        var reordered = new Vector3[expectedVertexCount];
        for (var exportedIndex = 0; exportedIndex < expectedVertexCount; exportedIndex++)
        {
            var correction = sidecar.Corrections is { } corrections &&
                             corrections.Length == expectedVertexCount * 3
                ? new Vector3(
                    corrections[exportedIndex * 3],
                    corrections[exportedIndex * 3 + 1],
                    corrections[exportedIndex * 3 + 2])
                : Vector3.Zero;
            reordered[sidecar.ExportedToBase[exportedIndex]] =
                source.Positions[exportedIndex] + correction;
        }
        return
        [
            new MorphMeshPositionCandidate(
                $"{source.CoordinateSystem}, MFE vertex map",
                reordered,
                prior) { HasValidatedSidecarMap = true },
            .. candidatesWithPrior
        ];
    }

    private const float VertexMapTolerance = 0.001f;

    private static bool TryMatchExactVertexSet(
        IReadOnlyList<Vector3> exported,
        IReadOnlyList<Vector3> baked,
        out int[] exportedToBase)
    {
        exportedToBase = [];
        if (exported.Count != baked.Count)
        {
            return false;
        }
        var available = Enumerable.Range(0, baked.Count).ToHashSet();
        var mapping = new int[exported.Count];
        for (var exportedIndex = 0; exportedIndex < exported.Count; exportedIndex++)
        {
            var nearest = -1;
            var nearestDistance = VertexMapTolerance * VertexMapTolerance;
            foreach (var baseIndex in available)
            {
                var distance = Vector3.DistanceSquared(exported[exportedIndex], baked[baseIndex]);
                if (distance <= nearestDistance)
                {
                    nearest = baseIndex;
                    nearestDistance = distance;
                    if (distance == 0) break;
                }
            }
            if (nearest < 0)
            {
                return false;
            }
            mapping[exportedIndex] = nearest;
            available.Remove(nearest);
        }
        exportedToBase = mapping;
        return true;
    }

    private sealed record MeshPositionReference(
        IReadOnlyList<Vector3> Positions,
        IReadOnlyList<Vector2>? TextureCoordinates = null);

    private static Func<MeshPositionReference, IReadOnlyList<MorphMeshPositionCandidate>> ReadPsk(string path)
    {
        var psk = PSK.FromFile(path);
        // UModel collapses identical point positions but retains one wedge per GPU
        // vertex. Re-expand through PointIndex to restore BioMorphFace vertex order.
        var points = psk.Points
            .Select(value => new Vector3(value.X, -value.Y, value.Z))
            .ToArray();
        return reference =>
        {
            var positions = points.Length == reference.Positions.Count
                ? points
                : psk.Wedges.Count == reference.Positions.Count
                    ? psk.Wedges.Select(wedge => points[wedge.PointIndex]).ToArray()
                    : points;
            return [new MorphMeshPositionCandidate("PSK (Y handedness restored), file order", positions)
                { IsFileOrder = true }];
        };
    }

    private static Func<MeshPositionReference, IReadOnlyList<MorphMeshPositionCandidate>> ReadGltf(string path) =>
        ReadGltf(ImportedMeshDecoder.LoadGltf(path));

    private static Func<MeshPositionReference, IReadOnlyList<MorphMeshPositionCandidate>> ReadGltf(ModelRoot model)
    {
        var streams = model.LogicalMeshes
            .SelectMany(mesh => mesh.Primitives)
            .Select(primitive => new VertexStream(
                primitive.GetVertexAccessor("POSITION")?.AsVector3Array().ToArray() ?? [],
                primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array().ToArray() ?? []))
            .Where(stream => stream.Positions.Length > 0)
            .DistinctBy(stream => stream.Positions)
            .ToArray();
        return baseHead =>
        {
            var expectedVertexCount = baseHead.Positions.Count;
            var exact = streams.Where(stream => stream.Positions.Length == expectedVertexCount).ToArray();
            IReadOnlyList<VertexStream> viable = exact.Length > 0
                ? exact
                : streams.Sum(stream => stream.Positions.Length) == expectedVertexCount
                    ? [new VertexStream(
                        streams.SelectMany(stream => stream.Positions).ToArray(),
                        streams.SelectMany(stream => stream.TextureCoordinates).ToArray())]
                    : streams;
            return viable.SelectMany((stream, index) => CoordinateCandidates(
                    stream.Positions,
                    stream.TextureCoordinates,
                    $"glTF stream {index + 1}",
                    scale: 100,
                    baseHead))
                .ToArray();
        };
    }

    private static IEnumerable<MorphMeshPositionCandidate> CoordinateCandidates(
        Vector3[] source,
        Vector2[] textureCoordinates,
        string label,
        float scale,
        MeshPositionReference baseHead)
    {
        var transforms = new (string Name, Func<Vector3, Vector3> Apply)[]
        {
            ("XYZ", value => value * scale),
            ("XZY", value => ImportedMeshDecoder.GltfToCanonicalVector(value) * scale),
            ("X-YZ", value => new Vector3(value.X, -value.Y, value.Z) * scale),
            ("XZ-Y", value => new Vector3(value.X, value.Z, -value.Y) * scale),
            ("X-ZY", value => new Vector3(value.X, -value.Z, value.Y) * scale)
        };
        foreach (var transform in transforms)
        {
            var positions = source.Select(transform.Apply).ToArray();
            if (TryReorderByTextureCoordinates(
                    positions, textureCoordinates, baseHead, flipV: false, out var reordered))
            {
                yield return new MorphMeshPositionCandidate($"{label}, {transform.Name}, UV order", reordered);
            }
            if (TryReorderByTextureCoordinates(
                    positions, textureCoordinates, baseHead, flipV: true, out reordered))
            {
                yield return new MorphMeshPositionCandidate($"{label}, {transform.Name}, flipped-V order", reordered);
            }
            yield return new MorphMeshPositionCandidate($"{label}, {transform.Name}, file order", positions)
                { IsFileOrder = true };
        }
    }

    private static bool TryReorderByTextureCoordinates(
        IReadOnlyList<Vector3> importedPositions,
        IReadOnlyList<Vector2> importedTextureCoordinates,
        MeshPositionReference baseHead,
        bool flipV,
        out Vector3[] reordered)
    {
        reordered = [];
        var baseUvs = baseHead.TextureCoordinates;
        if (baseUvs is null ||
            importedPositions.Count != baseHead.Positions.Count ||
            importedTextureCoordinates.Count != importedPositions.Count ||
            baseUvs.Count != baseHead.Positions.Count)
        {
            return false;
        }

        static (int U, int V) Key(Vector2 value) =>
            ((int)MathF.Round(value.X * 65536), (int)MathF.Round(value.Y * 65536));
        var destinationGroups = baseUvs
            .Select((value, index) => (Key: Key(value), Index: index))
            .GroupBy(value => value.Key)
            .ToDictionary(group => group.Key, group => group.Select(value => value.Index).ToList());
        var sourceGroups = importedTextureCoordinates
            .Select((value, index) =>
            {
                var normalized = flipV ? new Vector2(value.X, 1 - value.Y) : value;
                return (Key: Key(normalized), Index: index);
            })
            .GroupBy(value => value.Key)
            .ToArray();
        if (sourceGroups.Sum(group => group.Count()) != baseHead.Positions.Count)
        {
            return false;
        }

        reordered = new Vector3[baseHead.Positions.Count];
        foreach (var sourceGroup in sourceGroups)
        {
            if (!destinationGroups.TryGetValue(sourceGroup.Key, out var destinations) ||
                destinations.Count != sourceGroup.Count())
            {
                reordered = [];
                return false;
            }
            var available = destinations.ToList();
            foreach (var sourceIndex in sourceGroup.Select(value => value.Index))
            {
                var destination = available.MinBy(index =>
                    Vector3.DistanceSquared(baseHead.Positions[index], importedPositions[sourceIndex]));
                reordered[destination] = importedPositions[sourceIndex];
                available.Remove(destination);
            }
        }
        return true;
    }

    private static async Task<int> GetUModelBuildAsync(string executable, CancellationToken cancellationToken)
    {
        var result = await RunAsync(executable, ["-version"], cancellationToken);
        var match = Regex.Match(result.Output, @"Compiled .*? (\d+)\)", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, out var build) ? build : 0;
    }

    private static async Task<ProcessResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start)
                            ?? throw new InvalidOperationException("UModel could not be started.");
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var output = string.Join(Environment.NewLine,
            new[] { await outputTask, await errorTask }.Where(value => !string.IsNullOrWhiteSpace(value)));
        return new ProcessResult(process.ExitCode, output);
    }

    private static string UModelPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LegendaryExplorer",
        "staticexecutables",
        "umodel",
        "umodel.exe");

    private static string LastUsefulLine(string output) => output
        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
        .LastOrDefault()?.Trim() ?? "No diagnostic output was returned.";

    private static bool IsPrimaryExtension(string path, MorphMeshFormat format) =>
        format switch
        {
            MorphMeshFormat.Psk => Path.GetExtension(path).Equals(".psk", StringComparison.OrdinalIgnoreCase) ||
                                   Path.GetExtension(path).Equals(".pskx", StringComparison.OrdinalIgnoreCase),
            MorphMeshFormat.Gltf => Path.GetExtension(path).Equals(".gltf", StringComparison.OrdinalIgnoreCase),
            _ => false
        };

    private static bool IsMeshLodFile(string path, string meshName)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.Equals(meshName, StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith(meshName + "_Lod", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ProcessResult(int ExitCode, string Output);
    private sealed record VertexMapSidecar(
        int Version,
        string CoordinateSystem,
        int[] ExportedToBase,
        float[]? Corrections = null,
        string? BaseHeadPath = null,
        SidecarMorphFeature[]? MorphFeatures = null,
        SidecarBoneTranslation[]? FinalSkeleton = null,
        float[][]? BakedLods = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TangentBasis = null);
    private sealed record SidecarMorphFeature(string Name, float Offset);
    private sealed record SidecarBoneTranslation(string BoneName, float X, float Y, float Z);
    private sealed record VertexStream(Vector3[] Positions, Vector2[] TextureCoordinates);
}
