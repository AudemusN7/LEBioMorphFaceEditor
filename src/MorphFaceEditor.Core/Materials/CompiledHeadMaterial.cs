using System.Numerics;

namespace MorphFaceEditor.Core.Materials;

public readonly record struct GameShaderView(
    Matrix4x4 View,
    Matrix4x4 ViewProjection,
    Matrix4x4 InverseViewProjection,
    Vector3 Eye,
    Vector4 ObjectBounds,
    Vector3 KeyDirection,
    Vector3 KeyColor,
    Vector3 AmbientColor,
    float Time)
{
    public ReadOnlyMemory<Vector4> RoomLighting { get; init; }
    public bool HasKeyAttenuation { get; init; }
}

public delegate void FillGameShaderConstants(
    Span<byte> vertex,
    Span<byte> pixel,
    in GameShaderView view,
    IReadOnlyDictionary<string, float> scalars,
    IReadOnlyDictionary<string, Vector4> vectors);

public sealed record GameShaderTextureBinding(
    int ResourceSlot, int SamplerSlot, string? ParameterName,
    DecodedTextureAsset? Texture, DecodedTextureCubeAsset? Cube,
    string? UnboundAsset = null, string? OptionalAssetSource = null, int? ExpressionIndex = null);

/// <summary>Detached cooked shader data. Evaluating it never reads a package or changes authored values.</summary>
public sealed record CompiledHeadShaderPass(
    Guid VertexId, byte[] VertexBytecode,
    Guid PixelId, byte[] PixelBytecode,
    IReadOnlyList<GameShaderTextureBinding> Textures,
    FillGameShaderConstants FillConstants,
    GameShaderResourceSlot? LightAttenuation = null);

public readonly record struct GameShaderResourceSlot(int Resource, int Sampler);

public sealed record CompiledHeadMaterial(
    CompiledHeadShaderPass Color, HeadMaterialBlendMode BlendMode, bool TwoSided,
    CompiledHeadShaderPass? TranslucentDepth,
    CompiledHeadShaderPass? DirectionalLight = null,
    CompiledHeadShaderPass? WorldNormal = null,
    CompiledHeadShaderPass? ShadowDepth = null,
    bool IsAnimated = false)
{
    public IEnumerable<CompiledHeadShaderPass> Passes()
    {
        yield return Color;
        if (TranslucentDepth is not null) yield return TranslucentDepth;
        if (DirectionalLight is not null) yield return DirectionalLight;
        if (WorldNormal is not null) yield return WorldNormal;
        if (ShadowDepth is not null) yield return ShadowDepth;
    }
}
