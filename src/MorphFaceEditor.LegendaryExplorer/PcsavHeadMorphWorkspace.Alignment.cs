using System.Buffers.Binary;
using System.Text;
using MorphFaceEditor.Core.Domain;

namespace MorphFaceEditor.LegendaryExplorer;

public readonly record struct PcsavAlignmentPreview(int ScarStage, bool HadCosmeticSurgery);

public sealed partial class PcsavHeadMorphWorkspace
{
    private const int Le2CosmeticSurgery = 5978;
    private const int Le3CosmeticSurgery = 22642;
    private const int Le3Paragon = 10159;
    private const int Le3Renegade = 10160;
    private const int Le3Reputation = 10380;
    private static readonly string[] PlayerPassives =
        ["AdeptPassive", "EngineerPassive", "InfiltratorPassive", "SentinelPassive", "SoldierPassive", "VanguardPassive"];

    internal static PcsavAlignmentPreview? ReadAlignmentPreview(MorphFaceGame game, ReadOnlySpan<byte> suffix)
    {
        if (game is not (MorphFaceGame.LE2 or MorphFaceGame.LE3)) return null;
        var le3 = game == MorphFaceGame.LE3;
        try
        {
            var reader = new UnrealHeadMorphBinaryCodec.Reader(suffix);
            var skillMultiplier = ReadPlayerSkillMultiplier(ref reader, le3);
            SkipToPlotTable(ref reader, le3);
            var booleans = reader.Take(reader.Count(4) * 4);
            if (IsPlotBoolSet(booleans, Le2CosmeticSurgery) || le3 && IsPlotBoolSet(booleans, Le3CosmeticSurgery))
                return new(1, true);

            if (!le3)
            {
                var integers = reader.Take(reader.Count(4) * 4);
                var charm = (int)(ReadPlotWord(integers, 2) * skillMultiplier);
                var intimidate = (int)(ReadPlotWord(integers, 3) * skillMultiplier);
                return new(Le2ScarStage(charm, intimidate), false);
            }

            // LE3 stores sparse integer ID/value pairs. An unset plot integer reads as zero.
            var count = reader.Count(8);
            var paragon = 0;
            var renegade = 0;
            var reputation = 0;
            for (var i = 0; i < count; i++)
            {
                var id = reader.Int32();
                var value = reader.Int32();
                switch (id)
                {
                    case Le3Paragon: paragon = value; break;
                    case Le3Renegade: renegade = value; break;
                    case Le3Reputation: reputation = value; break;
                }
            }
            return new(Le3ScarStage((int)(paragon * skillMultiplier), (int)(renegade * skillMultiplier),
                (int)(reputation * skillMultiplier)), false);
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException or OverflowException or DecoderFallbackException)
        {
            // The plot projection is optional. A readable head can still be edited.
            return null;
        }
    }

    private static float ReadPlayerSkillMultiplier(ref UnrealHeadMorphBinaryCodec.Reader reader, bool le3)
    {
        // Project the stock passive bonuses from saved ranks and evolutions.
        if (le3) reader.Skip(4); // emissive ID
        var multiplier = 1f;
        var bestRank = 0;
        var count = reader.Count(le3 ? 40 : 16);
        for (var i = 0; i < count; i++)
        {
            _ = reader.String(); // power name
            var rank = (int)BitConverter.Int32BitsToSingle(reader.Int32());
            var evolutions = reader.Take(le3 ? 24 : 0);
            var powerClass = reader.String();
            reader.Skip(4); // wheel display index

            if (rank <= 0) continue;
            if (le3)
            {
                const string prefix = "SFXGameContent.SFXPowerCustomAction_";
                if (powerClass.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    IsPlayerPassive(powerClass.AsSpan(prefix.Length)))
                    multiplier *= Le3SkillMultiplier(Math.Min(rank, 6), evolutions);
            }
            else if (rank > bestRank && Le2SkillMultiplier(rank, powerClass) is { } passiveMultiplier)
            {
                multiplier = passiveMultiplier;
                bestRank = rank;
            }
        }
        return multiplier;
    }

    private static bool IsPlayerPassive(ReadOnlySpan<char> name)
    {
        foreach (var passive in PlayerPassives)
            if (name.Equals(passive, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static float? Le2SkillMultiplier(int rank, string powerClass)
    {
        const string prefix = "SFXGameContent_Powers.SFXPower_";
        if (!powerClass.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var name = powerClass.AsSpan(prefix.Length);
        var evolution = 0;
        if (name.EndsWith("_Evolved1", StringComparison.OrdinalIgnoreCase)) evolution = 1;
        else if (name.EndsWith("_Evolved2", StringComparison.OrdinalIgnoreCase)) evolution = 2;
        if (evolution > 0) name = name[..^"_Evolved1".Length];
        if (!IsPlayerPassive(name)) return null;

        // Stock SFXPower_PassivePower defaults and the six class evolutions.
        var negotiationEvolution = name.Equals("AdeptPassive", StringComparison.OrdinalIgnoreCase) ||
                                   name.Equals("SentinelPassive", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
        var bonus = rank switch
        {
            1 => 0.2f,
            2 => 0.4f,
            >= 4 when evolution == negotiationEvolution => 1f,
            _ => 0.7f
        };
        var modifier = 1f + bonus;
        return modifier + (modifier - 1f) * 0.2f;
    }

    private static float Le3SkillMultiplier(int rank, ReadOnlySpan<byte> evolutions)
    {
        // The six stock class passives inherit ParagonRenegadeModifier.
        var rankBonus = 0f;
        if (rank >= 2) rankBonus += 0.04f;
        if (rank >= 3) rankBonus += 0.04f;
        // Choice 2 is the second slot and records 1 when taken at rank 4.
        if (rank >= 4 && ReadPlotWord(evolutions, 1) == 1) rankBonus += 0.08f;
        return 1f + (0.04f + rankBonus);
    }

    private static void SkipToPlotTable(ref UnrealHeadMorphBinaryCodec.Reader reader, bool le3)
    {
        // Walk the remaining Player fields and Squad to reach the live plot table.
        if (le3) SkipArray(ref reader, 8); // war assets
        SkipWeapons(ref reader, le3);
        if (le3) SkipWeaponMods(ref reader);
        SkipStrings(ref reader, 6); // weapon loadout
        if (le3)
        {
            SkipStrings(ref reader, 2); // primary and secondary weapon
            SkipArray(ref reader, 4); // loadout weapon group
        }
        var hotkeys = reader.Count(8);
        for (var i = 0; i < hotkeys; i++)
        {
            _ = reader.String(); // pawn name
            if (le3) _ = reader.String();
            else reader.Skip(4); // power ID
        }
        reader.Skip(le3 ? 40 : 32); // health (LE3), resources, fuel, grenades (LE3)
        _ = reader.String(); // face code
        reader.Skip(le3 ? 20 : 4); // localised class and character GUID (LE3)
        if (!le3) reader.Skip(28); // LE2's ME1 import bonus record

        var squad = reader.Count(44);
        for (var i = 0; i < squad; i++)
        {
            _ = reader.String(); // tag
            SkipPowers(ref reader, le3);
            reader.Skip(8); // level, talent points
            SkipStrings(ref reader, 7); // weapon loadout and mapped power
            if (!le3) continue;
            SkipWeaponMods(ref reader);
            reader.Skip(4); // grenades
            SkipWeapons(ref reader, le3);
        }
    }

    private static void SkipPowers(ref UnrealHeadMorphBinaryCodec.Reader reader, bool le3)
    {
        var count = reader.Count(le3 ? 40 : 16);
        for (var i = 0; i < count; i++)
        {
            _ = reader.String(); // name
            reader.Skip(le3 ? 28 : 4); // rank and six evolution choices (LE3)
            _ = reader.String(); // class
            reader.Skip(4); // wheel display index
        }
    }

    private static void SkipWeapons(ref UnrealHeadMorphBinaryCodec.Reader reader, bool le3)
    {
        var count = reader.Count(le3 ? 28 : 24);
        for (var i = 0; i < count; i++)
        {
            _ = reader.String(); // class
            reader.Skip(16); // ammo counts and two weapon-state flags in native LE2/LE3 saves
            SkipStrings(ref reader, le3 ? 2 : 1); // ammo power and LE3 source tag
        }
    }

    private static void SkipWeaponMods(ref UnrealHeadMorphBinaryCodec.Reader reader)
    {
        var count = reader.Count(8);
        for (var i = 0; i < count; i++)
        {
            _ = reader.String(); // weapon class
            SkipStrings(ref reader, reader.Count(4));
        }
    }

    private static void SkipStrings(ref UnrealHeadMorphBinaryCodec.Reader reader, int count)
    {
        for (var i = 0; i < count; i++) _ = reader.String();
    }

    private static int ReadPlotWord(ReadOnlySpan<byte> words, int index) =>
        index < words.Length / 4 ? BinaryPrimitives.ReadInt32LittleEndian(words[(index * 4)..]) : 0;

    private static bool IsPlotBoolSet(ReadOnlySpan<byte> words, int id) =>
        (ReadPlotWord(words, id / 32) & (1 << (id % 32))) != 0;

    // LE2: SFXPawn_Player.GetParagonRenegadeNetPips and ApplyScarParameters.
    internal static int Le2ScarStage(int paragon, int renegade)
    {
        var paragonPips = 0;
        var renegadePips = 0;
        var paragonThreshold = 0f;
        var renegadeThreshold = 0f;
        for (var i = 0; i < 5; i++)
        {
            paragonThreshold += 0.2f * 2100;
            renegadeThreshold += 0.2f * 2038;
            if (paragon >= paragonThreshold) paragonPips++;
            if (renegade >= renegadeThreshold) renegadePips++;
        }
        return 3 - Math.Clamp(paragonPips - renegadePips, -2, 2);
    }

    // SFXPawn_Player.CalculateScarIndex and InternalGetParagonRenegadePercentage.
    internal static int Le3ScarStage(int paragon, int renegade, int reputation)
    {
        const float maxReputation = 1055;
        var totalSkill = unchecked(paragon + renegade + reputation);
        var scarBias = 1f - Math.Clamp((totalSkill - 180f) / (600f - 180f), 0f, 1f);
        var morality = (float)paragon + renegade;
        var paragonShare = morality == 0f ? 0.5f : paragon / morality;
        var renegadeShare = morality == 0f ? 0.5f : renegade / morality;
        var paragonPercent = (paragon + (reputation * paragonShare + scarBias * maxReputation)) / maxReputation;
        var renegadePercent = (renegade + reputation * renegadeShare) / maxReputation;
        var total = paragonPercent + renegadePercent;
        if (total > 1f)
        {
            paragonPercent /= total;
            renegadePercent /= total;
            total = paragonPercent + renegadePercent;
        }
        var threshold = total > 0f ? paragonPercent / total - renegadePercent / total : 0f;
        // Shared endpoints go to the first matching entry (most scarred first).
        return threshold switch
        {
            >= -10f and <= -0.4f => 5,
            >= -0.4f and <= -0.1f => 4,
            >= -0.1f and <= 0.1f => 3,
            >= 0.1f and <= 0.4f => 2,
            _ => 1
        };
    }
}
