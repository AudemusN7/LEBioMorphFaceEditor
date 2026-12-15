using System.Numerics;
using System.Runtime.InteropServices;
using MorphFaceEditor.Core.Materials;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;

namespace MorphFaceEditor.Rendering;

/// <summary>Submits the cooked game shaders to the existing viewport device and render targets.</summary>
internal sealed class GameShaderDrawContext : IDisposable
{
    private const int ParameterBufferSize = 4096;
    private readonly Device _device;
    private readonly DeviceContext _context;
    private readonly Buffer _vertexParameters;
    private readonly Buffer _pixelParameters;
    private readonly Buffer _sharedView;
    private readonly Buffer _sharedPixel;
    private readonly Dictionary<(Guid, Guid), Program> _programs = [];
    private readonly HashSet<(Guid, Guid)> _rejectedPasses = [];
    private readonly Dictionary<object, Geometry> _geometry = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BlendState, BlendState> _colorBlends = new(ReferenceEqualityComparer.Instance);
    private readonly byte[] _vertexValues = new byte[ParameterBufferSize];
    private readonly byte[] _pixelValues = new byte[ParameterBufferSize];

    private static readonly InputElement[] LocalVertexInput =
    [
        new("POSITION", 0, Format.R32G32B32A32_Float, 0, 0),
        new("TANGENT", 0, Format.R32G32B32_Float, 16, 0),
        new("NORMAL", 0, Format.R32G32B32A32_Float, 28, 0),
        new("COLOR", 1, Format.R32G32B32A32_Float, 44, 0),
        new("TEXCOORD", 0, Format.R32G32B32A32_Float, 60, 0),
        new("TEXCOORD", 1, Format.R32G32B32A32_Float, 76, 0),
        new("TEXCOORD", 2, Format.R32G32B32A32_Float, 92, 0),
        new("TEXCOORD", 3, Format.R32G32B32A32_Float, 108, 0)
    ];

    public GameShaderDrawContext(Device device, DeviceContext context)
    {
        _device = device;
        _context = context;
        try
        {
            _vertexParameters = Allocate(ParameterBufferSize);
            _pixelParameters = Allocate(ParameterBufferSize);
            _sharedView = Allocate(Marshal.SizeOf<SharedView>());
            _sharedPixel = Allocate(Marshal.SizeOf<SharedPixel>());
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private Buffer Allocate(int size) => new(_device, size, ResourceUsage.Default, BindFlags.ConstantBuffer,
        CpuAccessFlags.None, ResourceOptionFlags.None, 0);

    public Geometry GetGeometry(object mesh, Func<Vertex[]> create)
    {
        if (_geometry.TryGetValue(mesh, out var geometry)) return geometry;
        var vertices = create();
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var vertex in vertices)
        {
            var position = new Vector3(vertex.Position.X, vertex.Position.Y, vertex.Position.Z);
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }
        return _geometry[mesh] = new(Buffer.Create(_device, BindFlags.VertexBuffer, vertices), new(min, max));
    }

    public BlendState ColorBlend(BlendState viewportBlend)
    {
        if (_colorBlends.TryGetValue(viewportBlend, out var blend)) return blend;

        // Cooked base passes can write zero alpha and export UE3-specific auxiliary
        // data. Preserve the viewport's coverage alpha and its own auxiliary surfaces.
        // Source alpha still participates in the RGB blend for translucent materials.
        var description = viewportBlend.Description;
        description.IndependentBlendEnable = true;
        description.RenderTarget[0].RenderTargetWriteMask =
            ColorWriteMaskFlags.Red | ColorWriteMaskFlags.Green | ColorWriteMaskFlags.Blue;
        for (var target = 1; target < description.RenderTarget.Length; target++)
        {
            description.RenderTarget[target].RenderTargetWriteMask = 0;
        }
        return _colorBlends[viewportBlend] = new BlendState(_device, description);
    }

    public unsafe void Draw(CompiledHeadShaderPass shader, HeadPreviewMaterial material, Geometry geometry,
        in GameShaderView view, Matrix4x4 projection, HeadPreviewTextureCache textures, SamplerState sampler,
        int indexCount, int startIndex, ShaderResourceView? keyAttenuation = null, SamplerState? attenuationSampler = null)
    {
        var program = GetProgram(shader);
        Array.Clear(_vertexValues);
        Array.Clear(_pixelValues);
        shader.FillConstants(_vertexValues, _pixelValues, in view, material.Scalars, material.Vectors);

        var sharedView = new SharedView(Matrix4x4.CreateTranslation(view.Eye) * view.ViewProjection,
            new Vector4(0, 0, 0, 1), new Vector4(-view.Eye, 0));
        var sharedPixel = new SharedPixel(new Vector4(0.5f, -0.5f, 0.5f, 0.5f),
            new Vector4(projection.M43, projection.M33, 1f / projection.M43, projection.M33 / projection.M43),
            Vector4.One);
        _context.UpdateSubresource(ref sharedView, _sharedView);
        _context.UpdateSubresource(ref sharedPixel, _sharedPixel);
        fixed (byte* vertex = _vertexValues, pixel = _pixelValues)
        {
            _context.UpdateSubresource(_vertexParameters, 0, null, (nint)vertex, 0, 0);
            _context.UpdateSubresource(_pixelParameters, 0, null, (nint)pixel, 0, 0);
        }

        _context.InputAssembler.InputLayout = program.Layout;
        _context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(geometry.Buffer, Marshal.SizeOf<Vertex>(), 0));
        _context.VertexShader.Set(program.Vertex);
        _context.VertexShader.SetConstantBuffer(0, _vertexParameters);
        _context.VertexShader.SetConstantBuffer(1, _sharedView);
        _context.PixelShader.Set(program.Pixel);
        _context.PixelShader.SetConstantBuffer(0, _pixelParameters);
        _context.PixelShader.SetConstantBuffer(1, _sharedView);
        _context.PixelShader.SetConstantBuffer(2, _sharedPixel);
        var bindings = shader.Textures;
        try
        {
            foreach (var binding in bindings)
            {
                _context.PixelShader.SetShaderResource(binding.ResourceSlot, GetView(binding, material, textures));
                if (binding.SamplerSlot < 16)
                    _context.PixelShader.SetSampler(binding.SamplerSlot, sampler);
            }
            if (shader.LightAttenuation is { } attenuation)
            {
                _context.PixelShader.SetShaderResource(attenuation.Resource, keyAttenuation);
                _context.PixelShader.SetSampler(attenuation.Sampler, attenuationSampler ?? sampler);
            }
            _context.DrawIndexed(indexCount, startIndex, 0);
        }
        finally
        {
            foreach (var binding in bindings)
                _context.PixelShader.SetShaderResource(binding.ResourceSlot, null);
            if (shader.LightAttenuation is { } attenuation)
                _context.PixelShader.SetShaderResource(attenuation.Resource, null);
        }
    }

    private static ShaderResourceView? GetView(GameShaderTextureBinding binding, HeadPreviewMaterial material,
        HeadPreviewTextureCache textures)
    {
        if (binding.Cube is { } cube)
            return textures.GetCubeView(new(cube.CacheKey, cube.Size, cube.Rgba8Faces, cube.ColorSpace, cube.Mips));

        if (binding.ParameterName is { } name && material.Textures.TryGetValue(name, out var resolved))
            return textures.GetView(resolved with { ColorSpace = resolved.AuthoredColorSpace ?? resolved.ColorSpace });

        if (binding.Texture is not { } texture) return null;
        return textures.GetView(new(texture.CacheKey, binding.ParameterName ?? "", texture.Width, texture.Height,
            texture.Rgba8, texture.Role, texture.ColorSpace, texture.Mips));
    }

    // Treat an optional program that D3D rejects like an absent pass. Check before
    // choosing the base lighting and mesh-normal fallback, once per shader pair.
    public CompiledHeadShaderPass? PrepareOptionalPass(CompiledHeadShaderPass? pass)
    {
        if (pass is null || _rejectedPasses.Contains((pass.VertexId, pass.PixelId))) return null;
        try
        {
            _ = GetProgram(pass);
            return pass;
        }
        catch (SharpDX.SharpDXException exception) when (exception.ResultCode == SharpDX.Result.InvalidArg)
        {
            _rejectedPasses.Add((pass.VertexId, pass.PixelId));
            System.Diagnostics.Trace.TraceWarning("D3D rejected optional game shaders {0}/{1}: {2}",
                pass.VertexId, pass.PixelId, exception.Message);
            return null;
        }
    }

    private Program GetProgram(CompiledHeadShaderPass shader)
    {
        var key = (shader.VertexId, shader.PixelId);
        if (_programs.TryGetValue(key, out var program)) return program;
        VertexShader? vertex = null;
        InputLayout? layout = null;
        PixelShader? pixel = null;
        try
        {
            vertex = new VertexShader(_device, shader.VertexBytecode);
            layout = new InputLayout(_device, shader.VertexBytecode, LocalVertexInput);
            pixel = new PixelShader(_device, shader.PixelBytecode);
            return _programs[key] = new(vertex, pixel, layout);
        }
        catch
        {
            pixel?.Dispose();
            layout?.Dispose();
            vertex?.Dispose();
            throw;
        }
    }

    public void InvalidateGeometry()
    {
        foreach (var geometry in _geometry.Values) geometry.Buffer.Dispose();
        _geometry.Clear();
    }

    public void ClearScene()
    {
        InvalidateGeometry();
        foreach (var program in _programs.Values)
        {
            program.Layout.Dispose();
            program.Pixel.Dispose();
            program.Vertex.Dispose();
        }
        _programs.Clear();
        _rejectedPasses.Clear();
    }

    public void Dispose()
    {
        ClearScene();
        foreach (var blend in _colorBlends.Values) blend.Dispose();
        _colorBlends.Clear();
        _sharedPixel?.Dispose();
        _sharedView?.Dispose();
        _pixelParameters?.Dispose();
        _vertexParameters?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Vertex(Vector4 Position, Vector3 Tangent, Vector4 Normal, Vector4 Color,
        Vector4 Uv01, Vector4 Uv23, Vector4 Uv45, Vector4 Uv67);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct SharedView(Matrix4x4 TranslatedViewProjection, Vector4 Camera, Vector4 PreViewTranslation);
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct SharedPixel(Vector4 ClipToUv, Vector4 Depth, Vector4 DynamicScale);

    public sealed record Geometry(Buffer Buffer, HeadPreviewBounds Bounds);
    private sealed record Program(VertexShader Vertex, PixelShader Pixel, InputLayout Layout);
}
