using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    public enum MissionPhase { Planning, Building, Attack, Recovery, Victory, Defeat }
    public enum AttackerKind { Walker, Climber }

    [Serializable]
    public sealed class MissionRules
    {
        public int BuildSeconds = 45;
        public WadingRules Wading = WadingRules.Standard;
        // Zero keeps ordinary missions dry. The trial starts filled and freezes once.
        public const int FrostStep = 26;
        public int ThawStep;
        public int RecoverySeconds = 5;
        public int CauldronHealth = 3;
        public int AttackerHealth = 5;
        public int ShotInterval = 4;
        public int ShotDamage = 1;
        public int UpgradedDamage = 3;

        internal bool Valid => Wading.Valid && (ThawStep == 0 || ThawStep > FrostStep) && BuildSeconds > 0 && RecoverySeconds > 0 && CauldronHealth > 0 &&
            AttackerHealth > 0 && ShotInterval > 0 && ShotDamage > 0 && UpgradedDamage > ShotDamage;
        internal MissionRules Copy() => (MissionRules)MemberwiseClone();
    }

    [Serializable]
    public struct Attacker
    {
        public AttackerKind Kind;
        public int Cell, NextCell, TravelSpent, Health;
        public int EdgeCost, BlockedTicks;
        public bool Struck, Returning, Returned, ReturnBlocked;
        public bool Active => Health > 0 && !Struck && !Returning;
        public bool OnMap => Active || Returning && !Returned;
    }

    [Serializable]
    public sealed class MissionSnapshot
    {
        public MissionRules Rules;
        public MissionPhase Phase;
        public long PhaseStart;
        public int Wave, Cauldron, Cooldown;
        public Attacker[] Attackers;
        public PlanCommand[] Commands;
    }

    // One result per logical step, even when a frame spans several phase changes.
    public readonly struct MissionStep
    {
        public MissionPhase Phase { get; }
        public int Wave { get; }
        public int Cauldron { get; }
        public int ShotTarget { get; }
        public IReadOnlyList<Attacker> Attackers { get; }

        internal MissionStep(LastGapMission mission, int target, Attacker[] attackers)
        {
            Phase = mission.Phase;
            Wave = mission.Wave;
            Cauldron = mission.Cauldron;
            ShotTarget = target;
            Attackers = (Attacker[])attackers.Clone();
        }
    }

    public sealed class LastGapMission
    {
        public const string Version = "last-gap-1";
        private const int Speed = 2;
        private readonly Construction board;
        private readonly MissionRules rules;
        private readonly List<PlanCommand> commands = new();
        private Attacker[] attackers = Array.Empty<Attacker>();
        private WorkRoutes walking, climbing, walkHome, climbHome;
        public bool ReturnBlocked => attackers.Any(a => a.ReturnBlocked);
        public bool WaitingForPath => attackers.Any(a => a.Active && a.BlockedTicks > 0);
        private int cooldown;

        public MissionRules Rules => rules.Copy();
        public MissionPhase Phase { get; private set; }
        public long PhaseStart { get; private set; }
        public int Wave { get; private set; }
        public int Cauldron { get; private set; }
        public bool Finished => Phase == MissionPhase.Victory || Phase == MissionPhase.Defeat;

        internal LastGapMission(Construction board, MissionRules rules)
        {
            if (!rules.Valid) throw new ArgumentOutOfRangeException(nameof(rules));
            this.board = board;
            this.rules = rules.Copy();
            if (board.Water != null) board.Water.Rules = rules.Wading;
            Cauldron = rules.CauldronHealth;
        }

        // Access overrides belong to the construction sandbox. Keep the bypass open.
        internal static bool Allows(WorkCommand work) =>
            work.Action != WorkAction.Block && work.Action != WorkAction.Open &&
            (work.Action != WorkAction.Add || work.Kind != WorkKind.Wall || work.Cell == Gap);

        private WorkRoutes Routes(AttackerKind kind) => kind == AttackerKind.Climber
            ? climbing ??= new WorkRoutes(board, true)
            : walking ??= new WorkRoutes(board, false);

        public LastGapMission Forecast(IEnumerable<(int cell, int height, bool trench)> changes, bool dry = false)
        {
            if (board.Earth == null) throw new InvalidOperationException("Ground mission required.");
            return new LastGapMission(board.Forecast(changes, dry), rules);
        }

        public int NextCell(int cell, AttackerKind kind)
        {
            if ((uint)cell >= Count) throw new ArgumentOutOfRangeException(nameof(cell));
            var tree = Routes(kind);
            return cell == Goal || tree.Distance(cell) == int.MaxValue ? -1 : tree.Next(cell);
        }

        internal void UpdateWeather(long step)
        {
            if (rules.ThawStep == 0) return;
            var phase = step < MissionRules.FrostStep ? Crossing.Water :
                step < rules.ThawStep ? Crossing.Ice : Crossing.Thawed;
            if (board.CrossingState == phase) return;
            board.SetCrossing(phase);
            walking = climbing = null;
        }

        internal MissionStep Tick(long step, List<PlanCommand> changes, bool routesChanged)
        {
            if (changes != null) commands.AddRange(changes);
            if (routesChanged) walking = climbing = walkHome = climbHome = null;
            for (int i = 0; i < attackers.Length; i++)
                if (attackers[i].Returning && !attackers[i].Returned) Return(ref attackers[i]);
            if (cooldown > 0) cooldown--;
            int target = -1;
            if (Phase == MissionPhase.Planning) Phase = MissionPhase.Building;
            long elapsed = step - PhaseStart;
            if ((Phase == MissionPhase.Building && elapsed >= (long)rules.BuildSeconds * SimulationTime.StepsPerSecond) ||
                (Phase == MissionPhase.Recovery && elapsed >= (long)rules.RecoverySeconds * SimulationTime.StepsPerSecond))
            {
                Wave++;
                Phase = MissionPhase.Attack;
                PhaseStart = step;
                // Keep the first walker outside the two attack slots on retreat.
                if (Wave == 1) attackers = new[] { Spawn(AttackerKind.Walker) };
                else
                {
                    var previous = attackers[0];
                    attackers = previous.Returning && !previous.Returned
                        ? new[] { Spawn(AttackerKind.Walker), Spawn(AttackerKind.Climber), previous }
                        : new[] { Spawn(AttackerKind.Walker), Spawn(AttackerKind.Climber) };
                }
            }
            else if (Phase == MissionPhase.Attack)
            {
                for (int i = 0; i < attackers.Length && Cauldron > 0; i++)
                    if (attackers[i].Active) MoveOrStrike(ref attackers[i]);

                if (Cauldron > 0 && cooldown == 0) target = Fire();
                if (Cauldron == 0 || !attackers.Any(a => a.Active))
                {
                    PhaseStart = step;
                    Phase = Cauldron == 0 ? MissionPhase.Defeat :
                        Wave == 2 ? MissionPhase.Victory : MissionPhase.Recovery;
                    if (Phase == MissionPhase.Recovery && board.RepairWood > 0)
                        board.TowerDamaged = true;
                }
            }
            return new MissionStep(this, target, attackers);
        }

        private Attacker Spawn(AttackerKind kind) => new()
        {
            Kind = kind, Cell = Entrance, NextCell = -1, Health = rules.AttackerHealth
        };

        private void MoveOrStrike(ref Attacker unit)
        {
            // Entering the village isn't a hit. Each survivor attacks once on the next step.
            if (unit.Cell == Goal)
            {
                unit.Struck = true;
                Cauldron--;
                return;
            }

            var tree = Routes(unit.Kind);
            if (tree.Distance(unit.Cell) == int.MaxValue)
            {
                if (++unit.BlockedTicks >= rules.Wading.RetreatTicks)
                {
                    unit.Returning = true;
                    Return(ref unit);
                }
                else EscapeOrWait(ref unit);
                return;
            }
            unit.BlockedTicks = 0;
            Follow(ref unit, tree);
        }

        private void Return(ref Attacker unit)
        {
            if (unit.Cell != Entrance)
            {
                var tree = unit.Kind == AttackerKind.Climber
                    ? climbHome ??= new WorkRoutes(board, true, Entrance)
                    : walkHome ??= new WorkRoutes(board, false, Entrance);
                unit.ReturnBlocked = tree.Distance(unit.Cell) == int.MaxValue;
                if (unit.ReturnBlocked) EscapeOrWait(ref unit);
                else Follow(ref unit, tree);
            }
            unit.Returned = unit.Cell == Entrance;
            if (unit.Returned)
            {
                unit.ReturnBlocked = false;
                unit.NextCell = -1;
                unit.TravelSpent = unit.EdgeCost = 0;
            }
        }

        private void EscapeOrWait(ref Attacker unit)
        {
            if (board.Flooded(unit.Cell))
            {
                int bank = board.Bank(unit.Cell, unit.Kind == AttackerKind.Climber);
                if (bank >= 0)
                {
                    Move(ref unit, bank, unit.Kind == AttackerKind.Climber ?
                        board.ClimbCost(unit.Cell, bank) : board.ExitCost(unit.Cell, bank));
                    return;
                }
            }
            unit.NextCell = -1;
            unit.TravelSpent = unit.EdgeCost = 0;
        }

        private void Follow(ref Attacker unit, WorkRoutes tree)
        {
            int next = tree.Next(unit.Cell, unit.NextCell,
                unit.Kind == AttackerKind.Climber ? board.ClimbCost : board.ExitCost);
            Move(ref unit, next, tree.Distance(unit.Cell) - tree.Distance(next));
        }

        private static void Move(ref Attacker unit, int next, int cost)
        {
            if (unit.NextCell != next) unit.TravelSpent = 0;
            else if (unit.EdgeCost > 0 && unit.EdgeCost != cost)
                unit.TravelSpent = unit.TravelSpent * cost / unit.EdgeCost;
            unit.NextCell = next;
            unit.EdgeCost = cost;
            unit.TravelSpent += Speed;
            if (unit.TravelSpent < cost) return;
            unit.Cell = next;
            unit.NextCell = -1;
            unit.TravelSpent = unit.EdgeCost = 0;
        }

        private int Fire()
        {
            // Stable spawn order breaks ties in range of the permanently staffed tower.
            for (int i = 0; i < attackers.Length; i++)
            {
                ref var unit = ref attackers[i];
                int dx = unit.Cell % Width - Tower % Width, dz = unit.Cell / Width - Tower / Width;
                if (!unit.Active || dx * dx + dz * dz > 10) continue;
                int damage = board.TowerUpgraded ? rules.UpgradedDamage : rules.ShotDamage;
                unit.Health = Math.Max(0, unit.Health - damage);
                cooldown = rules.ShotInterval;
                return i;
            }
            return -1;
        }

        public MissionSnapshot Capture() => new()
        {
            Rules = Rules, Phase = Phase, PhaseStart = PhaseStart, Wave = Wave,
            Cauldron = Cauldron, Cooldown = cooldown, Attackers = (Attacker[])attackers.Clone(),
            Commands = commands.ToArray()
        };

        internal static LastGapMission Restore(Construction board, MissionSnapshot saved, long step)
        {
            // Unity deserializes missing value types in older saves as zero.
            if (saved.Rules != null && saved.Rules.Wading.Equals(default(WadingRules)))
                saved.Rules.Wading = WadingRules.Standard;
            if (saved.Rules == null || !saved.Rules.Valid || saved.Commands == null ||
                (uint)saved.Phase > (uint)MissionPhase.Defeat || saved.PhaseStart < 0 || saved.PhaseStart > step ||
                (saved.Phase == MissionPhase.Planning) != (step == 0) ||
                saved.Cauldron < 0 || saved.Cauldron > saved.Rules.CauldronHealth ||
                (saved.Cauldron == 0) != (saved.Phase == MissionPhase.Defeat) ||
                saved.Cooldown < 0 || saved.Cooldown > saved.Rules.ShotInterval ||
                (uint)saved.Wave > 2 || (saved.Attackers?.Length != saved.Wave &&
                    !(saved.Wave == 2 && saved.Attackers?.Length == 3 && saved.Attackers[2].Returning)) ||
                (saved.Wave == 0) != (saved.Phase is MissionPhase.Planning or MissionPhase.Building) ||
                saved.Phase == MissionPhase.Victory && saved.Wave != 2 ||
                saved.Phase == MissionPhase.Recovery && saved.Wave != 1)
                throw new InvalidDataException("Invalid wave or mission state.");

            for (int i = 0; i < saved.Attackers.Length; i++)
            {
                var a = saved.Attackers[i];
                if (a.Kind != (i == 1 ? AttackerKind.Climber : AttackerKind.Walker) ||
                    (uint)a.Cell >= Count || a.NextCell < -1 || a.NextCell >= Count ||
                    a.EdgeCost < 0 || a.EdgeCost > 10100 || a.BlockedTicks < 0 ||
                    a.BlockedTicks > saved.Rules.Wading.RetreatTicks ||
                    a.Returning && (a.Struck || a.Health <= 0 || a.Returned != (a.Cell == Entrance)) ||
                    (a.Returned || a.ReturnBlocked) && !a.Returning ||
                    a.TravelSpent < 0 || (a.NextCell == -1) != (a.TravelSpent == 0) ||
                    a.Health < 0 || a.Health > saved.Rules.AttackerHealth || a.Struck && a.Cell != Goal)
                    throw new InvalidDataException("Invalid attacker.");
            }

            var mission = new LastGapMission(board, saved.Rules)
            {
                Phase = saved.Phase, PhaseStart = saved.PhaseStart, Wave = saved.Wave,
                Cauldron = saved.Cauldron, cooldown = saved.Cooldown,
                attackers = (Attacker[])saved.Attackers.Clone()
            };
            if (saved.Rules.ThawStep != 0 && (!board.IsTrench(Gap) || board.IsWall(Gap)))
                throw new InvalidDataException("Weather trial requires an open trench.");
            mission.UpdateWeather(step);
            PlanCommand previous = default;
            foreach (var command in saved.Commands)
            {
                if (command.Step > step || command.Step < previous.Step ||
                    command.Step == previous.Step && command.Order <= previous.Order)
                    throw new InvalidDataException("Invalid mission command order.");
                mission.commands.Add(command);
                previous = command;
            }
            return mission;
        }
    }
}
