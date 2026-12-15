using System.Buffers.Binary;
using System.Text.Json;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.Core.Materials;
using MorphFaceEditor.Core.Services;
using MorphFaceEditor.LegendaryExplorer;

namespace MorphFaceEditor.Tests;

internal static class PcsavHeadMorphTests
{
    public static IReadOnlyList<TestCase> All { get; } =
    [
        new("PCSAV alignment reads native plot formats and applies the game scar thresholds", AlignmentFromPlot),
        new("PCSAV alignment applies saved passive ranks before choosing scar stages", AlignmentFromPowers),
        new("PCSAV alignment fixture matrix resolves the expected stages and surgery states", AlignmentFixtureMatrix),
        new("PCSAV rejects corrupt saves and protects externally changed sources", FailedSavesPreserveSources),
        new("PCSAV Save As preserves original and redirects subsequent saves", SaveAsCopies),
        new("PCSAV changing hair clears old maps and preserves explicit replacement diffuse", HairTextureClearing),
        new("PCSAV fixture preserves and clears native hair diffuse according to the edited projection", HairTextureFixture),
        new("PCSAV rejects new unavailable assets while preserving untouched native references", RuntimeAssetChanges),
        new("PCC Save As preserves original and redirects commits", PackageSaveAsCopies),
        new("Morphs-only RON round-trips features without weakening full head validation", MorphFeaturesRonRoundTrip)
    ];

    private static void AlignmentFromPlot()
    {
        void Check(MorphFaceGame game, int paragon, int renegade, int reputation, int expected,
            int surgeryFlag = -1, bool hidden = false)
        {
            var result = PcsavHeadMorphWorkspace.ReadAlignmentPreview(game,
                AlignmentSuffix(game, paragon, renegade, reputation, surgeryFlag));
            TestAssert.Equal<PcsavAlignmentPreview?>(new(expected, hidden), result);
        }
        Check(MorphFaceGame.LE2, 419, 816, 0, 5);
        Check(MorphFaceGame.LE2, 419, 408, 0, 4);
        Check(MorphFaceGame.LE2, 419, 407, 0, 3);
        Check(MorphFaceGame.LE2, 420, 407, 0, 2);
        Check(MorphFaceGame.LE2, 840, 407, 0, 1);
        Check(MorphFaceGame.LE2, 0, 2038, 0, 1, 5978, true);
        Check(MorphFaceGame.LE2, 0, 2038, 0, 5, 22642);
        Check(MorphFaceGame.LE3, 100, 900, 0, 5);
        Check(MorphFaceGame.LE3, 330, 670, 0, 4);
        Check(MorphFaceGame.LE3, 500, 500, 0, 3);
        Check(MorphFaceGame.LE3, 600, 400, 0, 2);
        Check(MorphFaceGame.LE3, 850, 150, 0, 1);
        Check(MorphFaceGame.LE3, 0, 150, 0, 1);
        Check(MorphFaceGame.LE3, 0, 150, 500, 5);
        Check(MorphFaceGame.LE3, 0, 150, 500, 1, 5978, true);
        Check(MorphFaceGame.LE3, 0, 150, 500, 1, 22642, true);
        TestAssert.Equal<PcsavAlignmentPreview?>(null,
            PcsavHeadMorphWorkspace.ReadAlignmentPreview(MorphFaceGame.LE3, [0, 0, 0, 0]));
        TestAssert.Equal<PcsavAlignmentPreview?>(null,
            PcsavHeadMorphWorkspace.ReadAlignmentPreview(MorphFaceGame.LE1, []));
    }

    private static void AlignmentFromPowers()
    {
        var le2 = MorphFaceGame.LE2;
        var le3 = MorphFaceGame.LE3;
        var le2Passive = new SavedPower("SFXGameContent_Powers.SFXPower_InfiltratorPassive", 0);
        var le2Evolved = new SavedPower("SFXGameContent_Powers.SFXPower_InfiltratorPassive_Evolved1", 4);
        var le3Passive = new SavedPower("SFXGameContent.SFXPowerCustomAction_InfiltratorPassive", 4);

        void Check(MorphFaceGame game, int paragon, int renegade, int stage, params SavedPower[] powers)
        {
            var result = PcsavHeadMorphWorkspace.ReadAlignmentPreview(game,
                AlignmentSuffix(game, paragon, renegade, 0, -1, powers));
            TestAssert.Equal<PcsavAlignmentPreview?>(new(stage, false), result);
        }

        Check(le2, 1275, 1206, 2, le2Passive);
        Check(le2, 1275, 1206, 3, le2Passive, le2Evolved);
        Check(le2, 1000, 910, 3, le2Evolved);
        Check(le2, 1000, 910, 2, le2Evolved with { Class = "SFXGameContent_Powers.SFXPower_InfiltratorPassive_Evolved2" });
        Check(le2, 1275, 1206, 2, le2Evolved with { Class = "SFXGameContent_Powers.SFXPower_MirandaPassive_Evolved1" });
        Check(le3, 0, 450, 3, le3Passive with { Rank = 0 });
        Check(le3, 0, 450, 4, le3Passive);
        Check(le3, 0, 450, 4, le3Passive with { Evolutions = [1, 0, 0, 0, 0, 0] });
        Check(le3, 0, 450, 5, le3Passive with { Evolutions = [0, 1, 0, 0, 0, 0] });
    }

    private sealed record AlignmentFixtureCase(string File, int Stage, bool HadCosmeticSurgery);

    private static void AlignmentFixtureMatrix()
    {
        var root = FindRepositoryDirectory();
        if (root is null) throw new TestSkippedException("Local PCSAV career fixtures are not present.");
        var directory = Path.Combine(root, "fixtures", "PCSAV_Test");
        var manifest = Path.Combine(directory, "alignment-matrix.json");
        if (!File.Exists(manifest)) throw new TestSkippedException("The local PCSAV alignment matrix is not present.");

        var cases = JsonSerializer.Deserialize<AlignmentFixtureCase[]>(File.ReadAllText(manifest));
        TestAssert.True(cases is { Length: > 0 }, "The local PCSAV alignment matrix is empty.");
        foreach (var fixture in cases!)
        {
            var save = PcsavHeadMorphWorkspace.Open(Path.Combine(directory, fixture.File));
            var expected = new PcsavAlignmentPreview(fixture.Stage, fixture.HadCosmeticSurgery);
            TestAssert.True(save.AlignmentPreview == expected,
                $"{fixture.File}: expected {expected}, got {save.AlignmentPreview?.ToString() ?? "no alignment data"}.");
        }
    }

    private sealed record SavedPower(string Class, float Rank, int[]? Evolutions = null);

    private static byte[] AlignmentSuffix(MorphFaceGame game, int paragon, int renegade, int reputation, int surgeryFlag,
        params SavedPower[] powers)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var le3 = game == MorphFaceGame.LE3;
        if (le3) writer.Write(0); // emissive ID
        writer.Write(powers.Length);
        foreach (var power in powers)
        {
            writer.Write(0); // empty name
            writer.Write(power.Rank);
            if (le3)
                foreach (var choice in power.Evolutions ?? new int[6]) writer.Write(choice);
            var className = System.Text.Encoding.ASCII.GetBytes(power.Class);
            writer.Write(className.Length + 1);
            writer.Write(className);
            writer.Write((byte)0);
            writer.Write(0); // wheel index
        }
        // Remaining Player fields and the empty squad.
        writer.Write(new byte[le3 ? 120 : 104]);
        var wordCount = surgeryFlag < 0 ? 0 : surgeryFlag / 32 + 1;
        writer.Write(wordCount);
        for (var i = 0; i < wordCount; i++)
            writer.Write(i == wordCount - 1 ? 1u << (surgeryFlag % 32) : 0u);
        if (le3)
        {
            writer.Write(4);
            writer.Write(3); writer.Write(2000); // imported LE2 score, ignored in LE3
            writer.Write(10159); writer.Write(paragon);
            writer.Write(10160); writer.Write(renegade);
            writer.Write(10380); writer.Write(reputation);
        }
        else
        {
            writer.Write(4);
            writer.Write(0); writer.Write(0); writer.Write(paragon); writer.Write(renegade);
        }
        return stream.ToArray();
    }

    internal static byte[] CareerWithAlignment(string fixture, int paragon, int renegade, int reputation, int surgeryFlag)
    {
        var save = PcsavHeadMorphWorkspace.Open(fixture);
        var original = File.ReadAllBytes(fixture);
        var headEnd = original.Length - 4 - save.UnrelatedSuffix.Length;
        var suffix = AlignmentSuffix(save.Game, paragon, renegade, reputation, surgeryFlag);
        var bytes = new byte[headEnd + suffix.Length + 4];
        original.AsSpan(0, headEnd).CopyTo(bytes);
        suffix.CopyTo(bytes, headEnd);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4),
            PcsavHeadMorphWorkspace.Crc32(bytes.AsSpan(0, bytes.Length - 4)));
        return bytes;
    }

    internal static string[] Fixtures()
    {
        var directory = FindRepositoryDirectory();
        var fixtureDirectory = directory is null ? null : Path.Combine(directory, "fixtures", "PCSAV_Test");
        if (fixtureDirectory is null || !Directory.Exists(fixtureDirectory))
            throw new TestSkippedException("Local PCSAV career fixtures are not present.");
        // QA owns the career matrix. Failure checks need one native format per game.
        return new[] { "LE1-Male-Custom.pcsav", "LE2-Female-Custom.pcsav", "LE3-Male-Custom.pcsav" }
            .Select(name => Path.Combine(fixtureDirectory, name)).ToArray();
    }

    private static string? FindRepositoryDirectory()
    {
        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "fixtures", "PCSAV_Test")))
                return current.FullName;
            current = current.Parent;
        }
        return null;
    }

    private static void FailedSavesPreserveSources()
    {
        foreach (var fixture in Fixtures())
        {
            var directory = Path.Combine(Path.GetTempPath(), $"MFE-PcsavFailure-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                var source = Path.Combine(directory, "career.pcsav"); File.Copy(fixture, source);
                var workspace = PcsavHeadMorphWorkspace.Open(source);
                var head = workspace.Head; workspace.SetEditingBaseline(head);
                File.SetLastWriteTimeUtc(source, File.GetLastWriteTimeUtc(source).AddMinutes(1));
                workspace.SaveEditedHead(head);
                var corrupted = File.ReadAllBytes(source); corrupted[20] ^= 0x80; File.WriteAllBytes(source, corrupted);
                try { _ = PcsavHeadMorphWorkspace.Open(source); throw new Exception("A corrupt save was accepted."); }
                catch (PcsavException e) { TestAssert.Equal(PcsavError.InvalidFile, e.Reason); }
                try { workspace.SaveEditedHead(head); throw new Exception("An externally changed career was overwritten."); }
                catch (PcsavException e) { TestAssert.Equal(PcsavError.SourceChanged, e.Reason); }
                TestAssert.True(corrupted.SequenceEqual(File.ReadAllBytes(source)), "A failed save changed its source.");
                TestAssert.Equal(0, Directory.GetFiles(directory, ".*.tmp").Length);
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }

    private static void SaveAsCopies()
    {
        foreach (var fixture in Fixtures().Where(path => Path.GetFileName(path) == "LE2-Female-Custom.pcsav"))
        {
            var directory = Path.Combine(Path.GetTempPath(), $"MFE-PcsavAs-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                var source = Path.Combine(directory, "original.pcsav"); File.Copy(fixture, source);
                var original = File.ReadAllBytes(source);
                var workspace = PcsavHeadMorphWorkspace.Open(source);
                var head = workspace.Head; workspace.SetEditingBaseline(head);
                var copy = Path.Combine(directory, "copy.pcsav");
                foreach (var existing in new[] { false, true })
                {
                    if (existing) File.Copy(source, copy, overwrite: true);
                    FileSaveTransaction.BeforeCommitForTesting = (_, target) => File.WriteAllText(target, "outside edit");
                    try { workspace.SaveEditedHead(head, copy); throw new Exception("Save As overwrote an outside edit."); }
                    catch (PcsavException exception) { TestAssert.Equal(PcsavError.SourceChanged, exception.Reason); }
                    TestAssert.Equal(source, workspace.SourcePath);
                    TestAssert.Equal("outside edit", File.ReadAllText(copy));
                    TestAssert.Equal(0, Directory.GetFiles(directory, ".*.tmp").Length);
                }
                FileSaveTransaction.BeforeCommitForTesting = null;
                workspace.SaveEditedHead(head, copy);
                TestAssert.Equal(copy, workspace.SourcePath);
                copy += ".new.pcsav";
                workspace.SaveEditedHead(head, copy);
                TestAssert.Equal(copy, workspace.SourcePath);
                var saved = PcsavHeadMorphWorkspace.Open(copy);
                TestAssert.True(saved.HasHeadMorph && original.SequenceEqual(File.ReadAllBytes(source)), "Save As modified its original.");
                workspace.DeleteHeadMorph();
                TestAssert.True(!PcsavHeadMorphWorkspace.Open(copy).HasHeadMorph && original.SequenceEqual(File.ReadAllBytes(source)),
                    "Saving after Save As targeted the original.");
                TestAssert.Equal(0, Directory.GetFiles(directory, "*.backup").Length);
            }
            finally { FileSaveTransaction.BeforeCommitForTesting = null; Directory.Delete(directory, true); }
        }
    }

    private static void RuntimeAssetChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"MFE-PcsavRuntime-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "career.pcsav");
            File.Copy(Fixtures().First(path => Path.GetFileName(path) == "LE2-Female-Custom.pcsav"), source);
            var native = PcsavHeadMorphWorkspace.Open(source);
            var missingRoot = "BIOG_MFE_Missing_" + Guid.NewGuid().ToString("N");
            var unknown = new TextureMaterialOverride("NativeUnavailable", new("", missingRoot + ".OldTexture", 0, "Texture2D"));
            var head = native.Head with { HairMesh = missingRoot + ".OldHair", MaterialData = native.Head.MaterialData with
                { Textures = native.Head.MaterialData.Textures.Append(unknown).ToArray() } };
            File.WriteAllBytes(source, native.ReplaceHead(head));
            var workspace = PcsavHeadMorphWorkspace.Open(source);
            var projection = head with { HairMesh = "None", MaterialData = head.MaterialData with
                { Textures = head.MaterialData.Textures.Where(value => value != unknown).ToArray() } };
            workspace.SetEditingBaseline(projection);
            var scalar = projection.MaterialData.Scalars.First();
            projection = projection with { MaterialData = projection.MaterialData with { Scalars = projection.MaterialData.Scalars
                .Select(value => value.Name == scalar.Name ? value with { Value = value.Value + 0.125f } : value).ToArray() } };
            workspace.SaveEditedHead(projection);
            var saved = PcsavHeadMorphWorkspace.Open(source);
            TestAssert.Equal(head.HairMesh, saved.Head.HairMesh);
            TestAssert.Equal(unknown.TextureReference!.InstancedPath, saved.Head.MaterialData.Textures
                .Single(value => value.Name == unknown.Name).TextureReference!.InstancedPath);
            TestAssert.True(workspace.UnrelatedPrefix.SequenceEqual(saved.UnrelatedPrefix) &&
                workspace.UnrelatedSuffix.SequenceEqual(saved.UnrelatedSuffix), "An unrelated edit damaged native career data.");
            var before = File.ReadAllBytes(source);
            var selected = projection.MaterialData.Textures.First();
            var changed = projection with { MaterialData = projection.MaterialData with { Textures = projection.MaterialData.Textures
                .Select(value => value == selected ? value with { TextureReference = new("", missingRoot + ".NewTexture", 0, "Texture2D") } : value)
                .ToArray() } };
            var destination = Path.Combine(directory, "existing.pcsav");
            File.WriteAllBytes(destination, before);
            foreach (var target in new[] { source, destination })
            {
                try { workspace.SaveEditedHead(changed, target); throw new Exception("An unavailable new texture reached the career save."); }
                catch (InvalidDataException exception)
                {
                    TestAssert.Equal("loc_PlayerAsset_SeekFreeSourceRequired", UserFacingMessage.FromException(exception)!.LocalizationKey);
                }
                TestAssert.True(before.SequenceEqual(File.ReadAllBytes(source)) && before.SequenceEqual(File.ReadAllBytes(destination)),
                    "A rejected career save overwrote its source or destination.");
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void HairTextureClearing()
    {
        var original = new HeadMorphPayload("Test.OldHair", [], new([], [], []), new([], [], []));
        var hair = new TextureMaterialOverride("HAIR_DIFF", TestFixtures.CreateIdentity("Test.Hair", "Texture2D"));
        var scalp = hair with { Name = "HED_Scalp_Diff" };
        var hidden = hair with { Name = "HAIR_Norm" };
        original = original with { MaterialData = original.MaterialData with { Textures = [hair, hidden, scalp] } };
        var baseline = original with { MaterialData = original.MaterialData with { Textures = [scalp] } };
        var unchanged = PcsavHeadMorphMerge.ApplyChanges(original, baseline, baseline);
        TestAssert.True(unchanged.MaterialData.Textures.Any(v => v.Name == hair.Name), "Unchanged hair lost native data.");
        var changed = PcsavHeadMorphMerge.ApplyChanges(original, baseline, baseline with { HairMesh = "Test.NewHair" });
        TestAssert.True(!changed.MaterialData.Textures.Any(v => v.Name == hair.Name || v.Name == hidden.Name) && changed.MaterialData.Textures.Any(v => v.Name == scalp.Name),
            "Changing hair did not clear its old maps while preserving scalp maps.");
        var replacement = hair with { TextureReference = TestFixtures.CreateIdentity("Test.Replacement", "Texture2D") };
        var changedWithOverride = PcsavHeadMorphMerge.ApplyChanges(original, baseline, baseline with
        {
            HairMesh = "Test.NewHair", MaterialData = baseline.MaterialData with { Textures = [scalp, replacement] }
        });
        TestAssert.Equal("Test.Replacement", changedWithOverride.MaterialData.Textures.Single(v => v.Name == hair.Name).TextureReference!.InstancedPath);
        TestAssert.True(!changedWithOverride.MaterialData.Textures.Any(v => v.Name == hidden.Name), "The old hidden map survived a hair change.");
    }

    private static void HairTextureFixture()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"MFE-PcsavHair-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var mode in new[] { "unchanged", "cleared", "replacement" })
            {
                var source = Path.Combine(directory, mode + ".pcsav");
                File.Copy(Fixtures().First(path => Path.GetFileName(path) == "LE2-Female-Custom.pcsav"), source);
                var initial = PcsavHeadMorphWorkspace.Open(source);
                var texture = new TextureMaterialOverride("HAIR_Diff", new("", "BIOG_MFE_Missing.HairDiffuse", 0, "Texture2D"));
                var hidden = texture with { Name = "HAIR_Norm" };
                var native = initial.Head with { HairMesh = "BIOG_MFE_Missing.OldHair", MaterialData = initial.Head.MaterialData with
                {
                    Textures = initial.Head.MaterialData.Textures.Where(v => !HeadMorphMaterialParameterPolicy.IsAttachmentOnlyTexture(v.Name))
                        .Concat(new[] { texture, hidden }).ToArray()
                } };
                File.WriteAllBytes(source, initial.ReplaceHead(native));
                var workspace = PcsavHeadMorphWorkspace.Open(source);
                var projection = native with { MaterialData = native.MaterialData with
                {
                    Textures = native.MaterialData.Textures.Where(v => !HeadMorphMaterialParameterPolicy.IsExcludedHeadTexture(v.Name)).ToArray()
                } };
                workspace.SetEditingBaseline(projection);
                var edited = mode == "unchanged" ? projection : projection with
                {
                    HairMesh = "None", MaterialData = projection.MaterialData with
                    {
                        Textures = projection.MaterialData.Textures.Where(v => !HeadMorphMaterialParameterPolicy.IsAttachmentOnlyTexture(v.Name))
                            .Concat(mode == "replacement" ? new[] { texture } : Array.Empty<TextureMaterialOverride>()).ToArray()
                    }
                };
                workspace.SaveEditedHead(edited);
                var saved = PcsavHeadMorphWorkspace.Open(source).Head;
                var savedDiffuse = saved.MaterialData.Textures.SingleOrDefault(v => v.Name == texture.Name);
                TestAssert.Equal(mode != "cleared", savedDiffuse is not null);
                if (savedDiffuse is not null) TestAssert.Equal(texture.TextureReference!.InstancedPath, savedDiffuse.TextureReference!.InstancedPath);
                TestAssert.Equal(mode == "unchanged", saved.MaterialData.Textures.Any(v => v.Name == hidden.Name));
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static void PackageSaveAsCopies()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"MFE-PccAs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "Original.pcc");
            File.Copy(StandalonePlayerMorphImportService.ResolveInstalledSeed(MorphFaceGame.LE1), source);
            var original = File.ReadAllBytes(source);
            using var workspace = new MorphFacePackageWorkspace(source);
            var copy = Path.Combine(directory, "Copy.pcc");
            workspace.Commit(copy);
            TestAssert.Equal(copy, workspace.SourcePath);
            TestAssert.True(original.SequenceEqual(File.ReadAllBytes(source)) && original.SequenceEqual(File.ReadAllBytes(copy)),
                "PCC Save As modified the original or omitted data.");
            var face = StandalonePlayerMorphImportService.ResolvePlayerTemplate(MorphFaceGame.LE1, StandalonePlayerSex.Male);
            var service = new MorphFacePackageContextService();
            var data = service.CaptureMaterialData(workspace.WorkingPath, face);
            var first = data.Scalars.FirstOrDefault() ?? new ScalarMaterialOverride("HED_Norm_Blend", 0);
            service.PasteMaterialData(workspace.WorkingPath, face, data with { Scalars = data.Scalars
                .Where(v => v.Name != first.Name).Append(first with { Value = first.Value + 0.125f }).ToArray() });
            workspace.Commit();
            TestAssert.True(original.SequenceEqual(File.ReadAllBytes(source)), "PCC commit after Save As overwrote the original.");
            TestAssert.Near(first.Value + 0.125f, service.CaptureMaterialData(copy, face).Scalars.First(v => v.Name == first.Name).Value, 0.00001f);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void MorphFeaturesRonRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"MFE-Features-{Guid.NewGuid():N}.ron");
        try
        {
            var head = new HeadMorphPayload("None", [], new([new("nose_BridgeIn", 0.25f)], [], []), new([], [], []));
            var metadata = new RonExportProvenance(RonExportProducer.MFE, MorphFaceGame.LE3, "HMM", true);
            TseHeadMorphRon.Write(path, head, metadata, morphFeaturesOnly: true);
            var read = TseHeadMorphRon.Read(path);
            TestAssert.True(head.MorphData.MorphFeatures.SequenceEqual(read.MorphData.MorphFeatures), "Features did not round-trip.");
            TestAssert.Equal(metadata, TseHeadMorphRon.ReadProvenance(path));
            try
            {
                using var imported = new StandalonePlayerMorphImportService().ImportPlayerRon(MorphFaceGame.LE3, path, "RejectedPartial");
                throw new Exception("The full-head importer accepted a features-only file.");
            }
            catch (InvalidDataException exception)
            {
                TestAssert.True(exception.Message.Contains("features only"), "The full-head importer did not explain the missing geometry.");
            }
            var text = File.ReadAllText(path);
            File.WriteAllText(path, text.Replace(MfeRonMetadata.Morphs, MfeRonMetadata.Head));
            try { TseHeadMorphRon.Validate(path); throw new Exception("An empty full head was accepted."); }
            catch (InvalidDataException) { }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
