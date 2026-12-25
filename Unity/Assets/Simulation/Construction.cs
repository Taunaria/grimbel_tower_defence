using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Grimbel.Simulation
{
    public enum Crossing { Dry, Water, Ice, Thawed }

    // One shared map, with one or two settlement economies. All mutations run on GameSimulation's fixed step.
    public sealed class Construction
    {
        public const int Home = 10 * LastGap.Width + 19;
        private const int Speed = 5; // travel cost units per step
        private readonly Materials initial;
        private readonly List<WorkSection> sections = new();
        private readonly Dictionary<int, WorkRoutes> routes = new();
        private readonly bool[] walls = new bool[LastGap.Count];
        private readonly bool[] blocked = new bool[LastGap.Count];
        private readonly Goblin[] workers = { Idle(Home), Idle(Home) };
        private readonly int[] shares = { 40, 30, 30 };
        private readonly long[] balance;
        private readonly Materials[] stocks;
        private LastGap map = new();

        public Materials Free => stocks[0];
        public bool Separate => stocks.Length == 2;
        private int VillageOf(int worker) => Separate ? worker : 0;
        public ITerrainOrders Earth { get; private set; }
        public SurfaceWater Water => map.Water;
        public int TerrainRevision => map.Revision;

        internal void AttachTerrain(ITerrainOrders orders)
        {
            Earth = orders;
            if (orders is IWaterGround) map.Water = new SurfaceWater(map);
        }
        public bool TowerDamaged { get; internal set; }
        public int RepairWood { get; internal set; }
        internal Materials Initial => initial;
        public bool IsWall(int cell) => LastGap.Wall(cell) || walls[cell];
        public bool IsTrench(int cell) => map.IsTrench(cell);
        public bool TowerUpgraded => sections.Any(s => s.Order.Kind == WorkKind.TowerUpgrade &&
            s.State == WorkState.Done && !sections.Any(t => t.Order.OrderId == s.Order.OrderId &&
                t.State != WorkState.Done));
        public Crossing CrossingState { get; private set; }

        internal void SetCrossing(Crossing phase)
        {
            if (CrossingState == Crossing.Dry && !map.IsTrench(LastGap.Gap))
            {
                if (!map.Plan(LastGap.Gap, Earthwork.Trench) || !map.Complete(LastGap.Gap))
                    throw new InvalidOperationException("Cannot prepare the crossing.");
            }
            CrossingState = phase;
            routes.Clear();
        }

        // Test assumption: only confirmed occupants may finish leaving the single ice cell.
        // The reverse search still reaches it from dry land, but never routes through water.
        private bool Submerged(int cell) => cell == LastGap.Gap &&
            CrossingState is Crossing.Water or Crossing.Thawed;

        internal bool Closed(int cell) => (uint)cell >= LastGap.Count || Submerged(cell) || blocked[cell] || IsWall(cell) || LastGap.Pond(cell);
        // The isolated terrain board owns its surface and publishes only confirmed heights.
        private readonly Func<int, int, int> terrainCost;
        private int Cost(int from, int to) => terrainCost?.Invoke(from, to) ?? map.TravelCost(from, to, false, CrossingState != Crossing.Dry);
        // Reach from the bank is independent of permission to step into the water.
        internal bool CanWorkFrom(int from, int to) =>
            !Closed(from) && !Closed(to) && !Flooded(from) && Cost(from, to) >= 0;
        internal bool Flooded(int cell) => Water?.Submerged(cell) == true;
        private int WetCost(int from, int to, int cost, bool exit) =>
            Water?.Travel(from, to, cost, exit) ?? cost;
        public int TravelCost(int from, int to) => Closed(from) || Closed(to) ? -1 :
            WetCost(from, to, Cost(from, to), false);
        // A goblin on a newly closed cell may leave it, but no one can enter it.
        public int ExitCost(int from, int to) => Closed(to) ? -1 : WetCost(from, to, Cost(from, to), true);
        internal int ClimbCost(int from, int to) => Submerged(to) ? -1 :
            WetCost(from, to, map.TravelCost(from, to, true, CrossingState != Crossing.Dry), true);

        // For a cut or dam at the water's edge keep the escape corridor
        // above the connected basin, even before the first water arrives.
        internal bool[] AtRisk(WorkCommand order)
        {
            if (Water == null || order.Kind != WorkKind.Terrain) return null;
            int site = order.Cell;
            bool wet = Water.Wet(site);
            if (!wet && Earth is ISlopeOrders ground &&
                ground.Target(order.OrderId, site).Height * SurfaceWater.Layer >= SurfaceWater.Lake)
                return null;
            var basin = new bool[LastGap.Count];
            var queue = new Queue<int>();
            basin[site] = true;
            queue.Enqueue(site);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                foreach (int d in Offsets)
                {
                    int to = cell + d;
                    if (!Slopes.Neighbours(cell, to) || basin[to] ||
                        map.Height(to) * SurfaceWater.Layer >= SurfaceWater.Lake) continue;
                    basin[to] = true;
                    wet |= Water.Wet(to);
                    queue.Enqueue(to);
                }
            }
            return wet ? basin : null;
        }

        internal int Bank(int cell, bool climbing)
        {
            foreach (int d in Offsets)
                if ((climbing ? ClimbCost(cell, cell + d) : ExitCost(cell, cell + d)) >= 0)
                    return cell + d;
            return -1;
        }

        internal bool Flow()
        {
            if (Water == null) return false;
            Water.Tick();
            if (!Water.RoutesChanged) return false;
            routes.Clear();
            // The water step follows work. Cancel invalid entries before the
            // snapshot is published, even if nobody completed a section.
            for (int i = 0; i < workers.Length; i++)
            {
                ref var w = ref workers[i];
                if (w.Section >= 0 && Routes(w.Section).Distance(w.Cell) == int.MaxValue)
                {
                    int lost = w.Section;
                    w = Idle(w.Cell);
                    if (!workers.Any(other => other.Section == lost) &&
                        workers.All(other => Routes(lost).Distance(other.Cell) == int.MaxValue))
                        sections[lost].State = WorkState.NoAccess;
                }
                else if (w.NextCell >= 0 && (ExitCost(w.Cell, w.NextCell) < 0 || w.Section < 0 && !Flooded(w.Cell)))
                    w = new Goblin { Cell = w.Cell, Section = w.Section, NextCell = -1 };
            }
            return true;
        }

        internal IReadOnlyList<WorkSection> Sections => sections;
        internal IReadOnlyList<Goblin> Workers => workers;
        internal WorkRoutes Access(int index) => Routes(index);

        public int NextWorkCell(int worker, int cell)
        {
            int index = workers[worker].Section;
            if (index < 0 || (uint)cell >= LastGap.Count) return -1;
            var route = Routes(index);
            return route.Distance(cell) is 0 or int.MaxValue ? -1 : route.Next(cell);
        }

        internal Construction(Materials stock, Func<int, int, int> terrainCost = null, bool separate = false)
        {
            this.terrainCost = terrainCost;
            if (!stock.Valid) throw new ArgumentOutOfRangeException(nameof(stock));
            initial = stock;
            stocks = separate ? new[] { stock, stock } : new[] { stock };
            balance = new long[3 * stocks.Length];
        }

        public LastGap PreviewSurface(int cell, int height, bool trench)
        {
            var next = LastGap.Load(map.Save());
            next.Publish(cell, height, trench);
            return next;
        }

        // A path forecast is a separate board with no workers or pending changes.
        // Never consume the live movement cache while drawing a preview.
        internal Construction Forecast(IEnumerable<(int cell, int height, bool trench)> changes, bool dry)
        {
            var copy = new Construction(default) { map = LastGap.Load(map.Save()) };
            if (dry) copy.map.Water = null;
            walls.CopyTo(copy.walls, 0);
            foreach (var (cell, height, trench) in changes)
                copy.map.Publish(cell, height, trench);
            return copy;
        }

        private static Goblin Idle(int cell) => new() { Cell = cell, Section = -1, NextCell = -1 };

        internal void Apply(WorkCommand command)
        {
            switch (command.Action)
            {
                case WorkAction.None: return;
                case WorkAction.Dismantle:
                    RemoveSupport(command.OrderId, false);
                    return;
                case WorkAction.Shares:
                    shares[0] = command.Resources;
                    shares[1] = command.Terrain;
                    shares[2] = command.Buildings;
                    Array.Clear(balance, 0, balance.Length);
                    return;
                case WorkAction.Block:
                case WorkAction.Open:
                    blocked[command.Cell] = command.Action == WorkAction.Block;
                    routes.Clear();
                    return;
                case WorkAction.Add:
                    Add(command);
                    return;
            }

            if (command.Action == WorkAction.Cancel) Earth?.Cancel(command.OrderId);
            foreach (var section in sections)
            {
                if (section.Order.OrderId != command.OrderId || section.Order.Village != command.Village || section.Closed)
                    continue;
                switch (command.Action)
                {
                    case WorkAction.Prioritize:
                        section.Order.Priority = command.Priority;
                        section.Order.Urgent = command.Urgent;
                        break;
                    case WorkAction.Pause: section.State = WorkState.Paused; break;
                    case WorkAction.Resume: section.State = WorkState.Waiting; break;
                    case WorkAction.Cancel:
                        stocks[section.Order.Village] += section.Reserved;
                        section.Reserved = default;
                        section.State = WorkState.Cancelled;
                        break;
                }
            }
        }

        private void Add(WorkCommand command)
        {
            // Resolve conflicting placements in command order, before reserving anything.
            if (sections.Any(s => s.Order.OrderId == command.OrderId &&
                (s.Order.Kind != command.Kind || (s.Closed && command.Kind != WorkKind.Terrain)))) return;
            if (command.Kind == WorkKind.Support)
            {
                if (sections.Any(s => s.Order.Kind == WorkKind.Support && !s.Removed && !s.Remnant &&
                    s.State != WorkState.Cancelled && SameEdge(s.Order, command.Cell, command.Foot))) return;
            }
            else if (command.Kind == WorkKind.Repair)
            {
                if (!TowerDamaged || RepairWood == 0 ||
                    sections.Any(s => !s.Closed && s.Order.Kind == WorkKind.Repair)) return;
            }
            else if (command.Kind != WorkKind.Delivery && command.Kind != WorkKind.Terrain)
            {
                foreach (var s in sections)
                {
                    if (s.Order.Cell != command.Cell || s.Order.Kind is WorkKind.Delivery or WorkKind.Repair ||
                        s.State == WorkState.Cancelled) continue;
                    if (command.Kind != WorkKind.TowerUpgrade) return;
                    if (s.Order.OrderId != command.OrderId && (!s.Closed || TowerUpgraded)) return;
                }
            }
            var section = new WorkSection { Order = command };
            // A confirmed shared order holds its materials even while both workers are busy.
            if (command.ReserveOnAdd && !Reserve(section, true)) return;
            sections.Add(section);
        }

        private WorkRoutes Routes(int index)
        {
            if (!routes.TryGetValue(index, out var tree))
                routes[index] = tree = new WorkRoutes(this, sections[index].Order);
            return tree;
        }

        // Test the whole bill first. A failed request never takes even one unit from a donor.
        private bool Reserve(WorkSection target, bool commit)
        {
            var need = target.Missing;
            if (need.Empty) return true;
            int village = target.Order.Village;
            var stock = stocks[village].Take(need);
            need -= stock;
            if (!need.Empty)
            {
                if (!target.Order.Urgent) return false;
                var donors = sections.Where(s => s.Order.Village == village && !s.Reserved.Empty && s.Order.Priority < target.Order.Priority)
                    .OrderBy(s => s.Order.Priority).ToArray();
                var remaining = need;
                foreach (var donor in donors) remaining -= donor.Reserved.Take(remaining);
                if (!remaining.Empty) return false;
                if (!commit) return true;
                foreach (var donor in donors)
                {
                    var take = donor.Reserved.Take(need);
                    if (take.Empty) continue;
                    donor.Reserved -= take;
                    target.Reserved += take;
                    need -= take;
                    Release(donor);
                    if (need.Empty) break;
                }
            }
            if (commit)
            {
                stocks[village] -= stock;
                target.Reserved += stock;
            }
            return true;
        }

        private void Release(WorkSection section)
        {
            for (int i = 0; i < workers.Length; i++)
                if (workers[i].Section >= 0 && sections[workers[i].Section] == section)
                    workers[i] = Idle(workers[i].Cell);
        }

        private bool Enabled(WorkSection s) =>
            !s.Closed && s.State != WorkState.Paused && shares[s.Order.Area] > 0;

        private static bool SameEdge(WorkCommand order, int a, int b) =>
            order.Cell == a && order.Foot == b || order.Cell == b && order.Foot == a;

        private static readonly int[] Offsets = { -LastGap.Width, -1, 1, LastGap.Width };

        // A completed section is the receipt for the stone even after demolition.
        public bool Loaded(WorkSection support)
        {
            if (Earth is not ISlopeOrders ground || support.Order.Kind != WorkKind.Support ||
                support.State != WorkState.Done || support.Removed) return false;
            var high = ground.Current(support.Order.Cell);
            int foot = ground.Current(support.Order.Foot).Height;
            return high.Height - foot > high.LimitAbove(foot);
        }

        public bool DamageSupport(int id) => RemoveSupport(id, true);

        private bool RemoveSupport(int id, bool damage)
        {
            var s = sections.Find(t => t.Order.Kind == WorkKind.Support && t.Order.OrderId == id &&
                t.State == WorkState.Done && !t.Removed);
            if (s == null) return false;
            if (Loaded(s))
            {
                if (!damage) return false;
                s.Remnant = true;
            }
            else s.Removed = true;
            return true;
        }

        // Check both raising the crest and cutting at the foot. A remnant or
        // natural cliff may retain its current load, but cannot take more.
        public WorkState? SlopeBlock(int cell, SoilProfile target, List<(int high,int foot)> missing = null)
        {
            if (Earth is not ISlopeOrders ground) return null;
            WorkState? block = null;
            foreach (int d in Offsets)
            {
                int other = cell + d;
                if (!Slopes.Neighbours(cell, other)) continue;
                var neighbour = ground.Current(other);
                bool raisingSide = target.Height >= neighbour.Height;
                int high = raisingSide ? cell : other, foot = raisingSide ? other : cell;
                var crest = raisingSide ? target : neighbour;
                int bottom = raisingSide ? neighbour.Height : target.Height;
                int rise = crest.Height - bottom;
                int limit = crest.LimitAbove(bottom);
                if (Slopes.Fits(rise, 4, limit)) continue;
                var old = ground.Current(high);
                int priorFoot = ground.Current(foot).Height;
                if (rise <= old.Height - priorFoot && limit >= old.LimitAbove(priorFoot)) continue;
                if (rise > limit + Slopes.Extra || !Slopes.Editable(high) || !Slopes.Editable(foot))
                {
                    block = WorkState.TooSteep;
                    continue;
                }
                if (!sections.Any(s => s.Order.Kind == WorkKind.Support && s.Order.Cell == high &&
                    s.Order.Foot == foot && s.State == WorkState.Done && !s.Removed && !s.Remnant))
                {
                    missing?.Add((high,foot));
                    block ??= WorkState.NeedsSupport;
                }
            }
            return block;
        }

        private WorkState? SlopeBlock(WorkSection s) =>
            s.Order.Kind == WorkKind.Terrain && Earth is ISlopeOrders ground
                ? SlopeBlock(s.Order.Cell, ground.Target(s.Order.OrderId, s.Order.Cell)) : null;

        private bool PreviousStagePending(int index)
        {
            var order = sections[index].Order;
            if (order.Kind != WorkKind.TowerUpgrade && order.Kind != WorkKind.Terrain) return false;
            for (int j = 0; j < index; j++)
                if (sections[j].Order.OrderId == order.OrderId && !sections[j].Closed)
                {
                    if (order.Kind == WorkKind.Terrain && Earth is ISlopeOrders &&
                        (SlopeBlock(sections[j]) != null || sections[j].State == WorkState.NoAccess)) continue;
                    return true;
                }
            return false;
        }

        internal IReadOnlyList<int> Tick()
        {
            // Revalidate all assignments before letting either goblin spend work or material.
            for (int i = 0; i < workers.Length; i++)
            {
                var w = workers[i];
                if (w.Section < 0) continue;
                var s = sections[w.Section];
                if (!Enabled(s) || SlopeBlock(s) != null || Routes(w.Section).Distance(w.Cell) == int.MaxValue)
                    workers[i] = Idle(w.Cell);
            }

            for (int i = 0; i < workers.Length; i++) Assign(i);
            List<int> completed = null;
            for (int i = 0; i < workers.Length; i++) Advance(i, ref completed);
            for (int i = 0; i < sections.Count; i++) UpdateState(i);
            return completed == null ? Array.Empty<int>() : completed.AsReadOnly();
        }

        private void Assign(int worker)
        {
            var w = workers[worker];
            var current = w.Section < 0 ? null : sections[w.Section];
            int best = -1;
            (bool urgent, long deficit, int priority, long wait, int proximity) rank = default;
            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                if (s.Order.Village != VillageOf(worker) || !Enabled(s) || SlopeBlock(s) != null || PreviousStagePending(i)) continue;
                var order = s.Order;
                // Normal assignments last a whole section. Urgent work can interrupt between ticks.
                if (current != null && (!order.Urgent ||
                    (current.Order.Urgent && current.Order.Priority >= order.Priority))) continue;
                int distance = Routes(i).Distance(w.Cell);
                if (distance == int.MaxValue || !Reserve(s, false)) continue;

                // Charge a provisional slot even on the way. Only actual work changes long-term credit.
                long deficit = balance[order.Village * 3 + order.Area] + shares[order.Area];
                foreach (var other in workers)
                    if (other.Section >= 0 && sections[other.Section].Order.Village == order.Village &&
                        sections[other.Section].Order.Area == order.Area)
                        deficit -= 100;
                var candidate = (order.Urgent, order.Urgent ? 0L : deficit, order.Priority, s.WaitSteps, -distance);
                if (best >= 0 && candidate.CompareTo(rank) <= 0) continue;
                best = i;
                rank = candidate;
            }
            if (best < 0) return;
            Reserve(sections[best], true);
            workers[worker] = Idle(w.Cell);
            workers[worker].Section = best;
        }

        private void Walk(ref Goblin w, int next)
        {
            int cost = ExitCost(w.Cell, next);
            if (next != w.NextCell)
                w.TravelLeft = cost;
            else if (w.EdgeCost > 0 && cost != w.EdgeCost)
                w.TravelLeft = (w.TravelLeft * cost + w.EdgeCost - 1) / w.EdgeCost;
            w.NextCell = next;
            w.EdgeCost = cost;
            w.TravelLeft -= Speed;
            if (w.TravelLeft > 0) return;
            w.Cell = next;
            w.NextCell = -1;
            w.TravelLeft = w.EdgeCost = 0;
        }

        private void Advance(int index, ref List<int> completed)
        {
            ref var w = ref workers[index];
            if (w.Section < 0)
            {
                int bank = Flooded(w.Cell) ? Bank(w.Cell, false) : -1;
                if (bank >= 0) Walk(ref w, bank);
                else w = Idle(w.Cell);
                return;
            }
            var s = sections[w.Section];
            // The other worker can change a neighbouring height in this very tick.
            if (SlopeBlock(s) != null) { w = Idle(w.Cell); return; }
            var route = Routes(w.Section);
            int distance = route.Distance(w.Cell);
            if (distance == int.MaxValue)
            {
                w = Idle(w.Cell);
                return;
            }
            if (distance > 0)
            {
                Walk(ref w, route.Next(w.Cell, w.NextCell, ExitCost));
                return;
            }

            w.NextCell = -1;
            w.TravelLeft = 0;
            var order = s.Order;
            if (s.Progress + 1 == order.WorkSteps)
            {
                if (order.Kind == WorkKind.Terrain && Earth != null)
                {
                    if (!Earth.TryConfirm(order.OrderId, order.Cell, out int height, out bool trench))
                    {
                        Apply(new WorkCommand { Action = WorkAction.Cancel, OrderId = order.OrderId, Village = order.Village });
                        for (int j = 0; j < workers.Length; j++)
                            if (workers[j].Section >= 0 && sections[workers[j].Section].Closed)
                                workers[j] = Idle(workers[j].Cell);
                        return;
                    }
                    map.Publish(order.Cell, height, trench, Earth as IWaterGround);
                    foreach (var support in sections)
                        if (support.Remnant && !Loaded(support)) support.Removed = true;
                }
                if (order.Kind == WorkKind.Repair)
                {
                    RepairWood--;
                    TowerDamaged = false;
                }
            }
            var before = s.Used;
            s.Progress++;
            s.Reserved -= s.Used - before;
            for (int i = 0; i < shares.Length; i++) balance[order.Village * 3 + i] += shares[i];
            balance[order.Village * 3 + order.Area] -= 100;
            if (s.Progress < order.WorkSteps) return;

            if (order.Kind == WorkKind.Wall) walls[order.Cell] = true;
            if (order.Kind == WorkKind.Trench &&
                (!map.Plan(order.Cell, Earthwork.Trench) || !map.Complete(order.Cell)))
                throw new InvalidOperationException("Invalid trench section.");
            if (order.Kind == WorkKind.Support)
                foreach (var old in sections)
                    if (old.Remnant && old.Order.Cell == order.Cell && old.Order.Foot == order.Foot)
                        old.Removed = true;
            s.State = WorkState.Done;
            (completed ??= new List<int>()).Add(w.Section);
            if (order.Kind is WorkKind.Wall or WorkKind.Trench or WorkKind.Terrain) routes.Clear();
            else routes.Remove(w.Section);
            Release(s);
        }

        private void UpdateState(int index)
        {
            var s = sections[index];
            if (s.Closed || s.State == WorkState.Paused) return;
            if (!Enabled(s)) { s.State = WorkState.Disabled; return; }
            if (SlopeBlock(s) is WorkState reason) { s.State = reason; return; }
            if (PreviousStagePending(index)) { s.State = WorkState.Waiting; return; }
            var tree = Routes(index);
            bool accessible = false, walking = false;
            for (int worker = 0; worker < workers.Length; worker++)
            {
                if (VillageOf(worker) != s.Order.Village) continue;
                var w = workers[worker];
                int distance = tree.Distance(w.Cell);
                accessible |= distance < int.MaxValue;
                if (w.Section != index) continue;
                if (distance == 0) { s.State = WorkState.Working; return; }
                walking = true;
            }
            if (walking) s.State = WorkState.Walking;
            else if (!accessible) s.State = WorkState.NoAccess;
            else if (!Reserve(s, false)) s.State = WorkState.MissingMaterials;
            else { s.State = WorkState.Waiting; s.WaitSteps++; }
        }

        public ConstructionSnapshot Capture() => new()
        {
            Version = Separate ? 2 : 1,
            AllyFree = Separate ? stocks[1] : default,
            Initial = initial,
            Free = Free,
            Sections = sections.Select(s => s.Copy()).ToArray(),
            Workers = (Goblin[])workers.Clone(),
            Shares = (int[])shares.Clone(),
            Balance = (long[])balance.Clone(),
            Blocked = (bool[])blocked.Clone(),
            Map = map.Save()
        };

        internal static Construction Restore(ConstructionSnapshot saved, Func<int, int, int> terrainCost = null, ITerrainOrders earth = null)
        {
            if (saved.Version is not (1 or 2) || !saved.AllyFree.Valid ||
                (!saved.Separate && !saved.AllyFree.Empty) || !saved.Initial.Valid || !saved.Free.Valid || saved.Sections == null ||
                saved.Workers?.Length != 2 || saved.Shares?.Length != 3 || saved.Balance?.Length != (saved.Separate ? 6 : 3) ||
                saved.Blocked?.Length != LastGap.Count || saved.Blocked[Home] || saved.Map == null ||
                saved.Shares.Any(x => x < 0) || saved.Shares.Sum(x => (long)x) != 100)
                throw new InvalidDataException("Invalid construction snapshot.");

            var board = new Construction(saved.Initial, terrainCost, saved.Separate) { map = LastGap.Load(saved.Map), Earth = earth };
            board.stocks[0] = saved.Free;
            if (saved.Separate) board.stocks[1] = saved.AllyFree;
            saved.Workers.CopyTo(board.workers, 0);
            saved.Shares.CopyTo(board.shares, 0);
            saved.Balance.CopyTo(board.balance, 0);
            saved.Blocked.CopyTo(board.blocked, 0);

            long[] stone = { saved.Free.Stone, saved.AllyFree.Stone };
            long[] wood = { saved.Free.Wood, saved.AllyFree.Wood };
            foreach (var s in saved.Sections)
            {
                if (s == null || (uint)s.Order.Village >= board.stocks.Length ||
                    s.Order.Action != WorkAction.Add || !s.Order.IsValid(terrainCost != null || earth != null) ||
                    (uint)s.State > (uint)WorkState.TooSteep || s.Progress < 0 || s.Progress > s.Order.WorkSteps ||
                    (s.Progress == s.Order.WorkSteps) != (s.State == WorkState.Done) ||
                    !s.Reserved.Valid || !s.Missing.Valid || (s.Closed && !s.Reserved.Empty))
                    throw new InvalidDataException("Invalid section or material balance.");
                stone[s.Order.Village] += (long)s.Used.Stone + s.Reserved.Stone;
                wood[s.Order.Village] += (long)s.Used.Wood + s.Reserved.Wood;
                board.sections.Add(s.Copy());
                if (s.State == WorkState.Done && s.Order.Kind == WorkKind.Wall) board.walls[s.Order.Cell] = true;
            }
            if (stone[0] != saved.Initial.Stone || wood[0] != saved.Initial.Wood || board.map.Remaining != 0 ||
                saved.Separate && (stone[1] != saved.Initial.Stone || wood[1] != saved.Initial.Wood))
                throw new InvalidDataException("Invalid construction totals.");

            for (int i = 0; i < board.workers.Length; i++)
            {
                var w = board.workers[i];
                if ((uint)w.Cell >= LastGap.Count || w.Section < -1 || w.Section >= board.sections.Count ||
                    (w.Section >= 0 && (board.sections[w.Section].Order.Village != board.VillageOf(i) ||
                        !board.Enabled(board.sections[w.Section]) ||
                        !board.sections[w.Section].Missing.Empty)) ||
                    (w.NextCell == -1 ? w.TravelLeft != 0 : (w.Section < 0 && !board.Flooded(w.Cell)) || w.TravelLeft <= 0 ||
                        (uint)w.NextCell >= LastGap.Count))
                    throw new InvalidDataException("Invalid goblin assignment.");
            }
            return board;
        }
    }
}
