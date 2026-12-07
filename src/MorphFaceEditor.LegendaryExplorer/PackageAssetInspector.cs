using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Unreal.BinaryConverters;
using MorphFaceEditor.Core.Domain;

namespace MorphFaceEditor.LegendaryExplorer;

public static class PackageAssetInspector
{
    // A source package may store a texture locally while RON/registry identities
    // include its linker name. A stale UIndex never authorizes a different path.
    internal static ExportEntry ResolveTextureExport(IMEPackage source, AssetIdentity identity)
    {
        bool Matches(ExportEntry export) =>
            export.ClassName.Equals("Texture2D", StringComparison.OrdinalIgnoreCase) &&
            (export.InstancedFullPath.Equals(identity.InstancedPath, StringComparison.OrdinalIgnoreCase) ||
             $"{Path.GetFileNameWithoutExtension(source.FilePath)}.{export.InstancedFullPath}"
                 .Equals(identity.InstancedPath, StringComparison.OrdinalIgnoreCase));

        if (identity.UIndex > 0 && source.IsUExport(identity.UIndex) &&
            source.GetUExport(identity.UIndex) is { } indexed && Matches(indexed))
            return indexed;
        var matches = source.Exports.Where(Matches).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException(
            $"Texture2D '{identity.InstancedPath}' was {(matches.Length == 0 ? "not found" : "ambiguous")} in '{identity.PackagePath}'.");
    }

    public static PackageInventory Inventory(string packagePath, IEnumerable<string>? classNames = null)
    {
        LegendaryExplorerCoreRuntime.Initialize();
        var fullPath = RequireFile(packagePath);
        var classes = classNames?.ToArray();
        var needsMeshes = classes?.Contains("SkeletalMesh", StringComparer.OrdinalIgnoreCase) == true;
        using var package = MEPackageHandler.UnsafePartialLoad(fullPath,
            export => needsMeshes && NeedsMeshData(export));
        return Inventory(package, classes);
    }

    /// <summary>Reads both workspace catalogues from one fresh PCC; retains no open package or cache.</summary>
    public static WorkspacePackageInventory InventoryWorkspace(string packagePath, bool warmPreviewShaders = false)
    {
        LegendaryExplorerCoreRuntime.Initialize();
        var fullPath = RequireFile(packagePath);
        using var package = MEPackageHandler.UnsafePartialLoad(fullPath,
            export => NeedsMeshData(export) || !export.IsDefaultObject &&
                export.ClassName.Equals("BioMorphFace", StringComparison.OrdinalIgnoreCase));
        if (warmPreviewShaders) _ = PreviewShaderIndexWarmup.Start(package.Game);
        var faces = MorphFaceReferenceInspector.Inspect(package, out var game);
        return new(game, faces, Inventory(package, ["Texture2D", "SkeletalMesh"]));
    }

    private static PackageInventory Inventory(IMEPackage package, IEnumerable<string>? classNames)
    {
        var classSet = classNames is null
            ? null
            : new HashSet<string>(classNames, StringComparer.OrdinalIgnoreCase);

        var entries = package.Exports
            .Where(export => classSet is null || classSet.Contains(export.ClassName))
            .Select(export => new PackageEntrySummary(
                export.UIndex,
                export.InstancedFullPath,
                export.ObjectName.Instanced,
                export.ClassName,
                export.IsDefaultObject)
            {
                BoneCount = classSet?.Contains("SkeletalMesh") == true &&
                            export.ClassName.Equals("SkeletalMesh", StringComparison.OrdinalIgnoreCase) &&
                            !export.IsDefaultObject
                    ? TryGetBoneCount(export)
                    : null
            })
            .OrderBy(entry => entry.UIndex)
            .ToArray();

        return new PackageInventory(
            package.FilePath,
            package.Game.ToString(),
            PackageFingerprint.Capture(package.FilePath),
            entries);
    }

    private static int? TryGetBoneCount(ExportEntry export)
    {
        try
        {
            return export.GetBinaryData<SkeletalMesh>().RefSkeleton?.Length;
        }
        catch (Exception)
        {
            // A broken mesh should not hide the rest of the package inventory.
            return null;
        }
    }

    private static bool NeedsMeshData(ExportEntry export) => !export.IsDefaultObject &&
        export.ClassName.Equals("SkeletalMesh", StringComparison.OrdinalIgnoreCase);

    public static AssetDiscoveryResult Discover(
        string rootPath,
        IReadOnlyCollection<string> classNames,
        Action<int, int, string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        LegendaryExplorerCoreRuntime.Initialize();
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentNullException.ThrowIfNull(classNames);
        if (classNames.Count == 0)
        {
            throw new ArgumentException("At least one class name is required.", nameof(classNames));
        }

        var fullRoot = Path.GetFullPath(rootPath);
        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException(fullRoot);
        }

        var packagePaths = Directory
            .EnumerateFiles(fullRoot, "*.pcc", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var classSet = new HashSet<string>(classNames, StringComparer.OrdinalIgnoreCase);
        var matches = new List<PackageInventory>();
        var failures = new List<string>();

        for (var index = 0; index < packagePaths.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = packagePaths[index];
            progress?.Invoke(index + 1, packagePaths.Length, path);
            try
            {
                using var package = MEPackageHandler.UnsafePartialLoad(path, _ => false);
                var entries = package.Exports
                    .Where(export => classSet.Contains(export.ClassName) && !export.IsDefaultObject)
                    .Select(export => new PackageEntrySummary(
                        export.UIndex,
                        export.InstancedFullPath,
                        export.ObjectName.Instanced,
                        export.ClassName,
                        export.IsDefaultObject))
                    .OrderBy(entry => entry.UIndex)
                    .ToArray();

                if (entries.Length > 0)
                {
                    matches.Add(new PackageInventory(
                        Path.GetFullPath(path),
                        package.Game.ToString(),
                        PackageFingerprint.Capture(path),
                        entries));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
            {
                failures.Add($"{path}: {exception.Message}");
            }
        }

        return new AssetDiscoveryResult(fullRoot, packagePaths.Length, failures.Count, matches, failures);
    }

    private static string RequireFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        return File.Exists(fullPath)
            ? fullPath
            : throw new FileNotFoundException("Package file was not found.", fullPath);
    }
}
