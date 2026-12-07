using System.Globalization;
using System.IO;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.Infrastructure;
using MorphFaceEditor.LegendaryExplorer;

namespace MorphFaceEditor.Services;

/// <summary>Installed Player scar textures for the active head. Applied only to viewport materials.</summary>
internal sealed class PlayerAlignmentScarPreview(
    IReadOnlyList<IReadOnlyList<MaterialTextureBinding>?> stages, MorphFaceGame game)
{
    internal const string Emissive = "HED_Face_Alignment_Emis";
    internal const string Normal = "HED_Face_Alignment_Norm";
    internal const string Eyes = "EYE_Diff";
    internal const string EmissiveScalar = "Emis_Scalar";

    private static readonly (string Path, MaterialParameterDefinition Definition)[] Textures =
    [
        ("Emissive.{0}Face_EmisScars_{1}",
            new(Emissive, Emissive, "", MaterialParameterKind.Texture, HeadMaterialFamily.Skin)),
        ("Scar.{0}Face_NormScars_{1}",
            new(Normal, Normal, "", MaterialParameterKind.Texture, HeadMaterialFamily.Skin, TextureRole: TextureRole.Normal)),
        ("Eye.{0}Eye_EmisScars_{1}",
            new(Eyes, Eyes, "", MaterialParameterKind.Texture, HeadMaterialFamily.Eyes,
                TextureRole: TextureRole.Diffuse, ColorSpace: TextureColorSpace.Srgb, AlphaPolicy: TextureAlphaPolicy.Mask))
    ];

    internal static async Task<PlayerAlignmentScarPreview?> LoadAsync(
        PackageReferenceService references, MorphFaceGame game, bool isFemale, CancellationToken cancellationToken)
    {
        var family = isFemale ? "HMF" : "HMM";
        var packageName = $"BIOG_{family}_HED_Alignment";
        string packagePath;
        try
        {
            packagePath = await Task.Run(
                () => InstalledGameAssetResolver.ResolvePackage(game, packageName + ".pcc"), cancellationToken);
        }
        catch (IOException exception)
        {
            AppLog.Warning($"ALIGNMENT:PACKAGE-UNAVAILABLE {game} {family} {exception.Message}");
            return null;
        }

        var requests = Enumerable.Range(1, 5).SelectMany(stage => Textures.Select(texture =>
            new TextureReadRequest(packagePath,
                packageName + "." + string.Format(CultureInfo.InvariantCulture, texture.Path,
                    isFemale ? "HMF_" : "", stage.ToString("00", CultureInfo.InvariantCulture)),
                texture.Definition))).ToArray();
        var results = await references.LoadTexturesAsync(requests, cancellationToken);
        var stages = new IReadOnlyList<MaterialTextureBinding>?[5];
        for (var index = 0; index < stages.Length; index++)
        {
            var offset = index * Textures.Length;
            var stage = results.Skip(offset).Take(Textures.Length).ToArray();
            if (stage.All(value => value.Texture is not null))
            {
                stages[index] = stage.Select((value, slot) =>
                    new MaterialTextureBinding(Textures[slot].Definition.Name, value.Texture!)).ToArray();
            }
            else
            {
                AppLog.Warning($"ALIGNMENT:STAGE-UNAVAILABLE {game} {family} STAGE:{index + 1} " +
                    string.Join(" | ", stage.Where(value => value.Error is not null).Select(value => value.Error!.Message)));
            }
        }
        return stages.Any(stage => stage is not null) ? new(stages, game) : null;
    }

    internal ResolvedHeadMaterialSet Apply(
        LoadedMorphFace loaded, ResolvedHeadMaterialSet materials, int renegadePercent,
        float? authoredEyeEmissive = null)
    {
        // The bar starts at stage 01 (zero Renegade) and advances once per snap.
        var stage = stages[Math.Clamp((renegadePercent + 12) / 25, 0, 4)];
        if (stage is null || loaded.BaseHead.RenderData is not { } head) return materials;

        var result = new Dictionary<string, ResolvedHeadMaterial>(materials.Materials, StringComparer.OrdinalIgnoreCase);
        foreach (var slot in head.MaterialSlots)
        {
            if (materials.Find(slot) is not { } material) continue;
            var replacements = stage.Where(binding => material.Supports(binding.ParameterName, MaterialParameterKind.Texture))
                .ToArray();
            if (replacements.Length == 0) continue;
            var textures = new Dictionary<string, MaterialTextureBinding>(material.Textures, StringComparer.OrdinalIgnoreCase);
            foreach (var binding in replacements) textures[binding.ParameterName] = binding;
            var scalars = material.Scalars;
            if (material.Supports(EmissiveScalar, MaterialParameterKind.Scalar))
            {
                // LE2 ApplyScarParameters only swaps maps: the stock male and female
                // Shepard eye MICs supply 1.5. LE3 explicitly sets 1.5 at runtime.
                scalars = new Dictionary<string, float>(scalars, StringComparer.OrdinalIgnoreCase)
                {
                    [EmissiveScalar] = game == MorphFaceGame.LE2 ? authoredEyeEmissive ?? 1.5f : 1.5f
                };
            }
            result[material.Key] = material with { Textures = textures, Scalars = scalars };
        }
        return new(result);
    }
}
