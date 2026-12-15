using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.LegendaryExplorer;
using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Unreal;
using LegendaryExplorerCore.Unreal.BinaryConverters;

namespace MorphFaceEditor.Tests;

internal static class NativeMaterialReaderTests
{
    internal static IReadOnlyList<TestCase> All { get; } =
    [
        new("broken attachment materials fall back without blocking face authoring", BrokenAttachmentMaterialFallsBack),
        new("missing cube faces affect only materials whose shader binds them", MissingCubeFacesArePreviewOnly),
    ];

    private static void MissingCubeFacesArePreviewOnly()
    {
        LegendaryExplorerCoreRuntime.Initialize();
        var files = InstalledGameAssetResolver.GetOfficialPackages(MorphFaceGame.LE3);
        if (!files.ContainsKey("BIOG_Humanoid_MASTER_MTR_R.pcc"))
            throw new TestSkippedException("The installed LE3 Turian eye master is unavailable.");

        var path = Path.Combine(Path.GetTempPath(), $"MFE-MissingCubeFace-{Guid.NewGuid():N}.pcc");
        try
        {
            using var package = MEPackageHandler.CreateMemoryEmptyPackage(path, MEGame.LE3);
            var face = package.CreateExport("Face", "BioMorphFace", indexed: false);
            var root = package.CreatePackageImport("BIOG_Humanoid_MASTER_MTR_R");
            var group = package.CreateImport("Package", "Turian", root);
            var master = package.CreateImport("Material", "TUR_HED_EYE_MASTER_MAT", group);
            var cube = package.CreateExport("ModdedCube", "TextureCube", indexed: false);
            cube.WriteBinary(new UTextureCube());
            var missing = package.CreateImport("Texture2D", "MissingFace", package.CreatePackageImport("MFE_MissingMod"));
            cube.WriteProperty(new ObjectProperty(missing, "FacePosX"));

            ExportEntry Eye(string name, string parameter)
            {
                var mic = package.CreateExport(name, "MaterialInstanceConstant", indexed: false);
                mic.WriteProperty(new ObjectProperty(master, "Parent"));
                mic.WriteProperty(new ArrayProperty<StructProperty>([new StructProperty("TextureParameterValue", false,
                    new NameProperty(parameter, "ParameterName"), new ObjectProperty(cube, "ParameterValue"))],
                    "TextureParameterValues"));
                return mic;
            }
            var unused = Eye("Unused", "UnusedModdedCubeMap");
            var bound = Eye("Bound", "CubeMap");
            package.Save(path);

            using var cache = new PackageCache();
            var installed = new InstalledGameAssetResolver(_ => files, _ => null);
            var reader = new MorphFaceMaterialReader(cache, new GamePackageReferenceResolver(cache, installed));
            var metadata = reader.Read(face, [unused, bound], [], decodeTextures: false);
            TestAssert.Equal(2, metadata.Materials.Materials.Count);
            var loaded = reader.Read(face, [unused, bound], []).Materials;
            var intact = loaded.Find(MorphFacePackageReader.ToIdentity(unused)!)!;
            var fallback = loaded.Find(MorphFacePackageReader.ToIdentity(bound)!)!;
            TestAssert.True(intact.CompiledPreview?.Color.Textures.Any(t => t.ParameterName == "CubeMap" && t.Cube is not null) == true,
                intact.CompiledPreviewFailure ?? "An unused override hid the stock eye reflection.");
            TestAssert.True(fallback.CompiledPreview is null && fallback.CompiledPreviewFailure?.Contains("FacePosX") == true &&
                            fallback.Textures.ContainsKey("EYE_Diff"),
                "A missing bound cube face should disable only that preview and preserve the eye diffuse.");
        }
        finally { File.Delete(path); }
    }

    private static void BrokenAttachmentMaterialFallsBack()
    {
        LegendaryExplorerCoreRuntime.Initialize();
        var packagePath = Path.Combine(Path.GetTempPath(), $"MFE-AttachmentFallback-{Guid.NewGuid():N}.pcc");
        MEPackageHandler.CreateAndSavePackage(packagePath, MEGame.LE2);
        try
        {
            using var package = MEPackageHandler.OpenMEPackage(packagePath, forceLoadFromDisk: true);
            var face = package.CreateExport("Face", "BioMorphFace", indexed: false);
            var attachment = package.CreateExport(
                "HMM_HAT_Broken_MAT", "MaterialInstanceConstant", indexed: false);
            var missingRoot = package.CreatePackageImport("MissingAttachmentMaster");
            var missingGroup = package.CreateImport("Package", "Human", missingRoot);
            var missingParent = package.CreateImport("Material", "MissingParent", missingGroup);
            attachment.WriteProperty(new ObjectProperty(missingParent, "Parent"));
            package.Save();

            using var cache = new PackageCache();
            var materialReader = new MorphFaceMaterialReader(
                cache, new GamePackageReferenceResolver(cache));
            var result = materialReader.Read(face, [], [attachment]);
            var fallback = result.Materials.Find(MorphFacePackageReader.ToIdentity(attachment)!);

            TestAssert.True(fallback is not null,
                "The broken attachment material did not produce a blank fallback.");
            TestAssert.Equal(HeadMaterialFamily.Accessory, fallback!.Family);
            TestAssert.Equal(0, fallback.Scalars.Count);
            TestAssert.Equal(0, fallback.Vectors.Count);
            TestAssert.Equal(0, fallback.Textures.Count);
            TestAssert.Equal(1, result.Warnings.Count);
            TestAssert.True(result.Warnings[0].Contains("MissingParent", StringComparison.Ordinal),
                "The attachment fallback did not retain the material failure for diagnostics.");
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

}
