using System.Diagnostics;
using Grimbel.Simulation;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.core.chunk;

namespace Grimbel.Terrain;

internal enum Fixture { Flat, Peak, Filter, MissingCorner }

internal sealed class Ground : ITerrainProfile<ulong>
{
    static readonly size3 Size = new(48, 128, 48);
    static readonly TerrainBounds Area = new(new(-48, 0, -48), new(48, 128, 48));
    readonly LandscapeGridChunk<ulong> grid = new(new size3(96, 128, 96), Size,
        _ => throw new InvalidOperationException("Unexpected load"), origin: Area.Min);
    readonly ITerrainEditor<ulong> editor;
    readonly TerrainPlanner<ulong> planner = new();
    readonly LastGap map = new();
    int[] heights = new int[LastGap.Count];

    public string ProfileId => "full-cells";
    public int Version => 1;
    public ulong Air => 0;
    public bool IsAir(ulong value) => value == 0;
    public int MaterialId(ulong value) => checked((int)value);

    public TimeSpan Planning { get; private set; }
    public TimeSpan Committing { get; private set; }
    public int TileWrites { get; private set; }

    public Ground(Fixture fixture)
    {
        for (int x = -1; x <= 0; x++)
        for (int z = -1; z <= 0; z++)
        {
            if (fixture == Fixture.MissingCorner && (x, z) == (0, 0)) continue;
            var cells = new ulong[48 * 32 * 48];
            for (int row = 0; row < 48; row++)
                Array.Fill(cells, 1UL, row * 48 * 32, 48 * 16);
            var tile = new DynamicLandscapeChunk<ulong>(Size, 16, 32, 1, 0, cells);
            if ((x, z) == (0, 0))
            {
                if (fixture == Fixture.Peak)
                    for (int y = 32; y < 37; y++) tile[0, y, 0] = 1;
                if (fixture == Fixture.Filter) tile[0, 31, 0] = 3;
            }
            if (!grid.CompleteLoad((x, z), grid.BeginLoad((x, z)), tile))
                throw new InvalidDataException("Tile load");
        }
        editor = grid.CreateTerrainEditor();
        for (int i = 0; i < heights.Length; i++) heights[i] = map.Height(i);
        if (fixture == Fixture.Peak) heights[Site(0, 0)]++;
    }

    public ulong At(int x, int y, int z) => grid.GetWorld(x, y, z);

    public TerrainPlan<ulong> Plan(TerrainOperation op, ulong fill)
    {
        var start = Stopwatch.GetTimestamp();
        var request = new TerrainRequest<ulong>(Guid.NewGuid(), 1, ProfileId, Version, op, Area,
            op is TerrainOperation.ReplaceMaterial ? (31, 33) : (16, 48),
            new TerrainLimits(8192, 4, 10000000), fill);
        var read = planner.Describe(request, Size);
        if (read.Status != TerrainStatus.Ready) throw new InvalidDataException(read.Status.ToString());
        var capture = editor.Capture(read);
        if (capture.Status != TerrainStatus.Ready || capture.Input == null)
            throw new InvalidDataException(capture.Status.ToString());
        var result = planner.Plan(request, capture.Input, this);
        Planning += Stopwatch.GetElapsedTime(start);
        return result.Plan ?? throw new InvalidDataException(result.Status.ToString());
    }

    // Same alignment as #779. Each LastGap field covers 3 x 3 columns.
    public static int Site(int x, int z) =>
        LastGap.Cell(14 + (int)Math.Floor(x / 3.0), 8 + (int)Math.Floor(z / 3.0));

    public int TravelCost(int from, int to)
    {
        if ((uint)from >= LastGap.Count || (uint)to >= LastGap.Count ||
            Math.Abs(from % LastGap.Width - to % LastGap.Width) +
            Math.Abs(from / LastGap.Width - to / LastGap.Width) != 1) return -1;
        int rise = Math.Abs(heights[from] - heights[to]);
        bool ditch = heights[to] <= map.Height(to) - 3;
        return rise > 4 ? -1 : (LastGap.Road(to) ? 10 : 24) + rise + (ditch ? 18 : 0);
    }

    // Prepare all affected heights against a private overlay. No route changes on Stale.
    public TerrainCommitResult<ulong> Commit(TerrainStep<ulong> step)
    {
        var next = (int[])heights.Clone();
        var pending = step.Changes.ToDictionary(c => (c.Position.X, c.Position.Y, c.Position.Z), c => c.After);
        foreach (int site in pending.Keys.Select(p => Site(p.X, p.Z)).Distinct())
        {
            if (site < 0) throw new InvalidDataException("Outside LastGap");
            int top = 0;
            for (int x = 0; x < 3; x++)
            for (int z = 0; z < 3; z++)
            {
                int px = (site % LastGap.Width - 14) * 3 + x;
                int pz = (site / LastGap.Width - 8) * 3 + z;
                int h = 48;
                while (h > 16 && (pending.TryGetValue((px, h - 1, pz), out var value)
                    ? value : At(px, h - 1, pz)) == 0) h--;
                top += h;
            }
            next[site] = map.Height(site) + (top + 4) / 9 - 32;
        }

        var start = Stopwatch.GetTimestamp();
        var result = editor.TryCommit(step);
        if (result.Status == TerrainStatus.Applied)
        {
            heights = next;
            TileWrites += result.NewVersions.Count;
        }
        Committing += Stopwatch.GetElapsedTime(start);
        return result;
    }
}
