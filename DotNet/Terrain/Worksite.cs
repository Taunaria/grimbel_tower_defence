using System.Text.Json;
using Grimbel.Simulation;
using taunaria.voxelnexus.core.chunk;
using static taunaria.voxelnexus.core.chunk.TerrainOperation;

namespace Grimbel.Terrain;

internal enum Tool { Trench, Wall, Level, Ramp, Smooth, Exchange }

// Coordinates are world columns. Height is the trench depth, wall thickness,
// plateau height, ramp start or smoothing iteration count respectively.
internal record Design(Tool Tool, int X, int Z, int Width, int Depth, int Height = 0,
    int End = 0, bool AlongZ = false, int Strip = 0, ulong Fill = 1)
{
    public TerrainOperation Operation()
    {
        var min = (X, Z);
        var max = (X + Width, Z + Depth);
        return Tool switch
        {
            Tool.Trench => new Trench([min, (X + Width, Z)], Depth, Height),
            Tool.Wall => new Raise(min, max, Height),
            Tool.Level => new Plateau(min, max, Height),
            Tool.Ramp => new Ramp(min, max, Height, End, AlongZ),
            Tool.Smooth => new Smooth(min, max, Height),
            Tool.Exchange => new ReplaceMaterial(min, max, 1),
            _ => throw new InvalidDataException("Unknown tool")
        };
    }
}

// One unit is a full cell. Soil 1 and fill 2 are never interchangeable.
internal readonly record struct Stock(long Soil, long Fill)
{
    public bool Covers(Stock cost) => Soil >= cost.Soil && Fill >= cost.Fill;
    public Stock Take(Stock cost) => new(Math.Min(Soil, cost.Soil), Math.Min(Fill, cost.Fill));
    public static Stock operator +(Stock a, Stock b) => new(checked(a.Soil + b.Soil), checked(a.Fill + b.Fill));
    public static Stock operator -(Stock a, Stock b) => new(checked(a.Soil - b.Soil), checked(a.Fill - b.Fill));

    public static Stock Bill(TerrainDelta<ulong> delta, bool added)
    {
        Stock total = default;
        foreach (var m in delta.Materials)
        {
            long units = added ? m.Added : m.Removed;
            total += m.MaterialId switch
            {
                1 => new Stock(units, 0),
                2 => new Stock(0, units),
                _ => throw new InvalidDataException("Unsupported building material")
            };
        }
        return total;
    }
}

internal record Booking(int Order, int Section, Stock Used, Stock Recovered);

internal sealed class Job
{
    public int Id { get; }
    public TerrainPlan<ulong> Plan { get; }
    public IReadOnlyList<TerrainStep<ulong>> Steps { get; }
    public List<Booking> Journal { get; } = [];
    public TerrainCommitResult<ulong>? Last { get; set; }
    public int Priority;
    public bool Urgent, Cancelled;
    public Stock Remaining, Reserved;
    public int CrewSection = -1;
    public bool Finished => Cancelled || Journal.Count == Steps.Count;
    public TerrainStep<ulong> Next => Steps[Journal.Count];

    public Job(int id, Design design, TerrainPlan<ulong> plan, int priority, bool urgent)
    {
        Id = id;
        Plan = plan;
        Priority = priority;
        Urgent = urgent;
        Remaining = Stock.Bill(plan, true);
        Stock.Bill(plan, false); // Reject unsupported spoil before sending workers.
        foreach (var (position, _, _) in plan.Changes)
        {
            int site = Ground.Site(position.X, position.Z);
            if (site < 0 || LastGap.Wall(site) || LastGap.Pond(site) || site == LastGap.Entrance ||
                LastGap.Site(site) != Plot.None) throw new InvalidDataException("Protected work site");
        }
        Steps = plan.Partition((x, z) => design.Strip > 0
            ? (design.AlongZ ? z - design.Z : x - design.X) / design.Strip : 0);
        Journal.EnsureCapacity(Steps.Count);
    }

    public WorkCommand Command(TerrainStep<ulong> step)
    {
        var p = step.Changes[0].Position;
        return new WorkCommand
        {
            Action = WorkAction.Add, Kind = WorkKind.Terrain, OrderId = Id,
            Cell = Ground.Site(p.X, p.Z), WorkSteps = Math.Max(4, step.Changes.Count),
            Priority = Priority, Urgent = Urgent
        };
    }
}

internal sealed class Worksite
{
    readonly Fixture fixture;
    readonly Stock initial;
    readonly List<Job> jobs = [];
    Construction crew;
    Job? active;
    public Ground Ground { get; }
    public Stock Free { get; private set; }
    public long Tick { get; private set; }
    public int Share { get; private set; } = 100;
    public ConstructionSnapshot Workers => crew.Capture();
    public int Cost(int from, int to) => crew.TravelCost(from, to);
    public Job Find(int id) => jobs.Single(j => j.Id == id);

    public Worksite(Fixture fixture = Fixture.Flat, Stock initial = default)
    {
        if (!initial.Covers(default)) throw new ArgumentOutOfRangeException(nameof(initial));
        this.fixture = fixture;
        Free = this.initial = initial;
        Ground = new Ground(fixture);
        crew = new Construction(default, Ground.TravelCost);
    }

    public Job Add(Design design, int priority = 0, bool urgent = false)
    {
        var plan = Ground.Plan(design.Operation(), design.Fill);
        var job = new Job(jobs.Count + 1, design, plan, priority, urgent);
        jobs.Add(job);
        inputs.Add(new(Tick, "add", job.Id, priority, urgent, design));
        return job;
    }

    public void SetShare(int share)
    {
        if ((uint)share > 100) throw new ArgumentOutOfRangeException(nameof(share));
        Share = share;
        crew.Apply(new WorkCommand { Action = WorkAction.Shares, Terrain = share, Resources = 100 - share });
        inputs.Add(new(Tick, "share", 0, share));
    }

    public void Cancel(int id)
    {
        var job = Find(id);
        if (job.Finished) return;
        Free += job.Reserved;
        job.Reserved = default;
        job.Cancelled = true;
        crew.Apply(new WorkCommand { Action = WorkAction.Cancel, OrderId = id });
        if (active == job) active = null;
        inputs.Add(new(Tick, "cancel", id));
    }

    // Only transfer after checking the whole bill. Never count future excavation.
    bool Reserve(Job job)
    {
        var need = job.Remaining - job.Reserved;
        var stock = Free.Take(need);
        need -= stock;
        if (need != default)
        {
            if (!job.Urgent) return false;
            var donors = jobs.Where(j => j.Priority < job.Priority && j.Reserved != default)
                .OrderBy(j => j.Priority).ToArray();
            if (!donors.Aggregate(default(Stock), (s, j) => s + j.Reserved).Covers(need)) return false;
            foreach (var donor in donors)
            {
                var transfer = donor.Reserved.Take(need);
                donor.Reserved -= transfer;
                job.Reserved += transfer;
                need -= transfer;
            }
        }
        Free -= stock;
        job.Reserved += stock;
        return true;
    }

    // One two-goblin team. Ordinary changes wait for the next strip.
    void Dispatch()
    {
        if (Share == 0) return;
        foreach (var job in jobs.Where(j => !j.Finished)
            .OrderByDescending(j => j.Urgent).ThenByDescending(j => j.Priority))
        {
            if (job == active) return;
            if (active != null && (!job.Urgent || active.Urgent && job.Priority <= active.Priority)) continue;
            var command = job.Command(job.Next);
            if (!command.IsValid(terrainBoard: true)) throw new InvalidDataException("Invalid work site");
            var route = new WorkRoutes(crew, command);
            if (Workers.Workers.All(w => route.Distance(w.Cell) == int.MaxValue) || !Reserve(job)) continue;
            if (active != null)
                crew.Apply(new WorkCommand { Action = WorkAction.Pause, OrderId = active.Id });
            if (job.CrewSection < 0)
            {
                job.CrewSection = Workers.Sections.Length;
                crew.Apply(command);
            }
            else crew.Apply(new WorkCommand { Action = WorkAction.Resume, OrderId = job.Id });
            active = job;
            return;
        }
    }

    public TerrainStatus Advance()
    {
        Dispatch();
        var before = crew.Capture();
        var completed = crew.Tick();
        if (completed.Count == 0)
        {
            Tick++;
            return TerrainStatus.NoChange;
        }
        if (active == null || completed.Single() != active.CrewSection)
            throw new InvalidDataException("Unassigned completion");

        var result = Confirm(active.Id, active.Next.SectionId);
        if (result != TerrainStatus.Applied)
        {
            // The final work tick was provisional. Keep the reservation for retry or cancellation.
            crew = Construction.Restore(before, Ground.TravelCost);
            return result;
        }
        Tick++;
        return result;
    }

    public TerrainStatus Confirm(int id, int section)
    {
        var job = Find(id);
        if (job.Journal.Any(b => b.Section == section)) return TerrainStatus.NoChange;
        if (job != active || job.Finished || job.Next.SectionId != section ||
            Workers.Sections[job.CrewSection].State != WorkState.Done) return TerrainStatus.Forbidden;
        var step = job.Last == null ? job.Next : job.Last.ContinueWith(job.Next)
            ?? throw new InvalidDataException("Unrelated continuation");
        var booking = new Booking(id, section, Stock.Bill(step, true), Stock.Bill(step, false));
        if (!job.Reserved.Covers(booking.Used)) return TerrainStatus.Forbidden;
        var free = Free + booking.Recovered;
        var reserved = job.Reserved - booking.Used;
        var remaining = job.Remaining - booking.Used;
        var result = Ground.Commit(step);
        if (result.Status != TerrainStatus.Applied) return result.Status;

        Free = free;
        job.Remaining = remaining;
        job.Reserved = reserved;
        job.Last = result;
        job.Journal.Add(booking);
        job.CrewSection = -1;
        active = null;
        return result.Status;
    }

    // Small deterministic scenario saves. Rebuild the original plans on a private
    // board, then verify the checkpoint before exposing it. Never serialize VNX IDs.
    record Input(long At, string Action, int Id, int Value = 0, bool Urgent = false, Design? Design = null);
    record SaveData(string Version, Fixture Fixture, Stock Initial, long Tick, Input[] Inputs, string Checkpoint);
    readonly List<Input> inputs = [];
    static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    const string Version = "last-gap-g3/full-cells-v1/dec16da/1";

    string Checkpoint() => JsonSerializer.Serialize(new
    {
        Free, Workers, Share,
        Jobs = jobs.Select(j => new
        {
            j.Id, j.Journal, j.Cancelled, j.Reserved, j.Remaining, j.CrewSection,
            Targets = j.Plan.TargetHeights.OrderBy(h => h.Key).ToArray(),
            Cells = j.Plan.Changes.Select(c => new
            {
                c.Position.X, c.Position.Y, c.Position.Z, c.Before, c.After,
                Current = Ground.At(c.Position.X, c.Position.Y, c.Position.Z)
            })
        })
    }, Json);

    public string Save() => JsonSerializer.Serialize(new SaveData(Version, fixture, initial, Tick,
        inputs.ToArray(), Checkpoint()));

    public static Worksite Load(string json)
    {
        var data = JsonSerializer.Deserialize<SaveData>(json);
        if (data == null || data.Version != Version || data.Tick is < 0 or > 100000 ||
            !Enum.IsDefined(data.Fixture)) throw new InvalidDataException("Invalid G3 save");
        var site = new Worksite(data.Fixture, data.Initial);
        void Until(long tick)
        {
            if (tick < site.Tick || tick > data.Tick) throw new InvalidDataException("Invalid event time");
            while (site.Tick < tick)
                if (site.Advance() is not (TerrainStatus.NoChange or TerrainStatus.Applied))
                    throw new InvalidDataException("Replay conflict");
        }
        foreach (var input in data.Inputs)
        {
            Until(input.At);
            switch (input.Action)
            {
                case "add" when input.Design != null:
                    if (site.Add(input.Design, input.Value, input.Urgent).Id != input.Id)
                        throw new InvalidDataException("Order sequence");
                    break;
                case "cancel": site.Cancel(input.Id); break;
                case "share": site.SetShare(input.Value); break;
                default: throw new InvalidDataException("Unknown event");
            }
        }
        Until(data.Tick);
        if (site.Checkpoint() != data.Checkpoint) throw new InvalidDataException("G3 checkpoint mismatch");
        return site;
    }
}
