using MorphFaceEditor.Core.Materials;
using SharpDX;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using N = System.Numerics;

namespace MorphFaceEditor.Rendering;

public sealed partial class HeadPreviewRenderer
{
    private GameShaderDrawContext? _gameShaders;
    private NativeFrame? _gameShaderFrame;
    private PixelShader? _keyAttenuationShader;
    private PixelShader? _aoMeshNormalShader;
    private BlendState? _nativeAmbientSubtract;
    private BlendState? _nativeTranslucentAmbientSubtract;
    private BlendState? _nativeTranslucentLight;

    private static readonly N.Matrix4x4 GameToViewport = new(
        0, 0, 1, 0,
        1, 0, 0, 0,
        0, 1, 0, 0,
        0, 0, 0, 1);

    private static N.Vector3 ToGame(N.Vector3 value) => new(value.Z, value.X, value.Y);

    private static readonly ReadOnlyMemory<N.Vector4> UnitGameAmbient = PackGameRoomLighting(
        new HeadPreviewEnvironment(new N.Vector3(2 * MathF.Sqrt(MathF.PI)), default, default, default, default,
            default, default, default, default), N.Matrix4x4.Identity);

    private void BeginGameShaderFrame(HeadOrbitCamera camera, Matrix view, Matrix projection,
        HeadPreviewLightingRig lighting, HeadPreviewEnvironment environment, HeadPreviewOptions options, float time)
    {
        _gameShaderFrame = null;
        if (options.RenderMode == HeadPreviewRenderMode.Diagnostic)
            return;

        var gameView = GameToViewport * ToNumerics(view);
        var viewProjection = gameView * ToNumerics(projection);
        N.Matrix4x4.Invert(viewProjection, out var inverse);
        var unlit = options.RenderMode == HeadPreviewRenderMode.Unlit;
        var key = Light(lighting.Key);
        var constants = new GameShaderView(gameView, viewProjection, inverse, ToGame(camera.Position),
            default, key.Direction, key.Color, unlit ? N.Vector3.One : lighting.AmbientColor * lighting.AmbientIntensity, time)
        {
            RoomLighting = unlit ? UnitGameAmbient : PackGameRoomLighting(environment,
                options.Environment is null ? ToNumerics(view) : N.Matrix4x4.Identity)
        };
        _gameShaderFrame = new(constants, ToNumerics(projection), unlit ? [] : [key, Light(lighting.Fill), Light(lighting.Rim)]);

        NativeLight Light(HeadPreviewDirectionalLight light) => new(
            ToGame(camera.TransformCameraDirectionToWorld(light.Direction)),
            unlit ? N.Vector3.Zero : light.Color * light.Intensity);
    }

    private bool HasGameShader(HeadPreviewMaterial material) =>
        _gameShaderFrame is not null && material.CompiledPreview is not null;

    private HeadMaterialBlendMode PreviewBlend(HeadPreviewMaterial material) =>
        HasGameShader(material) ? material.CompiledPreview!.BlendMode : material.BlendMode;

    private bool TryDrawGameMaterial(MeshBuffers mesh, HeadPreviewSection section, HeadPreviewMaterial material,
        bool wireframe, HairFacePass facePass, bool depthOnly = false)
    {
        var frame = _gameShaderFrame;
        if (frame is null) return false;

        var slot = (mesh, section.MaterialSlot);
        if (frame.Draws.TryGetValue(slot, out var previous) && previous.FallbackReason is not null)
            return false;

        if (material.CompiledPreview is not { } native)
        {
            frame.Draws[slot] = new(mesh.Name, section.MaterialSlot, material.Name, null, null,
                material.CompiledPreviewFailure ?? "No compiled material available") { MaterialKey = material.Key };
            return false;
        }
        var pass = depthOnly ? native.TranslucentDepth : native.Color;
        if (pass is null) return false;

        try
        {
            _gameShaders ??= new GameShaderDrawContext(_device, _context);
            var vertices = _gameShaders.GetGeometry(mesh, () =>
                mesh.CpuMesh.Vertices.Select(vertex => ToGameVertex(vertex, mesh.ApplySkinning)).ToArray());
            var bounds = vertices.Bounds;
            var nativeView = frame.View with { ObjectBounds = new N.Vector4(bounds.Center, bounds.Radius) };
            if (frame.Lights.Length > 0 && _gameShaders.PrepareOptionalPass(native.DirectionalLight) is not null)
                nativeView = nativeView with { KeyColor = N.Vector3.Zero };
            var blend = native.BlendMode;
            _context.OutputMerger.SetBlendState(depthOnly ? _depthOnlyBlendState : _gameShaders.ColorBlend(blend switch
            {
                HeadMaterialBlendMode.Translucent => _translucentBlendState,
                HeadMaterialBlendMode.Additive => _additiveBlendState,
                _ => _opaqueBlendState
            }));
            _context.OutputMerger.SetDepthStencilState(!depthOnly && (blend is HeadMaterialBlendMode.Translucent or HeadMaterialBlendMode.Additive)
                ? _depthReadState : _depthState);
            _context.Rasterizer.State = SelectRasterizer(wireframe,
                native.TwoSided ? facePass : HairFacePass.FrontFaces);
            _context.InputAssembler.SetIndexBuffer(mesh.IndexBuffer, Format.R32_UInt, 0);
            _gameShaders.Draw(pass, material, vertices, nativeView, frame.Projection, _textureCache, _materialSampler,
                section.IndexCount, section.BaseIndex);
            if (!depthOnly)
            {
                var unbound = pass.Textures.Where(binding => binding.UnboundAsset is not null &&
                    (binding.ParameterName is null || !material.Textures.ContainsKey(binding.ParameterName)))
                    .Select(binding => binding.UnboundAsset);
                var note = string.Join(", ", unbound);
                var source = string.Join(", ", pass.Textures.Select(binding => binding.OptionalAssetSource).OfType<string>().Distinct());
                frame.Draws[slot] = new(mesh.Name, section.MaterialSlot, material.Name, pass.VertexId, pass.PixelId, null)
                {
                    MaterialKey = material.Key,
                    UnboundTextures = note.Length == 0 ? null : note,
                    OptionalTextureSource = source.Length == 0 ? null : source
                };
                if (blend is HeadMaterialBlendMode.Translucent or HeadMaterialBlendMode.Additive)
                    DrawGameLights(mesh, section, material, native, vertices, nativeView, frame, translucent: true);
                if (blend == HeadMaterialBlendMode.Translucent && frame.AmbientOcclusion)
                {
                    // Composite ambient with the same opacity as the colour pass, so
                    // AO affects the visible layers in the same proportions.
                    _nativeTranslucentAmbientSubtract ??=
                        CreateNativeAccumulation(BlendOperation.ReverseSubtract, BlendOption.SourceAlpha);
                    _context.OutputMerger.SetTargets(_targets.Depth.DepthView, _targets.AmbientDiffuse.Target);
                    try
                    {
                        _context.OutputMerger.SetBlendState(_gameShaders.ColorBlend(_translucentBlendState));
                        _gameShaders.Draw(pass, material, vertices, nativeView, frame.Projection, _textureCache, _materialSampler,
                            section.IndexCount, section.BaseIndex);
                        _context.OutputMerger.SetBlendState(_nativeTranslucentAmbientSubtract);
                        _gameShaders.Draw(pass, material, vertices, nativeView with { AmbientColor = N.Vector3.Zero, RoomLighting = default },
                            frame.Projection, _textureCache, _materialSampler, section.IndexCount, section.BaseIndex);
                        frame.LightingDrawCalls += 2;
                    }
                    finally
                    {
                        _context.OutputMerger.SetTargets(_targets.Depth.DepthView,
                            _targets.Color.Target, _targets.Normal.Target, _targets.AmbientDiffuse.Target);
                    }
                }
            }
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (!depthOnly)
                frame.Draws[slot] = new(mesh.Name, section.MaterialSlot, material.Name, null, null, exception.Message)
                    { MaterialKey = material.Key };
            return false;
        }
        finally
        {
            // Restore the viewport geometry bindings.
            _context.InputAssembler.InputLayout = _inputLayout;
            _context.VertexShader.Set(_vertexShader);
            _context.VertexShader.SetConstantBuffer(0, _sceneBuffer);
            _context.VertexShader.SetConstantBuffer(2, _skinningBuffer);
            _context.VertexShader.SetConstantBuffer(3, _meshBuffer);
            _context.PixelShader.Set(_pixelShader);
            _context.PixelShader.SetConstantBuffer(0, _sceneBuffer);
            _context.PixelShader.SetConstantBuffer(1, _viewportBuffer);
            _context.PixelShader.SetConstantBuffer(5, _shadowBuffer);
            _context.PixelShader.SetSampler(0, _materialSampler);
        }
    }

    private bool DrawGameShadow(MeshBuffers mesh, HeadPreviewSection section, HeadPreviewMaterial material,
        Matrix view, Matrix projection)
    {
        if (_gameShaderFrame is not { } frame || material.CompiledPreview is not { } native)
            return false;
        var pass = native.ShadowDepth ?? (native.BlendMode is HeadMaterialBlendMode.Opaque or HeadMaterialBlendMode.Masked
            ? native.Color : native.TranslucentDepth);
        if (pass is null) return false;
        try
        {
            _gameShaders ??= new GameShaderDrawContext(_device, _context);
            var geometry = _gameShaders.GetGeometry(mesh, () =>
                mesh.CpuMesh.Vertices.Select(vertex => ToGameVertex(vertex, mesh.ApplySkinning)).ToArray());
            var gameView = GameToViewport * ToNumerics(view);
            var gameProjection = ToNumerics(projection);
            var viewProjection = gameView * gameProjection;
            N.Matrix4x4.Invert(viewProjection, out var inverse);
            N.Matrix4x4.Invert(gameView, out var inverseView);
            var lightView = frame.View with
            {
                View = gameView, ViewProjection = viewProjection, InverseViewProjection = inverse,
                Eye = inverseView.Translation,
                ObjectBounds = new N.Vector4(geometry.Bounds.Center, geometry.Bounds.Radius)
            };
            _context.OutputMerger.SetBlendState(_depthOnlyBlendState);
            _context.OutputMerger.SetDepthStencilState(_depthState);
            _context.Rasterizer.State = SelectRasterizer(false,
                native.TwoSided ? HairFacePass.TwoSided : HairFacePass.FrontFaces);
            _context.InputAssembler.SetIndexBuffer(mesh.IndexBuffer, Format.R32_UInt, 0);
            _gameShaders.Draw(pass, material, geometry, lightView, gameProjection, _textureCache, _materialSampler,
                section.IndexCount, section.BaseIndex);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    private void DrawNativeOpaqueLighting(
        (MeshBuffers Mesh, HeadPreviewSection Section, HeadPreviewMaterial Material)[] draws,
        HeadPreviewOptions options, bool shadows, bool ambientOcclusion)
    {
        var frame = _gameShaderFrame;
        if (frame is null || _gameShaders is null) return;
        var visible = draws.Where(draw => !IsTranslucent(draw.Material, options.RenderMode) &&
            frame.Draws.TryGetValue((draw.Mesh, draw.Section.MaterialSlot), out var result) && result.PixelShader.HasValue).ToArray();
        if (visible.Length == 0) return;

        if (shadows && visible.Any(draw => draw.Material.CompiledPreview!.DirectionalLight?.LightAttenuation is not null))
        {
            if (_keyAttenuationShader is null)
            {
                using var bytecode = LoadShader("PSKeyAttenuation", "ps_5_0");
                _keyAttenuationShader = new PixelShader(_device, bytecode);
            }
            var target = _targets.KeyAttenuationTarget(_device);
            _context.OutputMerger.SetTargets((DepthStencilView?)null, target.Target);
            _context.ClearRenderTargetView(target.Target, new Color4(1, 1, 1, 1));
            BindGeometryPipeline(options);
            _context.OutputMerger.SetBlendState(_opaqueBlendState);
            _context.PixelShader.Set(_keyAttenuationShader);
            _context.PixelShader.SetConstantBuffer(4, _postProcessBuffer);
            _context.PixelShader.SetShaderResources(11,
                _sampleDescription.Count > 1 ? _targets.Depth.ShaderView : null,
                _sampleDescription.Count > 1 ? null : _targets.Depth.ShaderView);
            _context.PixelShader.SetShaderResource(17, _shadowMap.ShaderView);
            foreach (var draw in visible)
            {
                var material = draw.Material.CompiledPreview!;
                if (material.DirectionalLight?.LightAttenuation is null) continue;
                _context.Rasterizer.State = SelectRasterizer(options.Wireframe,
                    material.TwoSided ? HairFacePass.TwoSided : HairFacePass.FrontFaces);
                BindMeshGeometry(draw.Mesh);
                _context.DrawIndexed(draw.Section.IndexCount, draw.Section.BaseIndex, 0);
                frame.LightingDrawCalls++;
            }
            _context.PixelShader.SetShaderResources(11, new ShaderResourceView?[2]);
            _context.PixelShader.SetShaderResource(17, null);
            _context.OutputMerger.SetTargets((DepthStencilView?)null, (RenderTargetView?)null);
            if (target != _targets.KeyAttenuation)
                _context.ResolveSubresource(target.Texture, 0, _targets.KeyAttenuation.Texture, 0, Format.R16G16B16A16_Float);
            frame.KeyAttenuation = _targets.KeyAttenuation.ShaderView;
        }

        if (ambientOcclusion)
        {
            _context.ClearRenderTargetView(_targets.GameNormal.Target, new Color4(0, 0, 0, 0));
            var missingNormals = visible.Where(draw =>
                _gameShaders.PrepareOptionalPass(draw.Material.CompiledPreview!.WorldNormal) is null).ToArray();
            if (missingNormals.Length > 0)
                DrawAoMeshNormals(missingNormals, options, frame);
        }
        BindGeometryPipeline(options);
        _context.OutputMerger.SetDepthStencilState(_depthReadState);
        foreach (var draw in visible)
        {
            var native = draw.Material.CompiledPreview!;
            if (!ambientOcclusion && native.DirectionalLight is null) continue;
            var vertices = _gameShaders.GetGeometry(draw.Mesh, () =>
                draw.Mesh.CpuMesh.Vertices.Select(vertex => ToGameVertex(vertex, draw.Mesh.ApplySkinning)).ToArray());
            var view = frame.View with { ObjectBounds = new N.Vector4(vertices.Bounds.Center, vertices.Bounds.Radius), KeyColor = N.Vector3.Zero };
            _context.Rasterizer.State = SelectRasterizer(options.Wireframe,
                native.TwoSided ? HairFacePass.TwoSided : HairFacePass.FrontFaces);
            _context.InputAssembler.SetIndexBuffer(draw.Mesh.IndexBuffer, Format.R32_UInt, 0);

            if (ambientOcclusion)
            {
                // Isolate native ambient diffuse by subtracting the material's
                // zero-light base pass. Emissive and fixed reflections cancel.
                _nativeAmbientSubtract ??= CreateNativeAccumulation(BlendOperation.ReverseSubtract, BlendOption.One);
                _context.OutputMerger.SetTargets(_targets.Depth.DepthView, _targets.AmbientDiffuse.Target);
                _context.OutputMerger.SetBlendState(_gameShaders.ColorBlend(_opaqueBlendState));
                DrawBase(view);
                _context.OutputMerger.SetBlendState(_nativeAmbientSubtract);
                DrawBase(view with { AmbientColor = N.Vector3.Zero, RoomLighting = default });
                frame.LightingDrawCalls += 2;
                if (_gameShaders.PrepareOptionalPass(native.WorldNormal) is { } normalPass)
                {
                    _context.OutputMerger.SetTargets(_targets.Depth.DepthView, _targets.GameNormal.Target);
                    _context.OutputMerger.SetBlendState(_opaqueBlendState);
                    _gameShaders.Draw(normalPass, draw.Material, vertices, view, frame.Projection, _textureCache, _materialSampler,
                        draw.Section.IndexCount, draw.Section.BaseIndex);
                    frame.LightingDrawCalls++;
                }
            }
            _context.OutputMerger.SetTargets(_targets.Depth.DepthView, _targets.Color.Target);
            DrawGameLights(draw.Mesh, draw.Section, draw.Material, native, vertices, view, frame, translucent: false);

            void DrawBase(GameShaderView lighting) => _gameShaders.Draw(native.Color, draw.Material, vertices, lighting,
                frame.Projection, _textureCache, _materialSampler, draw.Section.IndexCount, draw.Section.BaseIndex);
        }

        _context.OutputMerger.SetTargets(_targets.Depth.DepthView, _targets.Color.Target,
            _targets.Normal.Target, _targets.AmbientDiffuse.Target, _targets.OpaquePlane.Target);
        BindGeometryPipeline(options);
    }

    private void DrawAoMeshNormals(
        (MeshBuffers Mesh, HeadPreviewSection Section, HeadPreviewMaterial Material)[] draws,
        HeadPreviewOptions options, NativeFrame frame)
    {
        if (_aoMeshNormalShader is null)
        {
            using var bytecode = LoadShader("PSAoMeshNormal", "ps_5_0");
            _aoMeshNormalShader = new PixelShader(_device, bytecode);
        }

        // Only visible opaque samples may seed the AO horizon. In particular,
        // the viewport draw must respect the cooked material's masked cutouts.
        _context.OutputMerger.SetTargets((DepthStencilView?)null, _targets.GameNormal.Target);
        BindGeometryPipeline(options);
        _context.OutputMerger.SetBlendState(_opaqueBlendState);
        _context.PixelShader.Set(_aoMeshNormalShader);
        _context.PixelShader.SetConstantBuffer(4, _postProcessBuffer);
        _context.PixelShader.SetShaderResources(11,
            _sampleDescription.Count > 1 ? _targets.Depth.ShaderView : null,
            _sampleDescription.Count > 1 ? null : _targets.Depth.ShaderView);
        foreach (var draw in draws)
        {
            _context.Rasterizer.State = SelectRasterizer(options.Wireframe,
                draw.Material.CompiledPreview!.TwoSided ? HairFacePass.TwoSided : HairFacePass.FrontFaces);
            BindMeshGeometry(draw.Mesh);
            _context.DrawIndexed(draw.Section.IndexCount, draw.Section.BaseIndex, 0);
            frame.LightingDrawCalls++;
        }
        _context.PixelShader.SetShaderResources(11, new ShaderResourceView?[2]);
        _context.OutputMerger.SetTargets((DepthStencilView?)null, (RenderTargetView?)null);
    }

    private void DrawGameLights(MeshBuffers mesh, HeadPreviewSection section, HeadPreviewMaterial material,
        CompiledHeadMaterial native, GameShaderDrawContext.Geometry vertices, GameShaderView view,
        NativeFrame frame, bool translucent)
    {
        if (frame.Lights.Length == 0 || _gameShaders!.PrepareOptionalPass(native.DirectionalLight) is not { } pass) return;
        _context.InputAssembler.SetIndexBuffer(mesh.IndexBuffer, Format.R32_UInt, 0);
        _context.OutputMerger.SetDepthStencilState(_depthReadState);
        _context.OutputMerger.SetBlendState(native.BlendMode == HeadMaterialBlendMode.Translucent
            ? _nativeTranslucentLight ??= CreateNativeAccumulation(BlendOperation.Add, BlendOption.SourceAlpha)
            : _gameShaders!.ColorBlend(_additiveBlendState));
        for (var index = 0; index < frame.Lights.Length; index++)
        {
            var light = frame.Lights[index];
            if (light.Color == N.Vector3.Zero) continue;
            // The cooked directional pass uses per-object attenuation for solid
            // and masked materials. Translucent passes use their own opacity.
            var attenuation = index == 0 && !translucent ? frame.KeyAttenuation : null;
            var direct = view with
            {
                KeyDirection = light.Direction,
                KeyColor = light.Color,
                HasKeyAttenuation = attenuation is not null
            };
            _gameShaders!.Draw(pass, material, vertices, direct, frame.Projection, _textureCache, _materialSampler,
                section.IndexCount, section.BaseIndex, attenuation, _postSampler);
            frame.LightingDrawCalls++;
        }
    }

    private BlendState CreateNativeAccumulation(BlendOperation operation, BlendOption source)
    {
        var description = _additiveBlendState.Description;
        description.IndependentBlendEnable = true;
        description.RenderTarget[0].BlendOperation = operation;
        description.RenderTarget[0].SourceBlend = source;
        description.RenderTarget[0].RenderTargetWriteMask =
            ColorWriteMaskFlags.Red | ColorWriteMaskFlags.Green | ColorWriteMaskFlags.Blue;
        for (var target = 1; target < description.RenderTarget.Length; target++)
            description.RenderTarget[target].RenderTargetWriteMask = 0;
        return new BlendState(_device, description);
    }

    private static N.Vector4[] PackGameRoomLighting(HeadPreviewEnvironment environment, N.Matrix4x4 worldToRig)
    {
        // Both bases are order two. Integrate their rotation with three-point
        // Gauss-Legendre latitude and eight evenly spaced longitudes.
        ReadOnlySpan<float> heights = [-0.77459667f, 0, 0.77459667f];
        ReadOnlySpan<float> weights = [5f / 9, 8f / 9, 5f / 9];
        Span<N.Vector3> sh = stackalloc N.Vector3[9];
        sh.Clear();
        Span<float> basis = stackalloc float[9];
        for (var row = 0; row < heights.Length; row++)
        for (var column = 0; column < 8; column++)
        {
            var z = heights[row];
            var radius = MathF.Sqrt(1 - z * z);
            var angle = column * MathF.PI / 4;
            var x = radius * MathF.Cos(angle);
            var y = radius * MathF.Sin(angle);
            var direction = N.Vector3.TransformNormal(new N.Vector3(y, z, x), worldToRig);
            // The game's diffuse transfer integrates the cosine lobe over pi.
            var color = environment.EvaluateRadiance(direction) * (weights[row] / 4);
            basis[0] = 0.2820948f;
            basis[1] = -0.4886025f * y;
            basis[2] = 0.4886025f * z;
            basis[3] = -0.4886025f * x;
            basis[4] = 1.092548f * x * y;
            basis[5] = -1.092548f * y * z;
            basis[6] = 0.3153916f * (3 * z * z - 1);
            basis[7] = -1.092548f * x * z;
            basis[8] = 0.5462742f * (x * x - y * y);
            for (var coefficient = 0; coefficient < sh.Length; coefficient++)
                sh[coefficient] += color * basis[coefficient];
        }
        return
        [
            new(sh[0], 0),
            Pack(sh[1..5], 0), Pack(sh[5..9], 0),
            Pack(sh[1..5], 1), Pack(sh[5..9], 1),
            Pack(sh[1..5], 2), Pack(sh[5..9], 2)
        ];

        static N.Vector4 Pack(ReadOnlySpan<N.Vector3> terms, int channel) =>
            new(terms[0][channel], terms[1][channel], terms[2][channel], terms[3][channel]);
    }

    private GameShaderDrawContext.Vertex ToGameVertex(HeadPreviewVertex vertex, bool applySkinning)
    {
        var position = vertex.Position;
        var normal = vertex.Normal;
        var tangent = new N.Vector3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);
        if (applySkinning && SkinningPaletteCount > 0)
        {
            Span<uint> bones = [vertex.BoneIndex0, vertex.BoneIndex1, vertex.BoneIndex2, vertex.BoneIndex3];
            var weights = vertex.BoneWeights;
            if (N.Vector4.Dot(weights, N.Vector4.One) <= 0.000001f) weights.X = 1;
            var posed = (Position: N.Vector3.Zero, Normal: N.Vector3.Zero, Tangent: N.Vector3.Zero, Weight: 0f);
            for (var i = 0; i < 4; i++)
            {
                var weight = weights[i];
                if (weight <= 0) continue;
                var bone = bones[i] < SkinningPaletteCount ? _sceneState.SkinningPalette[(int)bones[i]] : N.Matrix4x4.Identity;
                posed.Position += N.Vector3.Transform(position, bone) * weight;
                posed.Normal += N.Vector3.TransformNormal(normal, bone) * weight;
                posed.Tangent += N.Vector3.TransformNormal(tangent, bone) * weight;
                posed.Weight += weight;
            }
            if (posed.Weight > 0.000001f)
            {
                position = posed.Position / posed.Weight;
                normal = N.Vector3.Normalize(posed.Normal);
                tangent = N.Vector3.Normalize(posed.Tangent);
            }
        }

        // The local vertex factory unpacks normalized UE3 tangents from [0, 1].
        return new(new N.Vector4(ToGame(position), 1), ToGame(tangent) * 0.5f + new N.Vector3(0.5f),
            new N.Vector4(ToGame(normal), vertex.Tangent.W) * 0.5f + new N.Vector4(0.5f),
            N.Vector4.One, new N.Vector4(vertex.TextureCoordinate, 0, 0), default, default, default);
    }

    private static N.Vector3 ToNumerics(Vector4 vector) => new(vector.X, vector.Y, vector.Z);

    private static N.Matrix4x4 ToNumerics(Matrix matrix) => new(
        matrix.M11, matrix.M12, matrix.M13, matrix.M14,
        matrix.M21, matrix.M22, matrix.M23, matrix.M24,
        matrix.M31, matrix.M32, matrix.M33, matrix.M34,
        matrix.M41, matrix.M42, matrix.M43, matrix.M44);

    private readonly record struct NativeLight(N.Vector3 Direction, N.Vector3 Color);

    private sealed record NativeFrame(GameShaderView View, N.Matrix4x4 Projection, NativeLight[] Lights)
    {
        public Dictionary<(MeshBuffers Mesh, int Slot), HeadPreviewMaterialDraw> Draws { get; } = [];
        public ShaderResourceView? KeyAttenuation { get; set; }
        public bool AmbientOcclusion { get; set; }
        public int LightingDrawCalls { get; set; }
    }
}
