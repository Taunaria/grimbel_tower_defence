using System;
using System.Linq;

namespace Grimbel.Simulation
{
    public enum WaveLevel { Feierabendgoblin, Baumeister, Obermiefmeister }
    public enum Raider { Foot, Climber, Newt, Captain }
    public enum Approach { West, South, North, East }
    public enum BossPhase { None, Rocks, Breach, Charge }

    // Times and quantities are simulation data. The renderer never draws random numbers.
    public readonly struct AttackGroup
    {
        public readonly Approach Side;
        public readonly Raider Role;
        public readonly int Count, Offset;
        public AttackGroup(Approach side, Raider role, int count, int offset)
        {
            if ((uint)side > 3 || (uint)role > 3 || count < 1 || offset < 0)
                throw new ArgumentOutOfRangeException();
            (Side, Role, Count, Offset) = (side, role, count, offset);
        }
    }

    public sealed class WavePlan
    {
        const int Second = SimulationTime.StepsPerSecond;
        public const int Version = 1;
        public readonly string Mission;
        public readonly WaveLevel Level;
        public readonly uint Seed;
        public readonly int Players, MinFlow, HoldTicks;
        public int WaveLimit => Mission == CampaignProgress.Mill ? 0 : rows.Length;
        public int Preparation => Second * (Level switch { WaveLevel.Feierabendgoblin => 180, WaveLevel.Baumeister => 120, _ => 75 });
        public int SupplyPercent => Level switch { WaveLevel.Feierabendgoblin => 130, WaveLevel.Baumeister => 100, _ => 80 };
        public int EnemyPercent => Level switch { WaveLevel.Feierabendgoblin => 75, WaveLevel.Baumeister => 100, _ => 130 };
        public int Supply(int amount) => amount < 0 ? throw new ArgumentOutOfRangeException(nameof(amount))
            : checked((int)(((long)amount * SupplyPercent + 50) / 100));
        public int BossWarning => Second * (8 - 2 * (int)Level);
        public int BossTargets => 1 + (int)Level;
        public int Interval => Second * (Mission == CampaignProgress.Blubbern ? 165 :
            Mission == CampaignProgress.Mill ? 190 : 200);

        static AttackGroup Foot(Approach side, int count, int delay = 0) =>
            new(side, Raider.Foot, count, delay * Second);
        static AttackGroup Climb(Approach side, int count, int delay = 0) =>
            new(side, Raider.Climber, count, delay * Second);
        static AttackGroup Swim(int count, int delay = 0) =>
            new(Approach.North, Raider.Newt, count, delay * Second);
        static AttackGroup Leader(Approach side) => new(side, Raider.Captain, 1, 0);

        const Approach W = Approach.West, S = Approach.South, E = Approach.East;
        static readonly AttackGroup[][] Village =
        {
            new[] { Foot(W, 4) },
            new[] { Foot(W, 4), Foot(W, 4, 12) },
            new[] { Foot(W, 5), Climb(W, 3, 5) },
            new[] { Foot(W, 6), Foot(S, 4), Climb(W, 2, 8) },
            new[] { Swim(4), Climb(W, 4), Foot(S, 4, 8) },
            new[] { Foot(W, 7), Climb(S, 4), Swim(4), Leader(W) }
        };
        static readonly AttackGroup[][] Mill =
        {
            new[] { Foot(S, 4), Foot(W, 4, 10) },
            new[] { Swim(4), Foot(W, 4) },
            new[] { Climb(W, 4), Foot(S, 6), Swim(2, 15) },
            new[] { Foot(W, 6), Swim(6, 8), Foot(S, 4) },
            new[] { Swim(6), Climb(S, 5), Foot(W, 4), Leader(W) }
        };
        static readonly AttackGroup[][] Dam =
        {
            new[] { Foot(E, 4), Foot(S, 4, 10) },
            new[] { Foot(W, 6), Swim(6) },
            new[] { Climb(W, 6), Foot(E, 6, 7) },
            new[] { Swim(4), Foot(S, 4), Foot(W, 4) },
            new[] { Foot(E, 7), Swim(4), Climb(W, 4), Leader(E) },
            new[] { Foot(S, 8), Climb(E, 4), Swim(4, 12) },
            new[] { Climb(W, 8), Foot(E, 8) },
            new[] { Swim(6), Foot(W, 6), Foot(S, 4) },
            new[] { Foot(S, 8), Swim(4), Climb(E, 7), Leader(S) },
            new[] { Climb(W, 4), Swim(4), Foot(S, 6), Foot(E, 6) },
            new[] { Foot(E, 6), Foot(S, 6), Swim(4, 8), Climb(W, 4, 8) },
            new[] { Foot(W, 7), Swim(6), Foot(E, 6), Climb(S, 4), Leader(E) }
        };

        readonly AttackGroup[][] rows;
        public WavePlan(string mission, WaveLevel level, uint seed, int players,
            int minFlow = 3, int holdSeconds = 15)
        {
            if ((uint)level > 2 || players < 1 || players > 2 || minFlow < 1 || holdSeconds < 1)
                throw new ArgumentOutOfRangeException();
            (Mission, Level, Seed, Players, MinFlow) = (mission, level, seed, players, minFlow);
            HoldTicks = checked(holdSeconds * Second);
            rows = mission switch
            {
                CampaignProgress.Blubbern => Village,
                CampaignProgress.Mill => Mill,
                CampaignProgress.Finale => Dam,
                _ => throw new ArgumentException("Unknown campaign mission.", nameof(mission))
            };
        }

        public BossPhase PhaseAt(int wave) => Mission != CampaignProgress.Finale || wave < 1 ? BossPhase.None :
            wave <= 5 ? BossPhase.Rocks : wave <= 9 ? BossPhase.Breach : BossPhase.Charge;

        // Count distinct deployable workers across settlements, including busy workers.
        // Freeze at announcement. Sharing the same two workers does not double the army.
        public AttackGroup[] Preview(int wave, int workers)
        {
            if (wave < 1 || (WaveLimit > 0 && wave > WaveLimit) || workers < 0)
                throw new ArgumentOutOfRangeException();
            int team = Players == 1 ? 100 : 90 + 10 * Math.Min(workers, 6);
            int index = (wave - 1) % rows.Length;
            var row = rows[index];
            var result = new AttackGroup[row.Length];
            int total = row.Sum(g => g.Count);
            int remaining = (total * EnemyPercent * team + 5000) / 10000;
            // Keep each authored role, allocate rounding remainders across groups.
            int regular = total - row.Count(g => g.Role == Raider.Captain);
            remaining -= total - regular;
            int groups = row.Count(g => g.Role != Raider.Captain);
            uint state = unchecked(Seed ^ (uint)wave * 2654435761u);
            for (int i = 0; i < row.Length; i++)
            {
                var g = row[i];
                if (g.Role == Raider.Captain) { result[i] = g; continue; }
                groups--;
                int count = Math.Max(1, Math.Min(remaining - groups,
                    (g.Count * remaining + regular / 2) / regular));
                remaining -= count;
                regular -= g.Count;
                state = unchecked(1664525u * state + 1013904223u);
                int delay = g.Offset;
                if (delay > 0)
                {
                    if (Level == WaveLevel.Feierabendgoblin) delay += 5 * Second;
                    else if (Level == WaveLevel.Baumeister) delay += (int)(state >> 29) * Second;
                    else delay = wave == 2 && Mission == CampaignProgress.Blubbern ? 4 * Second : 0;
                }
                result[i] = new AttackGroup(g.Side, g.Role, count, delay);
            }
            return result;
        }

        public void ValidateMap(IWaveMap map)
        {
            for (int i = 0; i < rows.Length; i++)
                foreach (var group in rows[i])
                {
                    int start = map.Entrance(group.Side);
                    if (start < 0 || start == map.Goal || map.Next(group.Role, start, map.Goal, -1).cell < 0)
                        throw new ArgumentException($"Wave {i + 1}: unreachable {group.Side} / {group.Role}.");
                }
        }
    }
}
