using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Editing;
using MorphFaceEditor.Core.Services;
using MorphFaceEditor.LegendaryExplorer;
using MorphFaceEditor.Services;

namespace MorphFaceEditor.Tests;

internal static class FemaleBatarianTests
{
    internal static IReadOnlyList<TestCase> All { get; } =
        [new("Female Batarian corpus loads, edits and saves all three LODs", EditAndReopen)];

    private static void EditAndReopen()
    {
        var profiles = MorphFaceProfileRegistry.CreateDefault();
        var targets = new MorphTargetCatalog();
        using var reader = new MorphFacePackageReader();
        foreach (var game in new[] { MorphFaceGame.LE1, MorphFaceGame.LE2, MorphFaceGame.LE3 })
        {
            var path = PackageTestFixtures.FixturePath(Path.Combine("BAF", $"BAF {game}.pcc"));
            if (!File.Exists(path)) throw new TestSkippedException($"Missing BAF authoring corpus: {path}");
            var faces = MorphFaceReferenceInspector.Inspect(path);
            TestAssert.Equal(60, faces.Count);
            var donor = faces.Single(f => f.FacePath.EndsWith(".BAF_Authored_Neutral", StringComparison.OrdinalIgnoreCase));
            var loaded = reader.Load(path, donor.FacePath, decodeTextures: false);
            var profile = profiles.Require(game, donor.FacePath, loaded.BaseHead.Source.InstancedPath);
            TestAssert.Equal("female-batarian", profile.Archetype);
            TestAssert.Equal(43, targets.Load(profile).Count);
            TestAssert.True(ReferenceEquals(MorphFaceMetadataCatalogRegistry.BatarianParent, profile.GetUiProfile()),
                "BAF must use the stock Batarian control metadata.");
            var legacy = profiles.Require(game, "BAF.Legacy", "BIOG_BAT_HED_PROMorph_R.PROBase.BAF_HED_PROBase_MDL");
            TestAssert.True(legacy.IgnoresAuthoredGeometry && legacy.GeometryEditBlockReason("BAF_HED_PROBase_MDL") is not null,
                "Legacy BAF must remain material-only.");
            var reason = reader.GetGeometryEditBlockReason(profile, loaded.BaseHead);
            TestAssert.True(reason is null, reason ?? string.Empty);
            var session = new MorphFaceEditingSession(loaded.Document, loaded.BaseHead, targets.Load(profile),
                profile.MetadataOnlyFeatures, profile.Archetype, geometryEditBlockReason: reason,
                topologyDiagnostics: loaded.TopologyDiagnostics);
            TestAssert.True(session.CanEditMorphFeatures && session.CanEditBones, $"{game} lost BAF geometry authoring.");
            session.SetFeature("eyes_Back", 0.5f);
            var draft = session.CreateDraft(loaded.Document.HairMeshReference, loaded.Document.MaterialOverrides);
            TestAssert.Equal(3, draft.BakedLods.Count);
            for (var lod = 0; lod < 3; lod++)
                TestAssert.True(!draft.BakedLods[lod].SequenceEqual(loaded.Document.BakedLods[lod]), $"LOD{lod} stayed unchanged.");
            TestAssert.True(!draft.FinalSkeleton.SequenceEqual(loaded.Document.FinalSkeleton), "The bone offsets were lost.");

            var output = Path.Combine(Path.GetTempPath(), $"BAF-{game}-{Guid.NewGuid():N}.pcc");
            try
            {
                var saved = new MorphFacePackageWriter().SaveMorphToPackage(draft, path, output, createNewPackage: true);
                var reopened = reader.Load(output, saved.FaceInstancedPath, decodeTextures: false);
                TestAssert.Equal(0.5f, reopened.Document.GetFeatureOffset("eyes_Back"));
                TestAssert.True(draft.FinalSkeleton.SequenceEqual(reopened.Document.FinalSkeleton), "Save changed the final bones.");
                for (var lod = 0; lod < 3; lod++)
                    TestAssert.True(draft.BakedLods[lod].SequenceEqual(reopened.Document.BakedLods[lod]), $"Save changed LOD{lod}.");
                TestAssert.True(reader.GetGeometryEditBlockReason(profile, reopened.BaseHead) is null,
                    "The saved mesh no longer qualifies for authoring.");
            }
            finally { File.Delete(output); }
        }
    }
}
