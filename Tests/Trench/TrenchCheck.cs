using System;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.core.chunk;
using taunaria.voxelnexus.storage.iff;
using UnityEngine;
using VoxelLab.Content;
using Clock = System.Diagnostics.Stopwatch;
using GroundGrid = taunaria.voxelnexus.core.chunk.LandscapeGridChunk<byte>;

public static partial class LandscapeCheck
{
    const string Rules = "T1-779-v1";
    const string SaveDir = "artifacts/779/";
    static readonly TerrainBounds Area = new(new int3(-48, 0, -48), new int3(48, 128, 48));
    static readonly (int x, int z)[] MapTiles = { (-1,-1), (-1,0), (0,-1), (0,0) };
    static int WorkCell(int section) => LastGap.Cell(12 + section, 8);

    // SFDI is a little-endian float followed by a material ID. Keep the
    // structure channel separate. Only canonical ground pairs map to GTD bytes.
    static Site Import(string path)
    {
        var clock = Clock.StartNew();
        var codec = new VoxelCodec<ulong>("SFDI", 1, 8, (w,v) => w.Write(v), r => r.ReadUInt64());
        var target = new ContentTarget("gtd", "1", "OSXPlayer", "6000.3.21f1", "builtin");
        var level = RuntimeExport<ulong>.Load(Path.GetFullPath(path), "gtd", target, codec).Level;
        Check(level.Profile.LevelId == "T1" && level.Profile.LevelVersion == "1" &&
              level.Layout.ProfileId == "full-cells" && level.Layout.ProfileVersion == "1" &&
              level.Layout.TileSize.Equals(TileSize) && level.Layout.Origin.Equals(Area.Min) &&
              level.Layout.ViewSize.Equals(new size3(96,128,96)) &&
              level.Layout.VerticalMeters == .25, "T1 export contract");
        // Surround the four imported tiles with flat ground for the 770 mesher.
        var flat = new byte[64,64];
        for (int z = 0; z < 64; z++)
        for (int x = 0; x < 64; x++) flat[x,z] = 32;
        var grid = NewGrid(key => {
            if (!MapTiles.Contains(key)) return Generate(key, flat, false);
            var source = level.ReadOriginalTile(key);
            Chunk<byte> tile = source is FullChunk<ulong> ? new FullChunk<byte>(TileSize)
                : new DynamicLandscapeChunk<byte>(TileSize, 16, 32, 1, 0);
            for (int z = 0; z < Tile; z++)
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Tile; x++)
            {
                byte value = source[x,y,z] switch {
                    0UL => 0, 0x000000013f800000UL => 1,
                    _ => throw new InvalidDataException("Unexpected SFDI ground cell")
                };
                if (tile[x,y,z] != value) tile[x,y,z] = value;
            }
            return tile;
        });
        LoadAll(grid);
        Debug.Log($"779 {path} loadMs={clock.Elapsed.TotalMilliseconds:F2} gridBytes={grid.MemoryUsage.EstimatedTotalBytes}");
        return new Site(grid);
    }

    sealed class Soil : ITerrainProfile<byte>
    {
        public string ProfileId => "full-cells";
        public int Version => 1;
        public byte Air => 0;
        public bool IsAir(byte value) => value == Air;
        public int MaterialId(byte value) => value;
    }

    static TerrainPlan<byte> Plan(GroundGrid grid, TerrainOperation operation)
    {
        var clock = Clock.StartNew();
        var request = new TerrainRequest<byte>(Guid.NewGuid(), 1, "full-cells", 1,
            operation, Area, (0,128), new TerrainLimits(10000, 4, 8000000), 1);
        var planner = new TerrainPlanner<byte>();
        var input = grid.CreateTerrainEditor().Capture(planner.Describe(request, TileSize));
        Check(input.Status == TerrainStatus.Ready, "capture " + input.Status);
        var result = planner.Plan(request, input.Input, new Soil());
        Check(result.Status == TerrainStatus.Ready, "plan " + result.Status);
        Debug.Log($"779 planMs={clock.Elapsed.TotalMilliseconds:F3} changes={result.Plan.Changes.Count}");
        return result.Plan;
    }

    // Independent full-volume oracle. Also catches unintended changes outside
    // the footprint and checks the 54/54 split across the seam.
    static void VerifyCells(Site site, int completed, bool plateau = false)
    {
        foreach (var key in MapTiles)
        {
            var tile = site.Ground.Snapshot(key, out _);
            int changed = 0;
            for (int z = 0; z < Tile; z++)
            for (int x = 0; x < Tile; x++)
            {
                int wx = key.x * Tile + x, wz = key.z * Tile + z;
                int top = 32;
                if (wx >= -6 && wx < -6 + 3 * completed && wz >= 0 && wz < 3) top = 29;
                if (plateau && wx >= -2 && wx < 2 && wz >= -2 && wz < 2) top = 34;
                for (int y = 0; y < Height; y++)
                {
                    if (tile[x,y,z] != (y < top ? 1 : 0))
                        throw new InvalidDataException($"779 unexpected voxel {wx},{y},{wz}");
                    if ((tile[x,y,z] == 1) != (y < 32)) changed++;
                }
            }
            int expected = key.z == 0 ? 27 * Math.Clamp(completed - (key.x + 1) * 2, 0, 2) : 0;
            Check(changed == (plateau ? 8 : expected), "tile balance " + key);
        }
    }

    [Serializable]
    sealed class TrenchSave
    {
        public string Map;
        public SimulationSnapshot Simulation;
        public int NextSection, TargetY;
        public int[] Journal; // Removed cells indexed by the stable CompletedSections ID.
    }

    sealed class Job
    {
        public GameSimulation Game;
        public Site Site;
        public int[] Journal = new int[4];
        public int Next, TargetY = 29;

        public void Confirm(int id)
        {
            var section = Game.Construction.Capture().Sections[id];
            Check(section.Order.OrderId == 779 && section.Order.Cell == WorkCell(id) &&
                  section.State == WorkState.Done, "unconfirmed section");
            if (Journal[id] != 0) return;
            Check(id == Next, "out-of-order completion");
            int x = -6 + id * 3;
            // Re-capture after restore. A relative excavation would lower
            // previously completed columns again when the event is replayed.
            var plan = Plan(Site.Ground, new TerrainOperation.Plateau((x,0), (x+3,3), TargetY));
            Check(plan.Materials.Single() == (1,0L,27L) && plan.Changes.Count == 27, "section plan");
            var clock = Clock.StartNew();
            var result = Site.Ground.CreateTerrainEditor().TryCommit(plan.Whole());
            Check(result.Status == TerrainStatus.Applied && result.Materials.Single() == (1,0L,27L),
                  "commit " + result.Status);
            Journal[id] = checked((int)result.Materials.Single().Removed);
            Next++;
            Debug.Log($"779 section={id} tick={Game.Step} removed={Journal[id]} commitMs={clock.Elapsed.TotalMilliseconds:F3}");
        }

        public void Save()
        {
            var codec = Archive();
            foreach (var key in Keys)
                File.WriteAllBytes(TileFile(key), codec.Encode(Site.Ground.Snapshot(key, out _)));
            var state = new TrenchSave {
                Map = MapHash(), NextSection = Next, TargetY = TargetY,
                Simulation = Game.Capture(), Journal = Journal
            };
            File.WriteAllText(SaveDir + "job.json", JsonUtility.ToJson(state, true));
        }

        static string MapHash()
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes("start/export.xml")));
        }

        static string TileFile((int x,int z) key) => $"{SaveDir}{key.x}_{key.z}.iff";

        public static Job Load()
        {
            var state = JsonUtility.FromJson<TrenchSave>(File.ReadAllText(SaveDir + "job.json"));
            Check(state.Map == MapHash() && state.TargetY == 29 && state.NextSection == 2 &&
                  state.Journal.SequenceEqual(new[]{27,27,0,0}), "wrong save or journal");
            // JsonUtility may materialize an empty optional object. This fixture has no waves.
            state.Simulation.Mission = null;
            var game = GameSimulation.Restore(state.Simulation, Rules);
            var codec = Archive();
            var grid = NewGrid(key => codec.Decode(File.ReadAllBytes(TileFile(key))));
            LoadAll(grid);
            return new Job { Site = new Site(grid), Game = game, Next = state.NextSection,
                             TargetY = state.TargetY, Journal = state.Journal };
        }
    }

    static GameSimulation StartJob()
    {
        var game = GameSimulation.CreateLastGap(Rules, 779, new Materials());
        for (int id = 0; id < 4; id++)
            game.Schedule(new PlanCommand {
                Step = 1, Order = id, Author = "GTD", Settlement = "T1",
                Work = new WorkCommand {
                    OrderId = 779, Action = WorkAction.Add, Kind = WorkKind.Trench,
                    Cell = WorkCell(id), WorkSteps = 6, Priority = 4 - id
                }
            });
        game.Paused = false;
        return game;
    }

    static void CheckPaths(Job job, Surface display)
    {
        var costs = display.Costs;
        for (int id = 0; id < 4; id++)
        {
            // Enter each metre from the north, both on LastGap and on the export.
            int cell = WorkCell(id);
            int travel = job.Game.Construction.TravelCost(cell - LastGap.Width, cell);
            int edge = 4 * (31 * 64 + 30 + id) + 3;
            Check(costs[edge] == (id < job.Next ? 45 : 24) && travel == costs[edge],
                  "simulation vs surface cost " + id);
        }
    }

    static void CancelBranch()
    {
        var branch = Job.Load();
        branch.Game.Schedule(new PlanCommand {
            Step = branch.Game.Step + 1, Author = "GTD", Settlement = "T1",
            Work = new WorkCommand { OrderId = 779, Action = WorkAction.Cancel }
        });
        Check(branch.Game.Advance(TimeSpan.FromSeconds(10)).All(e => e.CompletedSections.Count == 0) &&
              branch.Game.Construction.Capture().Sections.Skip(2).All(s => s.State == WorkState.Cancelled) &&
              branch.Journal.Sum() == 54, "cancel after two");
        VerifyCells(branch.Site, 2);
    }

    [UnityEditor.MenuItem("Grimbel/Trench 779")]
    public static void Trench779()
    {
        var total = Clock.StartNew();
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(VoxelNexus.Unity.HybridMesher).Assembly);
        Check(package.version == "0.2.0-v4.776.gf9eb5ba.0fa33fad", "expected V4");
        ProjectCheck.Run();
        Directory.CreateDirectory(SaveDir);
        Directory.CreateDirectory("artifacts/770");
        try
        {
            Import("missing");
            throw new InvalidOperationException("missing tile accepted");
        }
        catch (InvalidDataException e) when (e.Message.Contains("(0, 0)"))
        {
            Debug.Log("779 missing (0, 0) rejected before simulation");
        }

        var job = new Job { Site = Import("start"), Game = StartJob() };
        var baseline = StartJob();
        var reference = Import("edited");
        VerifyCells(reference, 4);
        using var display = new Surface(true);
        using var expected = new Surface(false);
        display.Refresh(job.Site, true);
        var before = display.Costs;
        var preview = Plan(job.Site.Ground, new TerrainOperation.Trench(new[]{(-6,0),(6,0)}, 3, 3));
        Check(preview.Materials.Single() == (1,0L,108L) && preview.Partition((x,z) => (x+6)/3).Count == 4,
              "T1 preview");
        VerifyCells(job.Site, 0);
        CheckPaths(job, display);
        display.Frame("779-start", 25);
        while (job.Next < 4 && job.Game.Step < 500)
        {
            var tick = job.Game.Advance(SimulationTime.StepDuration).Single();
            var control = baseline.Advance(SimulationTime.StepDuration).Single();
            Check(tick.CompletedSections.SequenceEqual(control.CompletedSections) &&
                  tick.RandomValue == control.RandomValue, "control diverged");
            if (tick.Step == 1)
            {
                display.Frame("779-pan", -40);
                Check(job.Game.Construction.Capture().Workers.All(w => w.Section == 0) &&
                      job.Next == 0 && job.Journal.Sum() == 0 && before.SequenceEqual(display.Costs),
                      "changed during approach");
                VerifyCells(job.Site, 0);
            }
            foreach (int id in tick.CompletedSections)
            {
                job.Confirm(id);
                VerifyCells(job.Site, job.Next);
                double ms = display.Refresh(job.Site);
                CheckPaths(job, display);
                Debug.Log($"779 step={job.Next} meshColliderMs={ms:F2} rebuilt={display.Rebuilt}");
                if (job.Next != 2) continue;
                display.Frame("779-half", 25);
                job.Save();
                CancelBranch();
                job = Job.Load();
                job.Confirm(id);
                Check(job.Journal.Sum() == 54 && job.Next == 2, "duplicate posting");
                VerifyCells(job.Site, 2);
                display.Refresh(job.Site, true);
                CheckPaths(job, display);
                Debug.Log("779 cancel, reload and repeated confirmation passed");
            }
        }
        Check(job.Next == 4 && job.Journal.Sum() == 108 && job.Journal.Sum()/36d == 3,
              "T1 final balance");
        Compare(job.Site.Ground, reference.Ground, "T1");
        expected.Refresh(reference, true);
        display.Match(expected, "T1");
        display.Frame("779-final", 25);
        Debug.Log("779 T1 -108 = 3 m3, 16384 costs, geometry and 4096 rays passed");

        var fresh = Import("start");
        VerifyCells(fresh, 0);
        var plateau = Plan(fresh.Ground, new TerrainOperation.Plateau((-2,-2),(2,2),34));
        var result = fresh.Ground.CreateTerrainEditor().TryCommit(plateau.Whole());
        Check(result.Status == TerrainStatus.Applied && result.Materials.Single() == (1,32L,0L), "T2");
        VerifyCells(fresh, 0, true);
        Debug.Log($"779 passed T2 +32, totalMs={total.Elapsed.TotalMilliseconds:F2} peakRSS={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}");
    }
}
