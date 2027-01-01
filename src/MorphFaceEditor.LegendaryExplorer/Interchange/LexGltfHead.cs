using MorphFaceEditor.Core.Domain;
using SharpGLTF.Schema2;

namespace MorphFaceEditor.LegendaryExplorer.Interchange;

/// <summary>Reads the single base head in a Legendary Explorer BioMorphFace scene.</summary>
internal static class LexGltfHead
{
    internal static Node? Select(Node[] nodes)
    {
        // LEX puts each skin's LODs under a container named after the mesh.
        // LOD0 uses that exact name (which can itself end in "_LOD0").
        Node? head = null;
        foreach (var group in nodes.GroupBy(node => node.Skin))
        {
            var name = group.Key?.Name;
            if (string.IsNullOrWhiteSpace(name)) return null;
            var primary = group.Where(node => node.Name == name).ToArray();
            if (primary.Length != 1) return null;
            var root = primary[0].VisualParent;
            if (root?.Name != name || group.Any(node =>
                    node.VisualParent != root || node.Mesh.Name != node.Name ||
                    node != primary[0] && !IsLowerLod(node.Name, name)))
                return null;

            if (AttachmentMeshNamePolicy.IsInstalledHeadAttachment(name)) continue;
            if (head is not null || !AttachmentMeshNamePolicy.IsBaseHeadMesh(name)) return null;
            head = primary[0];
        }
        return head;
    }

    private static bool IsLowerLod(string? nodeName, string name) =>
        nodeName is not null && nodeName.StartsWith(name + "_LOD", StringComparison.Ordinal) &&
        int.TryParse(nodeName.AsSpan(name.Length + 4), out var lod) && lod > 0;

    internal static ImportedMeshAsset RestoreVertexOrder(Mesh mesh, ImportedMeshAsset decoded)
    {
        // LEX writes material-split streams in triangle encounter order. Use its
        // map only if every original vertex occurs exactly once across the head.
        var count = decoded.Positions.Length;
        var seen = new bool[count];
        var original = new int[count];
        var next = 0;
        foreach (var primitive in mesh.Primitives)
        {
            var map = primitive.GetVertexAccessor("_ORIGINAL_INDEX");
            if (map is not { Dimensions: DimensionType.SCALAR, Encoding: EncodingType.FLOAT } ||
                map.Count != primitive.GetVertexAccessor("POSITION").Count || map.Count > count - next)
                return decoded;
            foreach (var value in map.AsScalarArray())
            {
                if (!float.IsInteger(value) || value < 0 || value >= count || seen[(int)value])
                    return decoded;
                seen[(int)value] = true;
                original[next++] = (int)value;
            }
        }
        if (next != count) return decoded;

        T[] Reorder<T>(T[] stream)
        {
            var ordered = new T[count];
            for (var i = 0; i < count; i++) ordered[original[i]] = stream[i];
            return ordered;
        }

        return decoded with
        {
            RestoredOriginalVertexOrder = true,
            Positions = Reorder(decoded.Positions),
            Normals = decoded.Normals is null ? null : Reorder(decoded.Normals),
            Tangents = decoded.Tangents is null ? null : Reorder(decoded.Tangents),
            TextureCoordinates = decoded.TextureCoordinates is null ? null : Reorder(decoded.TextureCoordinates),
            BoneIndices = decoded.BoneIndices is null ? null : Reorder(decoded.BoneIndices),
            BoneWeights = decoded.BoneWeights is null ? null : Reorder(decoded.BoneWeights),
            Indices = decoded.Indices.Select(i => original[i]).ToArray()
        };
    }
}
