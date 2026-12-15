using System.Numerics;
using System.Runtime.CompilerServices;
using LegendaryExplorerCore.GameFilesystem;
using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Shaders;
using LegendaryExplorerCore.Unreal;
using LegendaryExplorerCore.Unreal.BinaryConverters;
using LegendaryExplorerCore.Unreal.BinaryConverters.Shaders;
using LegendaryExplorerCore.Unreal.ObjectInfo;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Materials;

namespace MorphFaceEditor.LegendaryExplorer;

internal sealed partial class MorphFaceMaterialReader
{
    private const string LocalFactory = "FLocalVertexFactory";
    private const string DirectionalVertex = "TBasePassVertexShaderFSHLightLightMapPolicyFNoDensityPolicy";
    private const string DirectionalPixel = "TBasePassPixelShaderFSHLightLightMapPolicySkyLight";
    private const string BasicVertex = "TBasePassVertexShaderFNoLightMapPolicyFNoDensityPolicy";
    private const string SkyPixel = "TBasePassPixelShaderFNoLightMapPolicySkyLight";
    private const string BasicPixel = "TBasePassPixelShaderFNoLightMapPolicyNoSkyLight";
    private const string TranslucentDepthVertex = "TDepthOnlyVertexShader<0>";
    private const string TranslucentDepthPixel = "TDepthOnlyScreenDoorPixelShader";
    private const string DirectVertex = "TLightVertexShaderFDirectionalLightPolicyFNoStaticShadowingPolicy";
    private const string DirectPixel = "TLightPixelShaderFDirectionalLightPolicyFNoStaticShadowingPolicy";
    private const string NormalVertex = "FSFXWorldNormalVertexShader";
    private const string NormalPixel = "FSFXWorldNormalPixelShader";
    private const string ShadowVertex = "TShadowDepthVertexShader<ShadowDepth_OutputDepth>";
    private const string ShadowPixel = "TShadowDepthPixelShaderFALSEFALSE";
    private const string MaskedDepthPixel = "TDepthOnlySolidPixelShader";

    // Cache shader passes and texture sources. The active preview owns the decoded bindings.
    private readonly ConditionalWeakTable<CachedMaterialMetadata, CompiledPreviewSource> _compiledPreviews = new();
    private readonly ConditionalWeakTable<ExportEntry, ShaderCache> _compiledLocalCaches = new();
    private static readonly MaterialParameterDefinition CookedTextureDefinition =
        new("", "", "", MaterialParameterKind.Texture, HeadMaterialFamily.Unknown);

    private sealed record CompiledPreviewSource(CompiledHeadMaterial? Material, string? Failure,
        IReadOnlyDictionary<CompiledHeadShaderPass, List<CompiledTextureSource>>? TextureSources = null);
    private sealed record CompiledTextureSource(GameShaderTextureBinding Binding, AssetIdentity? Texture = null,
        CubeMetadata? Cube = null);
    private readonly record struct ResolvedShaderTexture(AssetIdentity? Asset, string? UnboundAsset = null,
        string? OptionalAssetSource = null);

    private (CompiledHeadMaterial? Material, string? Failure) MaterializeCompiledPreview(CachedMaterialMetadata metadata)
    {
        var source = _compiledPreviews.GetValue(metadata, ReadCompiledPreview);
        if (source.Material is not { } material) return (null, source.Failure);
        // Each pass owns its slots, but reading the same texture or assembling the same cube once is enough.
        var textures = new Dictionary<AssetIdentity, DecodedTextureAsset>();
        Dictionary<CubeMetadata, DecodedTextureCubeAsset>? cubes = null;
        try
        {
            return (material with
            {
                Color = MaterializePass(material.Color)!,
                TranslucentDepth = MaterializePass(material.TranslucentDepth),
                DirectionalLight = MaterializePass(material.DirectionalLight),
                WorldNormal = MaterializePass(material.WorldNormal),
                ShadowDepth = MaterializePass(material.ShadowDepth)
            }, null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return (null, exception.Message);
        }

        CompiledHeadShaderPass? MaterializePass(CompiledHeadShaderPass? pass) => pass is null ? null : pass with
        {
            Textures = source.TextureSources![pass].Select(MaterializeBinding).ToArray()
        };

        GameShaderTextureBinding MaterializeBinding(CompiledTextureSource binding)
        {
            if (binding.Texture is { } texture)
            {
                if (!textures.TryGetValue(texture, out var decoded))
                {
                    decoded = DecodeTexture(texture, CookedTextureDefinition);
                    decoded = decoded with { ColorSpace = decoded.AuthoredColorSpace ?? decoded.ColorSpace };
                    textures.Add(texture, decoded);
                }
                return binding.Binding with { Texture = decoded };
            }
            if (binding.Cube is { } cube)
            {
                cubes ??= [];
                if (!cubes.TryGetValue(cube, out var decoded))
                    cubes[cube] = decoded = MaterializeCube(cube);
                return binding.Binding with { Cube = decoded };
            }
            return binding.Binding;
        }
    }

    private CompiledPreviewSource ReadCompiledPreview(CachedMaterialMetadata metadata)
    {
        try
        {
            var source = ResolveMaterialSource(metadata.Material.Source);
            if (!source.Game.IsLEGame())
                return new(null, "Native preview requires a Legendary Edition shader cache");
            var (owner, master) = FindCompiledShaderOwner(source);
            MaterialResource resource;
            MaterialShaderMap map;
            ExportEntry? localCache;
            using (new ReadTimingScope(this, ReadStage.ShaderLookup))
            {
                StaticParameterSet parameters;
                if (owner.ClassName == "Material")
                {
                    resource = ObjectBinary.From<Material>(owner).SM3MaterialResource;
                    parameters = (StaticParameterSet)resource.ID;
                }
                else
                {
                    var instance = ObjectBinary.From<MaterialInstance>(owner);
                    resource = instance.SM3StaticPermutationResource;
                    parameters = instance.SM3StaticParameterSet;
                }
                map = ReadShaderMap(owner, parameters, out localCache);
            }
            var factory = map.MeshShaderMaps.FirstOrDefault(meshMap => meshMap.VertexFactoryType.Name == LocalFactory);
            if (factory is null)
                return new(null, "No FLocalVertexFactory shader map");

            var properties = master.GetProperties(packageCache: packageCache);
            var unlit = properties.GetProp<EnumProperty>("LightingModel")?.Value.Name == "MLM_Unlit";
            var blend = properties.GetProp<EnumProperty>("BlendMode")?.Value.Name switch
            {
                null or "BLEND_Opaque" => HeadMaterialBlendMode.Opaque,
                "BLEND_Masked" => HeadMaterialBlendMode.Masked,
                "BLEND_Translucent" => HeadMaterialBlendMode.Translucent,
                "BLEND_Additive" => HeadMaterialBlendMode.Additive,
                var mode => throw new NotSupportedException($"Unsupported game blend mode: {mode}")
            };

            var names = !unlit && factory.Shaders.ContainsKey(DirectionalVertex) && factory.Shaders.ContainsKey(DirectionalPixel)
                ? (DirectionalVertex, DirectionalPixel)
                : (BasicVertex, unlit || !factory.Shaders.ContainsKey(SkyPixel) ? BasicPixel : SkyPixel);
            if (!factory.Shaders.TryGetValue(names.Item1, out var vsRef) ||
                !factory.Shaders.TryGetValue(names.Item2, out var psRef))
                return new(null, $"No compatible base pass ({names.Item1}, {names.Item2})");

            var shaderIds = new List<Guid> { vsRef.Id, psRef.Id };
            var directVs = !unlit && factory.Shaders.TryGetValue(DirectVertex, out var lightVs) ? lightVs : null;
            var directPs = !unlit && factory.Shaders.TryGetValue(DirectPixel, out var lightPs) ? lightPs : null;
            if (directVs is not null && directPs is not null)
            {
                shaderIds.Add(directVs.Id);
                shaderIds.Add(directPs.Id);
            }
            var canWriteNormals = blend is HeadMaterialBlendMode.Opaque or HeadMaterialBlendMode.Masked;
            var normalVs = canWriteNormals && factory.Shaders.TryGetValue(NormalVertex, out var worldVs) ? worldVs : null;
            var normalPs = canWriteNormals && factory.Shaders.TryGetValue(NormalPixel, out var worldPs) ? worldPs : null;
            if (normalVs is not null && normalPs is not null)
            {
                shaderIds.Add(normalVs.Id);
                shaderIds.Add(normalPs.Id);
            }
            var wantsDepth = blend == HeadMaterialBlendMode.Translucent &&
                properties.GetProp<BoolProperty>("bUseLitTranslucencyDepthPass")?.Value == true;
            ShaderReference? depthVs = null, depthPs = null;
            if (wantsDepth)
            {
                factory.Shaders.TryGetValue(TranslucentDepthVertex, out depthVs);
                factory.Shaders.TryGetValue(TranslucentDepthPixel, out depthPs);
            }
            if (depthVs is not null && depthPs is not null)
            {
                shaderIds.Add(depthVs.Id);
                shaderIds.Add(depthPs.Id);
            }
            var castsMaskedShadow = blend == HeadMaterialBlendMode.Masked ||
                (blend == HeadMaterialBlendMode.Translucent &&
                 properties.GetProp<BoolProperty>("bCastLitTranslucencyShadowAsMasked")?.Value == true);
            ShaderReference? shadowVs = null, shadowPs = null;
            if (castsMaskedShadow && (!factory.Shaders.TryGetValue(ShadowVertex, out shadowVs) ||
                                      !factory.Shaders.TryGetValue(ShadowPixel, out shadowPs)) &&
                blend == HeadMaterialBlendMode.Masked)
            {
                factory.Shaders.TryGetValue(TranslucentDepthVertex, out shadowVs);
                factory.Shaders.TryGetValue(MaskedDepthPixel, out shadowPs);
            }
            if (shadowVs is not null && shadowPs is not null)
            {
                shaderIds.Add(shadowVs.Id);
                shaderIds.Add(shadowPs.Id);
            }

            Shader[] shaders;
            if (localCache is not null)
            {
                var cache = _compiledLocalCaches.GetValue(localCache, entry => ObjectBinary.From<ShaderCache>(entry));
                shaders = shaderIds.Select(id => cache.Shaders.TryGetValue(id, out var shader) ? shader : null)
                    .OfType<Shader>().ToArray();
            }
            else
            {
                PreviewShaderIndexWarmup.Join(owner.Game);
                shaders = RefShaderCacheReader.GetShaders(owner.Game, shaderIds, out _, out _) ?? [];
            }

            var vs = shaders.FirstOrDefault(shader => shader?.Guid == vsRef.Id);
            var ps = shaders.FirstOrDefault(shader => shader?.Guid == psRef.Id);
            if (vs is null || ps is null)
                return new(null, "Compiled shader bytecode unavailable");

            // The passes share one texture table. Its entry indices are local to the shader owner's package.
            var resolvedTextures = new Dictionary<int, ResolvedShaderTexture>();
            var resolvedCubes = new Dictionary<ExportEntry, CubeMetadata>(ReferenceEqualityComparer.Instance);
            var textureSources = new Dictionary<CompiledHeadShaderPass, List<CompiledTextureSource>>(ReferenceEqualityComparer.Instance);
            var color = MakePass(vs, ps);
            var depth = depthVs is not null && depthPs is not null &&
                shaders.FirstOrDefault(shader => shader?.Guid == depthVs.Id) is TDepthOnlyVertexShader depthVertex &&
                shaders.FirstOrDefault(shader => shader?.Guid == depthPs.Id) is TDepthOnlyScreenDoorPixelShader depthPixel
                ? MakePass(depthVertex, depthPixel)
                : null;
            var directional = directVs is not null && directPs is not null &&
                shaders.FirstOrDefault(shader => shader?.Guid == directVs.Id) is TLightVertexShader<FDirectionalLightPolicy.VertexParametersType, FNullPolicy> directVertex &&
                shaders.FirstOrDefault(shader => shader?.Guid == directPs.Id) is TLightPixelShader<FDirectionalLightPolicy.PixelParametersType, FNullPolicy> directPixel
                ? MakePass(directVertex, directPixel)
                : null;
            var normal = normalVs is not null && normalPs is not null &&
                shaders.FirstOrDefault(shader => shader?.Guid == normalVs.Id) is FSFXWorldNormalVertexShader normalVertex &&
                shaders.FirstOrDefault(shader => shader?.Guid == normalPs.Id) is FSFXWorldNormalPixelShader normalPixel
                ? MakePass(normalVertex, normalPixel)
                : null;
            var shadowVertex = shadowVs is null ? null : shaders.FirstOrDefault(shader => shader.Guid == shadowVs.Id);
            var shadowPixel = shadowPs is null ? null : shaders.FirstOrDefault(shader => shader.Guid == shadowPs.Id);
            var shadow = (shadowVertex, shadowPixel) switch
            {
                (TShadowDepthVertexShader sv, TShadowDepthPixelShader sp) => MakePass(sv, sp),
                (TDepthOnlyVertexShader mv, TDepthOnlySolidPixelShader mp) => MakePass(mv, mp),
                _ => null
            };
            var isAnimated = map.UniformVertexScalarExpressions.Concat(map.UniformVertexVectorExpressions)
                .Concat(map.UniformPixelScalarExpressions).Concat(map.UniformPixelVectorExpressions)
                .Any(expression => !expression.IsNotFrameDependent);
            return new(new(color, blend, properties.GetProp<BoolProperty>("TwoSided")?.Value == true, depth, directional, normal, shadow, isAnimated),
                null, textureSources);

            CompiledHeadShaderPass MakePass(Shader vertex, Shader pixel)
            {
                var constants = new GamePreviewShaderConstants(owner.Game, map, vertex, pixel, unlit);
                var pass = new CompiledHeadShaderPass(vertex.Guid, vertex.ShaderByteCode, pixel.Guid, pixel.ShaderByteCode, [], constants.Fill,
                    constants.LightAttenuation);
                textureSources.Add(pass,
                    ReadCompiledTextureSources(owner, resource.UniformExpressionTextures, map, constants.PixelMaterial,
                        metadata, resolvedTextures, resolvedCubes));
                return pass;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new(null, exception.Message);
        }
    }

    private (ExportEntry Owner, ExportEntry Master) FindCompiledShaderOwner(ExportEntry material)
    {
        ExportEntry? permutation = null;
        var visited = new HashSet<ExportEntry>();
        while (visited.Add(material))
        {
            if (material.ClassName == "Material")
                return (permutation ?? material, material);

            var props = material.GetProperties(packageCache: packageCache);
            if (permutation is null && props.GetProp<BoolProperty>("bHasStaticPermutationResource")?.Value == true)
                permutation = material;
            var parentField = material.IsA("RvrEffectsMaterialUser") ? "m_pBaseMaterial" : "Parent";
            material = ResolveOptional(props.GetProp<ObjectProperty>(parentField)?.ResolveToEntry(material.FileRef),
                $"native shader parent for '{material.InstancedFullPath}'")
                ?? throw new InvalidDataException("No terminal game material");
        }

        throw new InvalidDataException("Cyclic material parent chain");
    }

    private List<CompiledTextureSource> ReadCompiledTextureSources(
        ExportEntry owner, int[] textureTable, MaterialShaderMap map, FMaterialPixelShaderParameters pixel,
        CachedMaterialMetadata material, Dictionary<int, ResolvedShaderTexture> resolvedTextures,
        Dictionary<ExportEntry, CubeMetadata> resolvedCubes)
    {
        if (pixel.SceneTextureParameters.SceneColorTexture.IsBound() ||
            pixel.SceneTextureParameters.SceneDepthTexture.IsBound())
            throw new NotSupportedException("Game shader samples scene colour or scene depth");

        var bindings = new List<CompiledTextureSource>();
        foreach (var binding in pixel.UniformPixel2DShaderResourceParameters)
        {
            if (!binding.Param.IsBound()) continue;
            var expression = map.Uniform2DTextureExpressions[binding.Index];
            var name = (expression as MaterialUniformExpressionTextureParameter)?.ParameterName.Instanced;
            var entry = GetTextureEntry(expression);
            if (!resolvedTextures.TryGetValue(entry.UIndex, out var texture))
                resolvedTextures[entry.UIndex] = texture = ResolveCompiledTexture(owner.Game, entry);

            bindings.Add(new(new(binding.Param.BaseIndex, binding.Param.SamplerIndex, name, null, null,
                texture.UnboundAsset, texture.OptionalAssetSource, texture.Asset is null ? null : binding.Index),
                Texture: texture.Asset));
        }

        foreach (var binding in pixel.UniformPixelCubeShaderResourceParameters)
        {
            if (!binding.Param.IsBound()) continue;
            var expression = map.UniformCubeTextureExpressions[binding.Index];
            var name = (expression as MaterialUniformExpressionTextureParameter)?.ParameterName.Instanced;
            var texture = name is not null && material.Cubes.TryGetValue(name, out var cube)
                ? ResolveTexture(cube)
                : referenceResolver.Require(GetTextureEntry(expression), "game shader cube");
            if (!resolvedCubes.TryGetValue(texture, out var metadata))
            {
                metadata = ReadCubeMetadata(texture, material.Dependencies);
                resolvedCubes.Add(texture, metadata);
            }
            bindings.Add(new(new(binding.Param.BaseIndex, binding.Param.SamplerIndex, name, null, null), Cube: metadata));
        }
        return bindings;

        IEntry GetTextureEntry(MaterialUniformExpressionTexture expression)
        {
            if ((uint)expression.TextureIndex >= (uint)textureTable.Length)
                throw new InvalidDataException($"Missing game shader texture index {expression.TextureIndex}");
            return owner.FileRef.GetEntry(textureTable[expression.TextureIndex])
                ?? throw new InvalidDataException($"Unresolved game shader texture index {expression.TextureIndex}");
        }
    }

    private ResolvedShaderTexture ResolveCompiledTexture(MEGame game, IEntry entry)
    {
        if (entry is not ImportEntry || !PccPackageWorkflow.IsHarmlessNativeImport(game, entry.ClassName, entry.InstancedFullPath))
            return new(MorphFacePackageReader.ToIdentity(referenceResolver.Require(entry, "game shader texture"))!);

        if (referenceResolver.Resolve(entry) is { } resolved)
            return new(MorphFacePackageReader.ToIdentity(resolved)!);

        // The Community Patch supplies this exact missing vanilla import at runtime.
        // Read its pixels for preview only, bypassing neither PCC dependency nor donor policy.
        if (MELoadedFiles.GetFilesLoadedInGame(game, forceUseCached: true).TryGetValue("Startup_MOD_LE2PATCH_INT.pcc", out var patch) &&
            InstalledGameAssetResolver.TryExact(packageCache, patch, entry.InstancedFullPath, entry.ClassName) is { } patched)
            return new(MorphFacePackageReader.ToIdentity(patched)!, OptionalAssetSource: Path.GetFileName(patch));

        return new(null, UnboundAsset: entry.InstancedFullPath);
    }

    private static TextureColorSpace ReadAuthoredColorSpace(ExportEntry texture) =>
        texture.GetProperty<BoolProperty>("SRGB")?.Value == false ? TextureColorSpace.Linear : TextureColorSpace.Srgb;

    // Short01 has no named maps. The two reviewed LE1/LE2 compilations store all four
    // samplers in order on the master, even when the installed shader cache is unreadable.
    internal static IReadOnlyList<GameShaderTextureBinding> ReadShortHairExportTextures(AssetIdentity source, out bool complete)
    {
        complete = false;
        using var cache = new PackageCache();
        var reader = new MorphFaceMaterialReader(cache, new GamePackageReferenceResolver(cache));
        var (owner, _) = reader.FindCompiledShaderOwner(reader.ResolveMaterialSource(source));
        if (StockMaterialMetadata.Find(owner)?.Master is not "HMM_HIR_PROShort01_MAT_1a") return [];
        var table = ObjectBinary.From<Material>(owner).SM3MaterialResource.UniformExpressionTextures;
        if (table.Length != 4) return [];

        var bindings = new List<GameShaderTextureBinding>(table.Length);
        for (var slot = 0; slot < table.Length; slot++)
        {
            try
            {
                if (owner.FileRef.GetEntry(table[slot]) is not { ClassName: "Texture2D" } entry ||
                    reader.ResolveCompiledTexture(owner.Game, entry).Asset is not { } asset) continue;
                var decoded = reader.DecodeTexture(asset, CookedTextureDefinition);
                bindings.Add(new(slot, slot, null,
                    decoded with { ColorSpace = decoded.AuthoredColorSpace ?? decoded.ColorSpace }, null, ExpressionIndex: slot));
            }
            catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
            {
                // LEC can throw a plain Exception for a bad compressed mip. Keep the other samplers.
                System.Diagnostics.Trace.TraceWarning("Short01 texture {0} unavailable: {1}", slot, e.Message);
            }
        }
        complete = bindings.Count == table.Length;
        return bindings;
    }
}
