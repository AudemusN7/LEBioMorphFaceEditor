using System.Numerics;
using System.Text.Json;
using MorphFaceEditor.Core.Deformation;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.LegendaryExplorer;

namespace MorphFaceEditor.Tests;

public static class LexGltfHeadTests
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("LEX glTF selects head LOD0 and restores split vertex streams", HeadOnly),
        new("LEX glTF requires a complete original index permutation and verified topology", VerifyMap),
        new("LEX glTF ignores a stale MFE sidecar beside the replacement head", IgnoreStaleSidecar),
        new("LEX glTF keeps ambiguous and unrelated multiple rigs unsupported", RejectAmbiguous)
    ];

    private static readonly MorphFaceInterchangeService Reader = new();
    private const string Head = "HMF_Blank_World_LOD0";
    private const string Hair = "HMF_HIR_Mom_MDL";
    private static readonly int[] Order = [2, 0, 1, 5, 3, 4];
    private static readonly Vector3[] Positions =
        [new(0, 0, 0), new(100, 0, 0), new(0, 0, 100), new(0, 100, 0), new(100, 100, 0), new(0, 100, 100)];
    private static readonly Vector2[] Uvs =
        [Vector2.Zero, Vector2.UnitX, Vector2.UnitY, Vector2.Zero, Vector2.UnitX, Vector2.UnitY];

    private static SkeletalMeshAsset Template(int[] indices, Vector2[]? uvs = null) => new(
        TestFixtures.CreateIdentity(Head, "SkeletalMesh"),
        [new SkeletalMeshLod(0, Positions, new Vector3[6],
            new SkeletalMeshTopology(0, 6, 6, 2, [new(1, 0, 0, 1), new(0, 0, 3, 1)], [], [], [], [], ""),
            new SkeletalMeshRenderData([], uvs ?? Uvs, [], [], indices, [null, null]))]);

    private static void HeadOnly() => WithFile(path =>
    {
        WriteScene(path);
        var head = Reader.ReadMesh(path);
        TestAssert.True(head.Positions.SequenceEqual(Positions) && head.TextureCoordinates!.SequenceEqual(Uvs),
            "Lower LODs, attachments or incorrect stream order changed the head.");
        TestAssert.True(head.Indices.SequenceEqual(Order), "Triangles did not follow the restored vertices.");
        TestAssert.Equal(2, head.Sections.Count);
        TestAssert.Equal("headRoot", head.Bones[0].Name);
        TestAssert.True(head.HasRig && head.BoneIndices!.Select(b => b.X).SequenceEqual(new[] { 0, 1, 0, 1, 0, 1 }),
            "Skin influences were detached from their vertices.");
        var template = Template(Order);
        var candidate = Reader.ReadMeshPositions(path, template).Single();
        TestAssert.True(candidate.Positions.SequenceEqual(Positions) && candidate.Prior is null,
            "The inverse importer did not recover the head in native order.");
        TestAssert.True(MorphMeshTopologyMatcher.Match(head with { RestoredOriginalVertexOrder = false }, template) is null,
            "Ordinary imports should still require the original material labels.");
    });

    private static void VerifyMap() => WithFile(path =>
    {
        foreach (var invalid in new[] { 2f, -1f, 1.5f, 6f, float.NaN })
        {
            WriteScene(path, lastIndex: invalid);
            var mesh = Reader.ReadMesh(path);
            TestAssert.True(!mesh.RestoredOriginalVertexOrder && mesh.Positions.SequenceEqual(Order.Select(i => Positions[i])),
                "Invalid original indices partially reordered the mesh.");
            TestAssert.Equal(0, Reader.ReadMeshPositions(path, Template(Order)).Count);
        }
        WriteScene(path);
        TestAssert.Equal(0, Reader.ReadMeshPositions(path, Template([2, 0, 4, 5, 3, 1])).Count);
        TestAssert.Equal(0, Reader.ReadMeshPositions(path, Template(Order, new Vector2[6])).Count);
    });

    private static void IgnoreStaleSidecar() => WithFile(path =>
    {
        WriteScene(path);
        var template = Template(Order);
        File.WriteAllText(path + ".mfe.json", JsonSerializer.Serialize(new
        {
            Version = 3,
            CoordinateSystem = "glTF stream 1, XZY, file order",
            ExportedToBase = Order,
            BaseHeadPath = template.Source.InstancedPath,
            MorphFeatures = Array.Empty<object>(),
            FinalSkeleton = new[] { new { BoneName = "jaw", X = 0, Y = 9, Z = 0 } },
            BakedLods = new[] { Positions.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray() }
        }));
        var candidate = Reader.ReadMeshPositions(path, template).Single();
        TestAssert.True(candidate.Prior is null && candidate.Positions.SequenceEqual(Positions),
            "An old MFE export supplied a pose for a newly baked LEX head.");
    });

    private static void RejectAmbiguous() => WithFile(path =>
    {
        foreach (var (generator, second) in new[] { ("Blender", Hair), ("Legendary Explorer Core", Head),
                     ("Legendary Explorer Core", "HMF_ARM_CTH_MDL") })
        {
            WriteScene(path, generator, second);
            try
            {
                Reader.ReadMesh(path);
                throw new Exception("Unrelated or ambiguous rigs were silently discarded.");
            }
            catch (InvalidDataException e) when (e.Message.Contains("more than one skin", StringComparison.Ordinal)) { }
        }
    });

    private static void WithFile(Action<string> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"MFE-LEX-{Guid.NewGuid():N}.gltf");
        try { test(path); }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".mfe.json");
        }
    }

    // 6752 layout, with the attachment first and the lower LOD before the head.
    private static void WriteScene(string path, string generator = "Legendary Explorer 7.0 NIGHTLY",
        string second = Hair, float lastIndex = 4)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        var views = new List<object>();
        var accessors = new List<object>();
        int Add(string type, Action<int> write, int start, int componentType = 5126)
        {
            var offset = data.Position;
            for (var i = start; i < start + 3; i++) write(i);
            accessors.Add(new { bufferView = views.Count, componentType, count = 3, type });
            views.Add(new { buffer = 0, byteOffset = offset, byteLength = data.Position - offset });
            return views.Count - 1;
        }
        object Primitive(int start) => new
        {
            material = start / 3,
            attributes = new
            {
                POSITION = Add("VEC3", i =>
                {
                    var p = Positions[Order[i]] / 100;
                    writer.Write(p.X); writer.Write(p.Z); writer.Write(p.Y);
                }, start),
                TEXCOORD_0 = Add("VEC2", i =>
                {
                    var uv = Uvs[Order[i]];
                    writer.Write(uv.X); writer.Write(uv.Y);
                }, start),
                JOINTS_0 = Add("VEC4", i => writer.Write(Order[i] % 2), start, 5121),
                WEIGHTS_0 = Add("VEC4", _ =>
                {
                    writer.Write(1f); writer.Write(0f); writer.Write(0f); writer.Write(0f);
                }, start),
                _ORIGINAL_INDEX = Add("SCALAR", i => writer.Write(i == 5 ? lastIndex : Order[i]), start)
            }
        };
        var primitives = new[] { Primitive(0), Primitive(3) };
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            asset = new { version = "2.0", generator },
            buffers = new[] { new { byteLength = data.Length, uri = "data:application/octet-stream;base64," + Convert.ToBase64String(data.ToArray()) } },
            bufferViews = views, accessors,
            materials = new[] { new { name = "Lash" }, new { name = "Eye" } },
            meshes = new[] { new { name = Head, primitives }, new { name = Head + "_LOD1", primitives }, new { name = second, primitives } },
            skins = new[] { new { name = Head, joints = new[] { 3, 4 } }, new { name = second, joints = new[] { 7, 8 } } },
            nodes = new object[]
            {
                new { name = Head, children = new[] { 2, 1, 3 } },
                new { name = Head, mesh = 0, skin = 0 },
                new { name = Head + "_LOD1", mesh = 1, skin = 0 },
                new { name = "headRoot", children = new[] { 4 } }, new { name = "jaw" },
                new { name = second, children = new[] { 6, 7 } },
                new { name = second, mesh = 2, skin = 1 },
                new { name = "otherRoot", children = new[] { 8 } }, new { name = "otherJoint" }
            },
            scenes = new[] { new { nodes = new[] { 5, 0 } } }, scene = 0
        }));
    }
}
