using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Grimbel.Simulation
{
    // Map owners provide a complete reachable route, not merely a free adjacent tile.
    // The entrance cell stays stable even when its exit becomes impassable.
    public interface IWaveMap
    {
        string Version { get; }
        int Goal { get; }
        int Entrance(Approach side);
        (int cell, int ticks) Next(Raider role, int from, int destination, int previous);
    }

    [Serializable]
    public struct WaveUnit
    {
        public int Id, Health, Cell, Next, Travel, Duration, Blocked;
        public Raider Role;
        public Approach Side;
        public bool Returning;
    }

    [Serializable]
    public struct WaveQueue
    {
        public int Remaining, Blocked;
        public long Due;
    }

    [Serializable]
    public sealed class WaveSave
    {
        public int Version, Players, MinFlow, HoldSeconds, Workers, Wave, Life, FlowTicks, LastId, Repelled;
        public string Mission, Map;
        public uint Seed;
        public long Tick, Start;
        public bool Paused, Cleared, BossFled;
        public WaveLevel Level;
        public BossPhase Phase;
        public MissionPhase State;
        public WaveUnit[] Units;
        public WaveQueue[] Queues;
    }

    public sealed class CampaignWaves
    {
        const int Second = SimulationTime.StepsPerSecond;
        public const int WaitLimit = 10 * Second;
        readonly IWaveMap map;
        readonly List<WaveUnit> units = new();
        WaveQueue[] queues;
        int lastId, workers;
        bool cleared, bossFled;

        public WavePlan Plan { get; }
        public long Tick { get; private set; }
        public long Start { get; private set; }
        public bool Paused { get; set; } = true;
        public int Wave { get; private set; }
        public int Life { get; private set; }
        public int FlowTicks { get; private set; }
        public int Repelled { get; private set; }
        public MissionPhase State { get; private set; }
        public bool Finished => State is MissionPhase.Victory or MissionPhase.Defeat;
        public BossPhase Phase { get; private set; }
        public event Action<BossPhase> PhaseStarted;
        public IReadOnlyList<WaveUnit> Units { get; }
        public IReadOnlyList<AttackGroup> Groups { get; private set; }
        public WaveQueue Queue(int index) => queues[index];

        public CampaignWaves(WavePlan plan, IWaveMap map, int availableWorkers, int life)
        {
            if (life <= 0) throw new ArgumentOutOfRangeException(nameof(life));
            Plan = plan;
            this.map = map;
            plan.ValidateMap(map);
            Units = units.AsReadOnly();
            Life = life;
            Announce(availableWorkers, plan.Preparation);
        }

        void Announce(int capacity, long start)
        {
            workers = capacity;
            Groups = Array.AsReadOnly(Plan.Preview(++Wave, workers));
            Start = start;
            queues = Groups.Select(g => new WaveQueue { Remaining = g.Count, Due = start + g.Offset }).ToArray();
            State = Wave == 1 ? MissionPhase.Building : MissionPhase.Recovery;
        }

        // One call per authoritative simulation step. Objectives are sampled after
        // terrain/construction updates. A lethal hit beats success on the same step.
        public void Step(int availableWorkers, int flow = 0, bool filled = false,
            bool grummsFled = false, int externalDamage = 0)
        {
            if (Paused || Finished) return;
            if (availableWorkers < 0 || externalDamage < 0) throw new ArgumentOutOfRangeException();
            Tick++;
            Life = Math.Max(0, Life - externalDamage);
            if (Life == 0) { State = MissionPhase.Defeat; return; }
            bossFled |= grummsFled;
            if (Plan.Mission == CampaignProgress.Mill)
                FlowTicks = flow >= Plan.MinFlow ? FlowTicks + 1 : 0;
            MoveUnits();
            if (Life == 0) { State = MissionPhase.Defeat; return; }
            if (FlowTicks >= Plan.HoldTicks) { State = MissionPhase.Victory; return; }
            if (!cleared && Tick >= Start)
            {
                if (State != MissionPhase.Attack)
                {
                    State = MissionPhase.Attack;
                    var phase = Plan.PhaseAt(Wave);
                    if (phase != Phase)
                    {
                        Phase = phase;
                        PhaseStarted?.Invoke(phase);
                    }
                }
                bool pending = false;
                for (int i = 0; i < queues.Length; i++)
                {
                    Dispatch(Groups[i], ref queues[i]);
                    pending |= queues[i].Remaining > 0;
                }
                if (!pending && !units.Any(u => !u.Returning))
                {
                    if (Wave == Plan.WaveLimit)
                    {
                        cleared = true;
                        State = MissionPhase.Recovery;
                    }
                    else Announce(availableWorkers, Math.Max(Start + Plan.Interval, Tick + 30 * Second));
                }
            }
            if (cleared && (Plan.Mission == CampaignProgress.Blubbern || filled && bossFled))
                State = MissionPhase.Victory;
        }

        void Dispatch(AttackGroup group, ref WaveQueue q)
        {
            if (q.Remaining == 0 || Tick < q.Due) return;
            int entrance = map.Entrance(group.Side);
            var route = map.Next(group.Role, entrance, map.Goal, -1);
            if (route.cell < 0)
            {
                // #528. Check for a reopened route before counting the last blocked tick.
                if (++q.Blocked == WaitLimit)
                {
                    Repelled++;
                    q.Remaining = 0;
                }
                return;
            }
            q.Blocked = 0;
            q.Remaining--;
            q.Due = Tick + 5;
            units.Add(new WaveUnit
            {
                Id = ++lastId, Cell = entrance, Next = route.cell, Duration = route.ticks,
                Health = group.Role == Raider.Captain ? 12 : 4, Role = group.Role, Side = group.Side
            });
        }

        void MoveUnits()
        {
            // Stable ID order, even when two attackers arrive together.
            for (int i = 0; i < units.Count && Life > 0; i++)
            {
                var u = units[i];
                int target = u.Returning ? map.Entrance(u.Side) : map.Goal;
                if (u.Cell == target)
                {
                    if (u.Returning) { units.RemoveAt(i--); continue; }
                    Life--;
                    Retreat(ref u);
                }
                else
                {
                    var route = map.Next(u.Role, u.Cell, target, u.Next);
                    if (route.cell < 0)
                    {
                        u.Next = -1;
                        u.Travel = 0;
                        if (!u.Returning && ++u.Blocked >= WaitLimit) Retreat(ref u);
                    }
                    else
                    {
                        u.Blocked = 0;
                        if (route.cell != u.Next) u.Travel = 0;
                        else if (route.ticks != u.Duration)
                            u.Travel = (int)((long)u.Travel * route.ticks / u.Duration);
                        u.Next = route.cell;
                        u.Duration = route.ticks;
                        if (++u.Travel >= u.Duration)
                        {
                            u.Cell = u.Next;
                            u.Next = -1;
                            u.Travel = 0;
                        }
                    }
                }
                units[i] = u;
            }
        }

        static void Retreat(ref WaveUnit u)
        {
            u.Returning = true;
            u.Travel = 0;
            u.Next = -1;
        }

        public bool Hit(int id, int damage)
        {
            if (Finished || Paused || damage < 1) return false;
            int index = units.FindIndex(u => u.Id == id && !u.Returning);
            if (index < 0) return false;
            var unit = units[index];
            unit.Health -= unit.Role == Raider.Captain ? Math.Max(1, damage / 2) : damage;
            if (unit.Health <= 0) units.RemoveAt(index);
            else units[index] = unit;
            return true;
        }

        public WaveSave Capture() => new()
        {
            Version = WavePlan.Version, Mission = Plan.Mission, Map = map.Version,
            Level = Plan.Level, Seed = Plan.Seed, Players = Plan.Players, Workers = workers,
            MinFlow = Plan.MinFlow, HoldSeconds = Plan.HoldTicks / Second,
            Wave = Wave, Tick = Tick, Start = Start, Life = Life, FlowTicks = FlowTicks,
            LastId = lastId, Repelled = Repelled, Phase = Phase, State = State,
            Paused = Paused, Cleared = cleared, BossFled = bossFled,
            Units = units.ToArray(), Queues = (WaveQueue[])queues.Clone()
        };

        // Restore the caller's terrain separately. A map blocked mid-wave is valid.
        CampaignWaves(WaveSave s, IWaveMap map)
        {
            this.map = map;
            Plan = new WavePlan(s.Mission, s.Level, s.Seed, s.Players, s.MinFlow, s.HoldSeconds);
            workers = s.Workers;
            Groups = Array.AsReadOnly(Plan.Preview(s.Wave, workers));
            if (s.Queues == null || s.Queues.Length != Groups.Count || s.Units == null ||
                s.Tick < 0 || s.Start < 0 || s.Life < 0 || (s.Life == 0) != (s.State == MissionPhase.Defeat) ||
                s.FlowTicks < 0 || s.FlowTicks > Plan.HoldTicks || s.Cleared && s.Wave != Plan.WaveLimit ||
                s.Units.Any(u => u.Id < 1 || u.Id > s.LastId || u.Cell < 0 || u.Health <= 0 ||
                    (uint)u.Role > 3 || (uint)u.Side > 3 || u.Next < -1 ||
                    u.Travel < 0 || (u.Next >= 0 && u.Travel >= u.Duration)) ||
                s.Units.Select(u => u.Id).Distinct().Count() != s.Units.Length)
                throw new InvalidDataException("Invalid wave state.");
            for (int i = 0; i < s.Queues.Length; i++)
            {
                var q = s.Queues[i];
                if ((uint)q.Remaining > Groups[i].Count || (uint)q.Blocked > WaitLimit ||
                    q.Due < s.Start + Groups[i].Offset || q.Remaining > 0 && q.Blocked == WaitLimit)
                    throw new InvalidDataException("Invalid group queue.");
            }
            Wave = s.Wave; Tick = s.Tick; Start = s.Start; Life = s.Life;
            FlowTicks = s.FlowTicks; lastId = s.LastId; Repelled = s.Repelled;
            Phase = s.Phase; State = s.State; Paused = s.Paused;
            cleared = s.Cleared; bossFled = s.BossFled;
            units.AddRange(s.Units);
            Units = units.AsReadOnly();
            queues = (WaveQueue[])s.Queues.Clone();
        }

        public static CampaignWaves Restore(WaveSave save, IWaveMap map)
        {
            if (save == null || save.Version != WavePlan.Version || save.Map != map.Version)
                throw new InvalidDataException("Incompatible wave map or rules.");
            return new CampaignWaves(save, map);
        }
    }
}
