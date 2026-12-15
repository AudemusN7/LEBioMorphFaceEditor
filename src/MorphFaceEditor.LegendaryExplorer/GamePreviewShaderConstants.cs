using System.Numerics;
using System.Runtime.InteropServices;
using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Unreal;
using LegendaryExplorerCore.Unreal.BinaryConverters;
using LegendaryExplorerCore.Unreal.BinaryConverters.Shaders;
using MorphFaceEditor.Core.Materials;

namespace MorphFaceEditor.LegendaryExplorer;

/// <summary>Binds cooked UE3 preview passes using the offsets serialized beside the shader bytecode.</summary>
internal sealed class GamePreviewShaderConstants(MEGame game, MaterialShaderMap map, Shader vertex, Shader pixel, bool unlit)
{
    public FMaterialPixelShaderParameters PixelMaterial { get; } = pixel switch
    {
        TBasePassPixelShader<FSHLightLightMapPolicy.PixelParametersType> lit => lit.MaterialParameters,
        TBasePassPixelShader<FNullPolicy> basic => basic.MaterialParameters,
        TDepthOnlyScreenDoorPixelShader depth => depth.MaterialParameters,
        TDepthOnlySolidPixelShader depth => depth.MaterialParameters,
        TShadowDepthPixelShader shadow => shadow.MaterialParameters,
        FSFXWorldNormalPixelShader normal => normal.MaterialParameters,
        TLightPixelShader<FDirectionalLightPolicy.PixelParametersType, FNullPolicy> direct => direct.MaterialParameters,
        _ => throw new NotSupportedException("Unsupported game preview pixel parameters")
    };

    public GameShaderResourceSlot? LightAttenuation { get; } =
        pixel is TLightPixelShader<FDirectionalLightPolicy.PixelParametersType, FNullPolicy> direct &&
        direct.LightAttenuationTexture.IsBound() && direct.bReceiveDynamicShadows.IsBound()
            ? new(direct.LightAttenuationTexture.BaseIndex, direct.LightAttenuationTexture.SamplerIndex)
            : null;

    public void Fill(Span<byte> vs, Span<byte> ps, in GameShaderView view,
        IReadOnlyDictionary<string, float> scalars, IReadOnlyDictionary<string, Vector4> vectors)
    {
        var values = new UniformExpressionRenderContext(
            new Dictionary<string, float>(scalars, StringComparer.OrdinalIgnoreCase),
            vectors.ToDictionary(p => p.Key, p => new LinearColor(p.Value.X, p.Value.Y, p.Value.Z, p.Value.W),
                StringComparer.OrdinalIgnoreCase),
            view.Time, view.Time,
            static (_, _) => new LinearColor(0, 0, 0, 0));

        switch (vertex)
        {
            case TBasePassVertexShader<FDirectionalLightPolicy.VertexParametersType, FNullPolicy> lit:
                BindVertex(vs, in view, lit.VertexFactoryParameters, lit.HeightFogParameters, lit.MaterialParameters, values);
                Write(vs, lit.LightMapVertexParams.LightDirection, new Vector4(view.KeyDirection, 1));
                break;
            case TBasePassVertexShader<FNullPolicy, FNullPolicy> basic:
                BindVertex(vs, in view, basic.VertexFactoryParameters, basic.HeightFogParameters, basic.MaterialParameters, values);
                break;
            case MaterialVertexShader depth:
                BindVertex(vs, in view, depth.VertexFactoryParameters, default, depth.MaterialParameters, values);
                break;
            case TShadowDepthVertexShader shadow:
                BindVertex(vs, in view, shadow.VertexFactoryParameters, default, shadow.MaterialParameters, values);
                Write(vs, shadow.ProjectionMatrix, Matrix4x4.CreateTranslation(view.Eye) * view.ViewProjection);
                Write(vs, shadow.InvMaxSubjectDepth, 1f);
                break;
            case TLightVertexShader<FDirectionalLightPolicy.VertexParametersType, FNullPolicy> direct:
                BindVertex(vs, in view, direct.VertexFactoryParameters, default, direct.MaterialParameters, values);
                Write(vs, direct.LightTypeVertexParams.LightDirection, new Vector4(view.KeyDirection, 1));
                break;
            default:
                throw new NotSupportedException("Unsupported game preview vertex parameters");
        }

        switch (pixel)
        {
            case TBasePassPixelShader<FSHLightLightMapPolicy.PixelParametersType> lit:
                BindPixelLighting(ps, in view, lit, usesRoomLighting: true);
                Write(ps, lit.PixelParams.LightColorAndFalloffExponent, new Vector4(view.KeyColor, 0));
                var incident = lit.PixelParams.WorldIncidentLighting;
                if (incident.IsBound() && !view.RoomLighting.IsEmpty)
                {
                    var bytes = MemoryMarshal.AsBytes(view.RoomLighting.Span);
                    bytes[..Math.Min(bytes.Length, incident.NumBytes)].CopyTo(ps[incident.BaseIndex..]);
                }
                break;
            case TBasePassPixelShader<FNullPolicy> basic:
                BindPixelLighting(ps, in view, basic, usesRoomLighting: false);
                break;
            case TLightPixelShader<FDirectionalLightPolicy.PixelParametersType, FNullPolicy> direct:
                Write(ps, direct.LightTypePixelParams.LightColor, new Vector4(view.KeyColor, 1));
                Write(ps, direct.bReceiveDynamicShadows, view.HasKeyAttenuation && LightAttenuation.HasValue ? 1 : 0);
                break;
        }

        var p = PixelMaterial;
        BindObject(ps, in view, p.CameraWorldPosition, p.ObjectWorldPositionAndRadius, p.ObjectOrientation);
        BindUniforms(ps, values, p.UniformPixelScalarShaderParameters, p.UniformPixelVectorShaderParameters,
            map.UniformPixelScalarExpressions, map.UniformPixelVectorExpressions);
        Write(ps, p.LocalToWorld, Matrix4x4.Identity);
        Write(ps, p.WorldToLocal, Matrix4x4.Identity);
        Write(ps, p.WorldToView, view.View);
        Write(ps, p.InvViewProjection, view.InverseViewProjection);
        Write(ps, p.ViewProjection, Matrix4x4.CreateTranslation(view.Eye) * view.ViewProjection);
        Write(ps, p.TwoSidedSign, 1f);
        Write(ps, p.InvGamma, 1f);
        Write(ps, p.SceneTextureParameters.ScreenPositionScaleBias, new Vector4(0.5f, -0.5f, 0.5f, 0.5f));
        // Stock BioEngine.ini [WrapLighting] defaults for each game.
        var wrap = game switch
        {
            MEGame.LE1 => new Vector4(0.35f, 0.20f, 0, 0),
            MEGame.LE2 => new Vector4(0.15f, 0.025f, 0, 0),
            _ => new Vector4(0.33f, 0.05f, 0, 0)
        };
        Write(ps, p.WrapLightingParameters, wrap);
    }

    private void BindVertex(Span<byte> buffer, in GameShaderView view,
        FVertexFactoryParameterRef factory, FHeightFogVertexShaderParameters fog,
        FMaterialVertexShaderParameters material, UniformExpressionRenderContext values)
    {
        if (factory.Parameters is not FLocalVertexFactoryShaderParameters local)
            throw new NotSupportedException("Game vertex shader requires a different vertex factory");

        // FLocalVertexFactory applies PreViewTranslation through LocalToWorld.
        Write(buffer, local.LocalToWorld, Matrix4x4.CreateTranslation(-view.Eye));
        Write(buffer, local.WorldToLocal, Matrix4x4.Identity);
        Write(buffer, local.LocalToWorldRotDeterminantFlip, 1f);
        Write(buffer, fog.FogExtinctionDistance, new Vector4(float.MaxValue));
        BindObject(buffer, in view, material.CameraWorldPosition, material.ObjectWorldPositionAndRadius, material.ObjectOrientation);
        BindUniforms(buffer, values, material.UniformVertexScalarShaderParameters, material.UniformVertexVectorShaderParameters,
            map.UniformVertexScalarExpressions, map.UniformVertexVectorExpressions);
    }

    private void BindPixelLighting<T>(Span<byte> buffer, in GameShaderView view,
        TBasePassPixelShader<T> shader, bool usesRoomLighting) where T : struct, IPixelParametersType
    {
        var ambient = unlit ? Vector3.One : view.AmbientColor;
        Write(buffer, shader.AmbientColorAndSkyFactor,
            new Vector4(usesRoomLighting ? Vector3.Zero : ambient, 0));
        Write(buffer, shader.CharacterMask, 1f);
        Write(buffer, shader.TranslucencyDepth, Vector4.One);
    }

    private static void BindObject(Span<byte> buffer, in GameShaderView view,
        FShaderParameter camera, FShaderParameter bounds, FShaderParameter orientation)
    {
        Write(buffer, camera, view.Eye);
        Write(buffer, bounds, view.ObjectBounds);
        Write(buffer, orientation, Vector3.UnitZ);
    }

    private static void BindUniforms(Span<byte> buffer, UniformExpressionRenderContext context,
        TUniformParameter<FShaderParameter>[] scalarBindings, TUniformParameter<FShaderParameter>[] vectorBindings,
        MaterialUniformExpression[] scalars, MaterialUniformExpression[] vectors)
    {
        foreach (var binding in scalarBindings)
        {
            if (!binding.Param.IsBound()) continue;
            var isPacked = binding.Param.NumBytes > sizeof(float);
            var first = isPacked ? checked(binding.Index * 4) : binding.Index;
            var lanes = isPacked ? 4 : 1;
            var packed = Vector4.Zero;
            for (var lane = 0; lane < lanes && first + lane < scalars.Length; lane++)
            {
                var value = default(LinearColor);
                scalars[first + lane].GetNumberValue(context, ref value);
                packed[lane] = value.R;
            }
            Write(buffer, binding.Param, packed);
        }

        foreach (var binding in vectorBindings)
        {
            if (!binding.Param.IsBound()) continue;
            var value = default(LinearColor);
            vectors[binding.Index].GetNumberValue(context, ref value);
            Write(buffer, binding.Param, value);
        }
    }

    private static void Write<T>(Span<byte> buffer, FShaderParameter parameter, T value) where T : unmanaged
    {
        if (!parameter.IsBound()) return;
        var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1));
        bytes[..Math.Min(bytes.Length, parameter.NumBytes)].CopyTo(buffer[parameter.BaseIndex..]);
    }
}
