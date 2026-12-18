using System.Diagnostics;
using Grimbel.Simulation;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.core.chunk;
using static taunaria.voxelnexus.core.chunk.TerrainOperation;

namespace Grimbel.Terrain;

static class Program
{
    static readonly Design TrenchJob = new(Tool.Trench, -6, 0, 12, 3, 3, Strip: 3);
    static readonly Design Corner = new(Tool.Level, -2, -2, 4, 4, 34);
    static readonly Design Wall = new(Tool.Wall, 6, -3, 4, 4, 2, Strip: 2);
    static readonly Design SmoothJob = new(Tool.Smooth, -1, -1, 3, 3, 1, Strip: 1, Fill: 2);

    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidDataException(message);
    }

    static void Compare(string path, IEnumerable<string> actual)
    {
        var lines = File.ReadAllLines(path);
        int i = 0;
        foreach (var line in actual)
        {
            if (i >= lines.Length || lines[i] != line)
                throw new InvalidDataException($"{path}:{i + 1} expected {lines.ElementAtOrDefault(i)}, got {line}");
            i++;
        }
        Check(i == lines.Length, $"{path} ended at {i}/{lines.Length}");
    }

    static void Until(Worksite site, Func<bool> done)
    {
        long end = site.Tick + 500;
        while (!done())
        {
            var status = site.Advance();
            Check(status is TerrainStatus.Applied or TerrainStatus.NoChange && site.Tick < end,
                $"Tick {site.Tick} {status}");
        }
    }

    static void VerifyJob(Worksite site, Job job)
    {
        Check(job.Journal.Count == job.Steps.Count && job.Reserved == default &&
            job.Remaining == default, "Outstanding work");
        Check(job.Journal.Aggregate(default(Stock), (s, b) => s + b.Used) == Stock.Bill(job.Plan, true) &&
            job.Journal.Aggregate(default(Stock), (s, b) => s + b.Recovered) == Stock.Bill(job.Plan, false),
            "Material journal");
        foreach (var (p, _, after) in job.Plan.Changes)
            Check(site.Ground.At(p.X, p.Y, p.Z) == after, $"Wrong final voxel at {p}");
        foreach (var (p, height) in job.Plan.TargetHeights)
            Check(site.Ground.At(p.X, height, p.Z) == 0 && site.Ground.At(p.X, height - 1, p.Z) != 0,
                $"Wrong surface at {p}");
    }

    static IEnumerable<string> Vector(Job job)
    {
        foreach (var entry in job.Journal)
            yield return $"material {entry.Section} 1 {entry.Used.Soil} {entry.Recovered.Soil}";
        foreach (var (p, before, after) in job.Plan.Changes.OrderBy(c => c.Position.X)
            .ThenBy(c => c.Position.Z).ThenBy(c => c.Position.Y))
            yield return $"cell {p.X} {p.Y} {p.Z} {before} {after}";
    }

    static void T1AndWall(string folder)
    {
        var control = new Worksite();
        var whole = control.Add(TrenchJob with { Strip = 0 });
        Until(control, () => whole.Finished);
        VerifyJob(control, whole);
        Compare(Path.Combine(folder, "T1.txt"), Vector(whole));

        var site = new Worksite();
        var trench = site.Add(TrenchJob);
        int Cost(int i) => site.Cost(LastGap.Cell(12 + i, 7), LastGap.Cell(12 + i, 8));
        Check(site.Confirm(1, 0) == TerrainStatus.Forbidden, "Early confirmation");
        site.Advance();
        Check(site.Workers.Workers.All(w => w.Section == 0 && w.TravelLeft > 0) &&
            site.Workers.Sections[0].Progress == 0 && site.Free == default &&
            trench.Plan.Changes.All(c => site.Ground.At(c.Position.X, c.Position.Y, c.Position.Z) == c.Before)
            && Cost(0) == 24, "Approach");
        string? half = null;
        for (int count = 1; count <= 4; count++)
        {
            Until(site, () => trench.Journal.Count == count);
            Check(site.Free == new Stock(27 * count, 0), "Excavation");
            for (int i = 0; i < 4; i++)
            {
                Check(Cost(i) == (i < count ? 45 : 24), $"North cost {i}");
                foreach (var (p, before, after) in trench.Steps[i].Changes)
                    Check(site.Ground.At(p.X, p.Y, p.Z) == (i < count ? after : before), "Strip boundary");
            }
            if (count != 2) continue;
            half = site.Save();
            try
            {
                Worksite.Load(half.Replace("\"Tick\":" + site.Tick, "\"Tick\":" + (site.Tick - 1)));
                throw new InvalidDataException("Accepted inconsistent checkpoint");
            }
            catch (InvalidDataException ex) when (ex.Message == "G3 checkpoint mismatch") { }
            var cancel = Worksite.Load(half);
            cancel.Cancel(1);
            cancel.Cancel(1);
            for (int i = 0; i < 100; i++) cancel.Advance();
            Check(cancel.Free == new Stock(54, 0) && cancel.Find(1).Journal.Count == 2, "Half cancel");
            site = Worksite.Load(half);
            trench = site.Find(1);
            Check(site.Confirm(1, 1) == TerrainStatus.NoChange && site.Save() == half, "Duplicate");
        }
        VerifyJob(site, trench);
        Compare(Path.Combine(folder, "T1-four.txt"), Vector(trench));
        Check(trench.Plan.Changes.SequenceEqual(whole.Plan.Changes), "Split vs whole");
        Console.WriteLine($"T1 4 x -27 = -108 (3 m³), half 54, retry unchanged, north 24 -> 45, " +
            $"tick {site.Tick}, save {System.Text.Encoding.UTF8.GetByteCount(half!)} bytes");
        Metrics(site);

        var wall = site.Add(Wall);
        site.Advance();
        Check(site.Free.Soil == 76 && wall.Reserved.Soil == 32, "Reserve excavated soil");
        Until(site, () => wall.Journal.Count == 1);
        site.Advance();
        var loaded = Worksite.Load(site.Save());
        loaded.Cancel(wall.Id);
        loaded.Cancel(wall.Id);
        loaded.Advance();
        Check(loaded.Free == new Stock(92, 0) && loaded.Find(2).Reserved == default &&
            loaded.Find(2).Journal.Single().Used.Soil == 16 && loaded.Ground.At(6, 33, -3) == 1 &&
            loaded.Ground.At(9, 33, -3) == 0, "Return unused soil once");
        Until(site, () => wall.Finished);
        VerifyJob(site, wall);
        Check(site.Free.Soil == 76, "Full wall");
        Console.WriteLine("Wall 108 -> 76 free + 32 reserved -> cancel twice: 92 free + 16 built");
    }

    static void Metrics(Worksite site)
    {
        var ground = site.Ground;
        Console.WriteLine($"planMs={ground.Planning.TotalMilliseconds:F3} " +
            $"commitMs={ground.Committing.TotalMilliseconds:F3} tileWrites={ground.TileWrites}");
    }

    static void CornerTests(string folder)
    {
        var site = new Worksite(initial: new Stock(32, 0));
        var job = site.Add(Corner);
        Until(site, () => job.Finished);
        VerifyJob(site, job);
        Compare(Path.Combine(folder, "T2.txt"), Vector(job));
        Check(site.Free == default && job.Last!.NewVersions.Count == 4, "T2");
        Console.WriteLine("T2 +32, four tiles");
        Metrics(site);
        var missing = new Worksite(Fixture.MissingCorner, new Stock(32, 0));
        try
        {
            missing.Add(Corner);
            throw new InvalidDataException("Accepted missing tile");
        }
        catch (InvalidDataException ex) when (ex.Message == "MissingTiles") { }
        Check(missing.Free.Soil == 32 && missing.Ground.TileWrites == 0, "Missing tile side effect");

        var mixed = new Worksite(Fixture.Peak, new Stock(8, 0));
        var level = mixed.Add(new Design(Tool.Level, -1, -1, 3, 3, 33));
        Until(mixed, () => level.Finished);
        VerifyJob(mixed, level);
        Check(level.Journal.Single() == new Booking(1, 0, new Stock(8, 0), new Stock(4, 0))
            && mixed.Free.Soil == 4, "Mixed level");
        Console.WriteLine("Level Y=33, 8 placed and 4 recovered");
    }

    static void Conflict(Design design, int x, int z)
    {
        var site = new Worksite(design.Tool == Tool.Smooth ? Fixture.Peak : Fixture.Flat, new Stock(32, 8));
        var job = site.Add(design);
        site.Advance();
        var other = site.Ground.Plan(new Raise((x, z), (x + 1, z + 1), 1), 1);
        Check(site.Ground.Commit(other.Whole()).Status == TerrainStatus.Applied, "Foreign edit");
        var before = job.Plan.Changes.Select(c =>
            site.Ground.At(c.Position.X, c.Position.Y, c.Position.Z)).ToArray();
        var free = site.Free;
        var reserved = job.Reserved;
        int cell = Ground.Site(0, 0);
        int cost = site.Cost(cell - LastGap.Width, cell);
        TerrainStatus status;
        do
        {
            Check(site.Tick < 200, "Conflict never reached");
            status = site.Advance();
        } while (status == TerrainStatus.NoChange);
        Check(status == TerrainStatus.Stale && job.Journal.Count == 0 &&
            site.Workers.Sections.Single().State != WorkState.Done &&
            site.Free == free && job.Reserved == reserved && site.Ground.TileWrites == 1 &&
            site.Cost(cell - LastGap.Width, cell) == cost && site.Ground.At(x, 32, z) == 1 &&
            job.Plan.Changes.Select(c => site.Ground.At(c.Position.X, c.Position.Y, c.Position.Z))
                .SequenceEqual(before), "Partial conflict");
        site.Cancel(job.Id);
        var retry = site.Add(design);
        Until(site, () => retry.Finished);
        VerifyJob(site, retry);
        Check(retry.Journal.Count == 1, "Replan");
    }

    static void Competition()
    {
        var site = new Worksite(initial: new Stock(32, 0));
        var first = site.Add(Wall, 1);
        site.SetShare(0);
        site.Advance();
        Check(first.Reserved == default && site.Workers.Workers.All(w => w.Section < 0), "Disabled");
        site.SetShare(100);
        Until(site, () => site.Workers.Sections.FirstOrDefault()?.Progress > 0);
        int progress = site.Workers.Sections[0].Progress;
        var costly = site.Add(Wall with { Height = 3 }, 3, true);
        var peer = site.Add(Corner, 1, true);
        site.Advance();
        Check(costly.Reserved == default && peer.Reserved == default && first.Reserved.Soil == 32,
            "Incomplete transfer or peer stole material");
        var urgent = site.Add(Corner, 2, true);
        site.SetShare(0);
        site.Advance();
        Check(first.Reserved.Soil == 32 && urgent.Reserved == default, "Urgent overrode zero");
        site.SetShare(100);
        site.Advance();
        Check(first.Reserved == default && urgent.Reserved.Soil == 32 &&
            site.Workers.Workers.All(w => w.Section == urgent.CrewSection) &&
            site.Workers.Sections[0].Progress >= progress, "Urgent transfer");
        site.Cancel(urgent.Id);
        site.Cancel(peer.Id);
        Until(site, () => first.Finished);
        VerifyJob(site, first);
        Check(site.Free == default && costly.Reserved == default, "Competition total");

        var scarce = new Worksite(initial: new Stock(31, 1));
        var waiting = scarce.Add(Corner, 8);
        var dig = scarce.Add(TrenchJob);
        scarce.Advance();
        Check(waiting.Reserved == default && scarce.Free == new Stock(31, 1) &&
            scarce.Workers.Workers.All(w => w.Section == dig.CrewSection && w.Section >= 0),
            "Wrong material or future soil");
        Console.WriteLine("Competition, zero share, shortage, urgent transfer and resume passed");
    }

    static void V5(string folder)
    {
        var lines = new List<string>();
        int cases = 0;
        void Record(string name, TerrainPlan<ulong> plan)
        {
            cases++;
            lines.Add(name);
            foreach (var (p, h) in plan.TargetHeights.OrderBy(h => h.Key.Z).ThenBy(h => h.Key.X))
                lines.Add($"height {p.X} {p.Z} {h}");
            foreach (var (p, before, after) in plan.Changes)
                lines.Add($"cell {p.X} {p.Y} {p.Z} {before} {after}");
            foreach (var m in plan.Materials)
                lines.Add($"Material {m.MaterialId}  +{m.Added}  -{m.Removed}");
        }

        void Run(string name, Design design, Fixture fixture = Fixture.Flat)
        {
            var site = new Worksite(fixture, new Stock(0, 10));
            var job = site.Add(design);
            if (name == "Glätten 1")
            {
                Check(job.Plan.Input.Required.Columns.Count == 21, "Read border");
                Until(site, () => job.Journal.Count == 1);
                site = Worksite.Load(site.Save());
                job = site.Find(1);
            }
            Until(site, () => job.Finished);
            VerifyJob(site, job);
            Check(site.Free == new Stock(0, 10) - Stock.Bill(job.Plan, true) + Stock.Bill(job.Plan, false),
                name + " balance");
            if (fixture == Fixture.Filter) Check(site.Ground.At(0, 31, 0) == 3, "Foreign material");
            if (design.Tool == Tool.Ramp)
            {
                var heights = Enumerable.Range(-2, 5).Select(i =>
                    job.Plan.TargetHeights[design.AlongZ ? (0, i) : (i, 0)]);
                Console.WriteLine($"{name} · {string.Join(" ", heights)}");
            }
            if (name.StartsWith("Glätten"))
                Console.WriteLine($"{name} · {job.Plan.TargetHeights.Values.Count(v => v == 33)} Felder auf Höhe 33");
            if (name == "Tausch")
                Console.WriteLine($"Tausch · {site.Free.Soil} Boden gewonnen, {10 - site.Free.Fill} Füllung verbaut");
            Record(name, job.Plan);
        }

        void StampCase(string name, int turns, bool erase, bool extended)
        {
            var ground = new Ground(Fixture.Flat);
            var cells = new List<(int3, ulong)> { (new(0, 0, 0), 0), (new(-1, 1, 1), 2) };
            if (extended) cells.AddRange([(new(2, 1, 1), 2), (new(1, 1, -1), 2), (new(-1, 1, -1), 2)]);
            var plan = ground.Plan(new Stamp<ulong>(new(0, 31, 0), cells, turns, erase), 2);
            var result = ground.Commit(plan.Whole());
            Check(result.Status == TerrainStatus.Applied && result.Changes.SequenceEqual(plan.Changes) &&
                result.Materials.SequenceEqual(plan.Materials) && ground.At(0, 31, 0) == (erase ? 0UL : 1UL) &&
                plan.Changes.All(c => ground.At(c.Position.X, c.Position.Y, c.Position.Z) == c.After), name);
            Record(name, plan);
        }

        var ramp = new Design(Tool.Ramp, -2, -1, 5, 3, 31, 33, Strip: 2, Fill: 2);
        var exchange = new Design(Tool.Exchange, -1, -1, 2, 2, Fill: 2);
        Run("Rampe auf", ramp);
        Run("Rampe ab", ramp with { Height = 33, End = 31 });
        Run("Glätten 1", SmoothJob, Fixture.Peak);
        Run("Glätten 2", SmoothJob with { Height = 2 }, Fixture.Peak);
        Run("Tausch", exchange);
        StampCase("Transparent", 1, false, false);
        StampCase("Löschen", 1, true, false);
        var zRamp = ramp with { X = -1, Z = -2, Width = 3, Depth = 5, AlongZ = true };
        Run("Z+", zRamp);
        Run("Z-", zRamp with { Height = 33, End = 31 });
        Run("Rand", new Design(Tool.Smooth, 0, 0, 1, 1, 1, Fill: 2), Fixture.Peak);
        Run("Filter", exchange, Fixture.Filter);
        for (int turns = 0; turns < 4; turns++)
            foreach (bool erase in new[] { false, true })
                StampCase($"Stamp {turns} {erase}", turns, erase, true);
        Compare(Path.Combine(folder, "V5-cells.txt"), lines);
        Console.WriteLine($"V5 {cases} cases, {lines.Count} reference lines matched");
    }

    static void Main(string[] args)
    {
        var timer = Stopwatch.StartNew();
        var folder = args.Single();
        T1AndWall(folder);
        CornerTests(folder);
        Competition();
        Conflict(Corner, 0, 0);
        Conflict(new Design(Tool.Smooth, 0, 0, 1, 1, 1, Fill: 2), -1, 0);
        Console.WriteLine("Missing tile, stale fourth tile and read-only neighbor passed");
        V5(folder);
        Console.WriteLine($"PASS G3 elapsedMs={timer.Elapsed.TotalMilliseconds:F2}");
    }
}
