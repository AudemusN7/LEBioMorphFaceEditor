using System.Diagnostics;
using LegendaryExplorerCore.Packages;
using LegendaryExplorerCore.Shaders;
using MorphFaceEditor.Core.Domain;
using MorphFaceEditor.LegendaryExplorer.TextureRegistry;

namespace MorphFaceEditor.LegendaryExplorer;

/// <summary>Overlaps the installed reference-cache scans with opening a preview workspace.</summary>
public static class PreviewShaderIndexWarmup
{
    private static readonly object Sync = new();
    private static readonly Dictionary<MEGame, Warmup> Games = [];
    private sealed record Warmup(string Path, long Length, long LastWriteUtcTicks, Task Work);

    public static void Start(MorphFaceGame game)
    {
        if (game is MorphFaceGame.LE1 or MorphFaceGame.LE2 or MorphFaceGame.LE3)
            _ = Start(LecTextureRegistryPackageScanner.ToMeGame(game));
    }

    internal static Task Start(MEGame game)
    {
        if (!game.IsLEGame()) return Task.CompletedTask;
        try
        {
            LegendaryExplorerCoreRuntime.Initialize();
            var path = RefShaderCacheReader.ShaderFilePath(game);
            if (string.IsNullOrWhiteSpace(path)) return Task.CompletedTask;
            var file = new FileInfo(path);
            if (!file.Exists) return Task.CompletedTask;

            lock (Sync)
            {
                Games.TryGetValue(game, out var current);
                if (current is not null && current.Length == file.Length &&
                    current.LastWriteUtcTicks == file.LastWriteTimeUtc.Ticks &&
                    current.Path.Equals(file.FullName, StringComparison.OrdinalIgnoreCase))
                    return current.Work;

                var work = Task.Run(async () =>
                {
                    // A changed installation can queue new work while the previous scan is still running.
                    if (current is not null) await current.Work.ConfigureAwait(false);
                    Warm(game, file.FullName);
                });
                Games[game] = new Warmup(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks, work);
                return work;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Trace.TraceWarning("Could not start the {0} preview shader warmup: {1}", game, exception.Message);
            return Task.CompletedTask;
        }
    }

    internal static void Join(MEGame game) => Start(game).GetAwaiter().GetResult();

    private static void Warm(MEGame game, string path)
    {
        try
        {
            ShaderMapOnlyReader.WarmReferenceSection(path, game);
            RefShaderCacheReader.PopulateOffsets(game);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A failed speculative read should leave the usual preview diagnostics in charge.
            Trace.TraceWarning("Could not warm the {0} preview shader index: {1}", game, exception.Message);
        }
    }
}
