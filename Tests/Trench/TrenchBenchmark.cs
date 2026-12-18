using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Grimbel.Simulation;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.core.chunk;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;

// Compiled only in the disposable V4 or V5 benchmark, with the same driver on both hosts.
public static partial class LandscapeCheck
{
#if GTD_V5
    const string Version = "0.2.0-v5.813.gdec16da.2dad438c";
#else
    const string Version = "0.2.0-v4.776.gf9eb5ba.0fa33fad";
#endif

#if UNITY_EDITOR
    public static void Trench812()
    {
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(VoxelNexus.Unity.HybridMesher).Assembly);
        Check(package.version == Version, "expected " + Version);
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        RunTrench(Path.GetDirectoryName(Application.dataPath));
    }
#else
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartTrench()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-trench812");
        if (i < 0) return;
        Application.runInBackground = true;
        Camera.main.GetComponent<Grimbel.Map.GapView>().enabled = false;
        RunTrench(args[i + 1]);
    }
#endif

    static async void RunTrench(string root)
    {
        int exit = 1;
        var references = new Dictionary<int, (Site site, Surface surface)>();
        try
        {
            DataRoot = Path.GetFullPath(root);
            Directory.CreateDirectory(SaveDir);
            Directory.CreateDirectory(Path.Combine(DataRoot, "artifacts/770"));
            Debug.Log($"812 host={Application.platform} unity={Application.unityVersion} kit={Version} seed=779 cpu={SystemInfo.processorType}");
            try
            {
                Import("missing");
                throw new InvalidOperationException("missing tile accepted");
            }
            catch (InvalidDataException e) when (e.Message.Contains("(0, 0)"))
            {
                Debug.Log("812 missing (0,0) rejected before simulation");
            }

            var start = Import("start");
            var edited = Import("edited");
            ValidateGround(start);
            ValidateGround(edited);
            VerifyCells(start, 0);
            VerifyCells(edited, 4);
            var preview = Plan(start.Ground, new TerrainOperation.Trench(new[]{(-6,0),(6,0)}, 3, 3));
            Check(preview.Materials.Single() == (1,0L,108L) &&
                  preview.Partition((x,z) => (x+6)/3).Count == 4, "preview");
            VerifyCells(start, 0);
            RejectInvalidInputs(start);

            // Cache one independent full rebuild per target, outside every timed region.
            for (int step = 0; step <= 5; step++)
            {
                var site = step == 4 ? edited : Expected(step);
                var surface = new Surface(false);
                references.Add(step, (site, surface));
                surface.Refresh(site, true);
            }
            void Match(Job job, Surface display, int step)
            {
                var expected = references[step];
                string stage = step == 5 ? "T2" : $"T1/{step}";
                Compare(job.Site.Ground, expected.site.Ground, stage);
                display.Match(expected.surface, stage);
                if (step == 5) return;
                Check(job.Next == step && job.Journal.Sum() == step * 27, stage + " journal");
                CheckPaths(job, display);
            }

            await Races(start, Match);
            for (int trial = 0; trial <= 10; trial++)
            {
                await Measure(start, trial, trial % 2 == 1, Match);
                await Measure(start, trial, trial % 2 == 0, Match);
            }
            Debug.Log("812 passed");
            exit = 0;
        }
        catch (Exception e) { Debug.LogException(e); }
        finally
        {
            foreach (var pair in references.Values) pair.surface.Dispose();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(exit);
#else
            Application.Quit(exit);
#endif
        }
    }

    // Only solid binary columns of height 1..34 are representable by both
    // paths. Reject before using the height cache or making a posting.
    static void ValidateGround(Site site)
    {
        foreach (var key in Keys)
        {
            var tile = site.Ground.Snapshot(key, out _);
            for (int z = 0; z < Tile; z++)
            for (int x = 0; x < Tile; x++)
            {
                int top = 0;
                while (top < Height && tile[x,top,z] == 1) top++;
                if (top < 1 || top > 34) throw new InvalidDataException("unsupported height");
                for (int y = top; y < Height; y++)
                    if (tile[x,y,z] != 0) throw new InvalidDataException("unsupported overhang");
            }
        }
    }

    // No terrain editor or dirty selection in this full-volume oracle.
    static Site Expected(int step)
    {
        var grid = NewGrid(key => {
            var tile = new FullChunk<byte>(TileSize);
            for (int z = 0; z < Tile; z++)
            for (int x = 0; x < Tile; x++)
            {
                int wx = key.Item1 * Tile + x, wz = key.Item2 * Tile + z;
                int top = 32;
                if (step == 5)
                {
                    if (wx >= -2 && wx < 2 && wz >= -2 && wz < 2) top = 34;
                }
                else if (wx >= -6 && wx < -6 + 3 * step && wz >= 0 && wz < 3) top = 29;
                for (int y = 0; y < top; y++) tile[x,y,z] = 1;
            }
            return tile;
        });
        LoadAll(grid);
        return new Site(grid);
    }

    static Job Fresh(Site start)
    {
        var grid = NewGrid(k => start.Ground.Snapshot(k, out _));
        LoadAll(grid);
        return new Job { Game = StartJob(), Site = new Site(grid) };
    }

    static void RejectInvalidInputs(Site start)
    {
        foreach (var test in new[]{ (y:20, value:(byte)0, reason:"unsupported overhang"),
                                    (y:34, value:(byte)1, reason:"unsupported height") })
        {
            var job = Fresh(start);
            for (int y = Math.Min(32, test.y); y <= test.y; y++)
                job.Site.Ground.SetWorld(new int3(0,y,0), test.value);
            try
            {
                ValidateGround(job.Site);
                throw new InvalidOperationException("invalid geometry accepted");
            }
            catch (InvalidDataException e) when (e.Message == test.reason)
            {
                Check(job.Journal.Sum() == 0, "invalid geometry charged");
            }
        }

        var stale = Fresh(start);
        var plan = Plan(stale.Site.Ground, new TerrainOperation.Plateau((-6,0),(-3,3),29));
        stale.Site.Ground.SetWorld(new int3(-4,31,1), 0);
        var old = stale.Site.Ground.Snapshot((-1,0), out _);
        var rejected = stale.Site.Ground.CreateTerrainEditor().TryCommit(plan.Whole());
        Check(rejected.Status == TerrainStatus.Stale && rejected.Changes.Count == 0 &&
              rejected.Materials.Count == 0 && stale.Journal.Sum() == 0, "partial stale commit");
        Equal(old, stale.Site.Ground.Snapshot((-1,0), out _), "stale");
        Debug.Log("812 height, overhang and stale plan rejected");
    }

    static void AdvanceToCompletion(Job job, GameSimulation control = null)
    {
        while (job.Game.Step < 500)
        {
            var tick = job.Game.Advance(SimulationTime.StepDuration).Single();
            if (control != null)
            {
                var other = control.Advance(SimulationTime.StepDuration).Single();
                Check(tick.CompletedSections.SequenceEqual(other.CompletedSections) &&
                      tick.RandomValue == other.RandomValue, "control diverged");
            }
            if (tick.CompletedSections.Count == 0) continue;
            Check(tick.CompletedSections.Single() == job.Next, "completion order");
            return;
        }
        throw new InvalidOperationException("missing completion");
    }

    static void RecordChanges(TerrainCommitResult<byte> result, Surface display, Metrics stats)
    {
        Check(result.Status == TerrainStatus.Applied, "unconfirmed terrain change");
        var columns = result.Changes.Where(c => c.Before != c.After)
            .Select(c => (c.Position.X + Half, c.Position.Z + Half)).ToHashSet();
        if (stats.mode == "local") display.Invalidate(columns, false);
        else stats.columns = columns.Count;
    }

    static Job ReloadHalf()
    {
        var loaded = Job.Load();
        ValidateGround(loaded.Site);
        VerifyCells(loaded.Site, 2);
        Check(loaded.Confirm(1) == null && loaded.Journal.Sum() == 54, "repeated posting");
        return loaded;
    }

    static async Task Races(Site start, Action<Job,Surface,int> match)
    {
        using var display = new Surface(true);
        var job = Fresh(start);
        display.Refresh(job.Site, true);
        var burst = new Metrics { mode = "local" };
        void Next(Metrics stats)
        {
            AdvanceToCompletion(job);
            RecordChanges(job.Confirm(job.Next), display, stats);
        }

        // Do not wait between postings. Even a fast first result must pass
        // the revision check after the rest of the orders are confirmed.
        Next(burst);
        await display.Rebuild(burst, Clock.StartNew(), () => {
            Next(burst);
            Next(burst);
            Next(burst);
        });
        Check(burst.discarded == 1 && burst.published == 4 && burst.columns == 36 &&
              burst.revision == 4, "burst union");
        match(job, display, 4);
        Debug.Log($"812 burst discarded={burst.discarded} built={burst.tiles} published={burst.published} columns={burst.columns}");

        foreach (bool cancel in new[]{ false, true })
        {
            job = Fresh(start);
            display.Refresh(job.Site, true);
            var pending = new Metrics { mode = "local" };
            Next(pending);
            Next(pending);
            if (!cancel)
            {
                job.Save();
                Next(pending);
            }
            await display.Rebuild(pending, Clock.StartNew(), () => {
                if (cancel) CancelBranch(job);
                else job = ReloadHalf();
                // Rebind to the confirmed half even if its first mesh never arrived.
                display.Refresh(job.Site, true);
            });
            Check(pending.discarded == 1 && pending.published == 0, "late publication");
            match(job, display, 2);
            if (cancel) CaptureFrame(display, "cancel");
            Debug.Log($"812 {(cancel ? "cancel" : "reload")} retained=54 discarded={pending.discarded}");
        }

        job = Fresh(start);
        display.Refresh(job.Site, true);
        var plan = Plan(job.Site.Ground, new TerrainOperation.Plateau((-2,-2),(2,2),34));
        var result = job.Site.Ground.CreateTerrainEditor().TryCommit(plan.Whole());
        Check(result.Status == TerrainStatus.Applied && result.Materials.Single() == (1,32L,0L), "T2");
        var plateau = new Metrics { mode = "local" };
        RecordChanges(result, display, plateau);
        await display.Rebuild(plateau, Clock.StartNew());
        Check(plateau.published == 4 && plateau.columns == 16, "T2 diagonal");
        match(job, display, 5);
        Debug.Log("812 T2 +32 passed");
    }

    static void CaptureFrame(Surface display, string suffix, float yaw = 25) =>
        display.Frame("812-" + Application.platform + "-" + suffix, yaw,
                      Path.Combine(DataRoot, "artifacts/770"));

    static async Task Measure(Site start, int trial, bool local, Action<Job,Surface,int> match)
    {
        bool capture = trial == 0 && local;
        var job = Fresh(start);
        var control = StartJob();
        using var display = new Surface(capture);
        display.Refresh(job.Site, true);
        void Shot(string suffix, float yaw = 25)
        {
            if (capture) CaptureFrame(display, suffix, yaw);
        }
        match(job, display, 0);
        Shot("start");
        var first = job.Game.Advance(SimulationTime.StepDuration).Single();
        var other = control.Advance(SimulationTime.StepDuration).Single();
        Check(first.RandomValue == other.RandomValue && first.CompletedSections.Count == 0 &&
              job.Game.Construction.Capture().Workers.All(w => w.Section == 0), "approach");
        Shot("pan", -40);
        VerifyCells(job.Site, 0);

        for (int step = 1; step <= 4; step++)
        {
            AdvanceToCompletion(job, control);
            await Task.Yield();
            var stats = new Metrics { scenario = "T1-" + step, trial = trial, mode = local ? "local" : "before" };
            var elapsed = Clock.StartNew();
            var segment = Clock.StartNew();
            var result = job.Confirm(step - 1);
            RecordChanges(result, display, stats);
            if (local) await display.Rebuild(stats, segment);
            else
            {
                display.Refresh(job.Site, stats: stats);
                stats.Segment(segment);
                stats.published = stats.tiles;
                stats.revision = step;
            }
            stats.latency = elapsed.Elapsed.TotalMilliseconds;
            stats.gridBytes = job.Site.Ground.MemoryUsage.EstimatedTotalBytes;
            stats.meshBytes = display.MeshBytes;
            stats.peakRSS = System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64;
            Check(stats.revision == step && stats.columns == 9 && stats.discarded == 0, "section revision");
            match(job, display, step);
            Debug.Log("812 row " + JsonUtility.ToJson(stats));
            if (step == 2)
            {
                Shot("half");
                job.Save();
                job = ReloadHalf();
                display.Refresh(job.Site, true);
                match(job, display, 2);
                Shot("reload");
            }
        }
        Check(job.Journal.SequenceEqual(new[]{27,27,27,27}) && job.Journal.Sum()/36d == 3, "T1 balance");
        Shot("final");
    }
}
