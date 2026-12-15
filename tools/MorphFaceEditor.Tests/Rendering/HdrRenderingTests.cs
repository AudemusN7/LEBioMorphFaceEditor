using System.Numerics;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.Rendering;

using static MorphFaceEditor.Tests.RenderTestReadback;

namespace MorphFaceEditor.Tests;

// Post-processing resource lifetime across viewport changes.
public static class HdrRenderingTests
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("postprocess remains stable across enable toggles and small resizes", PostProcessSurvivesToggleAndResize)
    ];

    private static void PostProcessSurvivesToggleAndResize()
    {
        using var renderer = new HeadPreviewRenderer(32, 24);
        var material = new HeadPreviewMaterial("resize-post-surface", HeadMaterialFamily.Unknown);
        var scene = CreateScene([CreateQuad("resize-post-face", -0.8f, -0.8f, 0.8f, 0.8f, 0, material)]);
        renderer.SetScene(scene);
        var camera = CreateCamera(scene.Bounds);
        var settings = HeadPreviewPostProcessProfiles.Get(HeadPreviewLightingPreset.WarmInterior);
        var options = new HeadPreviewOptions(
            AmbientOcclusionEnabled: false,
            ShadowsEnabled: false,
            PostProcessSettings: settings);

        var first = renderer.Render(camera, options);
        var gradingTexture = GetTexture(renderer, "GradingLut");
        var bloomTexture = GetTexture(renderer, "Bloom");
        renderer.Resize(32, 24);
        var repeated = renderer.Render(camera, options);
        TestAssert.True(first.BgraPixels.SequenceEqual(repeated.BgraPixels),
            "Repeated unchanged frames or a same-size resize produced different display pixels.");
        TestAssert.True(ReferenceEquals(gradingTexture, GetTexture(renderer, "GradingLut")) &&
                        ReferenceEquals(bloomTexture, GetTexture(renderer, "Bloom")),
            "Unchanged frames or a same-size resize recreated the grading LUT or bloom target.");

        renderer.Render(camera, options with { PostProcessingEnabled = false });
        var afterToggle = renderer.Render(camera, options);
        TestAssert.True(first.BgraPixels.SequenceEqual(afterToggle.BgraPixels),
            "Disabling and re-enabling postprocessing changed the next identical frame.");
        TestAssert.True(ReferenceEquals(gradingTexture, GetTexture(renderer, "GradingLut")),
            "Toggling postprocessing recreated the cached grading LUT.");

        renderer.Resize(7, 5);
        TestAssert.True(bloomTexture.IsDisposed, "Resizing retained the old bloom target.");
        var resized = renderer.Render(camera, options);
        var resizedBloom = GetTexture(renderer, "Bloom");
        TestAssert.True(resized.Width == 7 && resized.Height == 5 && resized.BgraPixels.Length == 7 * 5 * 4,
            $"Small odd-size resize returned an invalid frame ({resized.Width}x{resized.Height}, {resized.BgraPixels.Length} bytes).");
        TestAssert.True(resizedBloom.Description.Width == 2 && resizedBloom.Description.Height == 2,
            $"Odd-size bloom target was not rounded up to quarter resolution ({resizedBloom.Description.Width}x{resizedBloom.Description.Height}).");
        TestAssert.True(!gradingTexture.IsDisposed && ReferenceEquals(gradingTexture, GetTexture(renderer, "GradingLut")),
            "Resizing recreated the viewport-independent grading LUT.");
    }

    private static HeadPreviewScene CreateScene(IReadOnlyList<HeadPreviewMesh> meshes) => new(
        "HDR rendering synthetic scene",
        meshes,
        new HeadPreviewBounds(new Vector3(-1, -1, -0.05f), new Vector3(1, 1, 0.4f)));

    private static HeadPreviewMesh CreateQuad(
        string name,
        float minX,
        float minY,
        float maxX,
        float maxY,
        float z,
        HeadPreviewMaterial material)
    {
        var vertices = new[]
        {
            Vertex(new Vector3(minX, minY, z), new Vector2(0, 1)),
            Vertex(new Vector3(maxX, minY, z), new Vector2(1, 1)),
            Vertex(new Vector3(maxX, maxY, z), new Vector2(1, 0)),
            Vertex(new Vector3(minX, maxY, z), new Vector2(0, 0))
        };
        return new HeadPreviewMesh(name, vertices, [0u, 1u, 2u, 0u, 2u, 3u],
            [new HeadPreviewSection(0, 6, 0, material)]);
    }

    private static HeadPreviewVertex Vertex(Vector3 position, Vector2 uv) => new(
        position, Vector3.UnitZ, new Vector4(1, 0, 0, 1), uv,
        0, 0, 0, 0, new Vector4(1, 0, 0, 0));

    private static HeadOrbitCamera CreateCamera(HeadPreviewBounds bounds)
    {
        var camera = new HeadOrbitCamera();
        camera.Fit(bounds);
        return camera;
    }

}
