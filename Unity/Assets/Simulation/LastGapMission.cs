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
        // Zero keeps ordinary missions dry. The trial starts filled and freezes once.
        public const int FrostStep = 26;
        public int ThawStep;
        public int RecoverySeconds = 5;
        public int CauldronHealth = 3;
        public int AttackerHealth = 5;
        public int ShotInterval = 4;
        public int ShotDamage = 1;
        public int UpgradedDamage = 3;

        internal bool Valid => (ThawStep == 0 || ThawStep > FrostStep) && BuildSeconds > 0 && RecoverySeconds > 0 && CauldronHealth > 0 &&
            AttackerHealth > 0 && ShotInterval > 0 && ShotDamage > 0 && UpgradedDamage > ShotDamage;
        internal MissionRules Copy() => (MissionRules)MemberwiseClone();
    }

    [Serializable]
    public struct Attacker
    {
        public AttackerKind Kind;
        public int Cell, NextCell, TravelSpent, Health;
        public bool Struck;
        public bool Active => Health > 0 && !Struck;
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
        private WorkRoutes walking, climbing;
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
            Cauldron = rules.CauldronHealth;
        }

        // Access overrides belong to the construction sandbox. Keep the bypass open.
        internal static bool Allows(WorkCommand work) =>
            work.Action != WorkAction.Block && work.Action != WorkAction.Open &&
            (work.Action != WorkAction.Add || work.Kind != WorkKind.Wall || work.Cell == Gap);

        private WorkRoutes Routes(AttackerKind kind) => kind == AttackerKind.Climber
            ? climbing ??= new WorkRoutes(board, true)
            : walking ??= new WorkRoutes(board, false);

        public LastGapMission Forecast(IEnumerable<(int cell, int height, bool trench)> changes)
        {
            if (board.Earth == null) throw new InvalidOperationException("Ground mission required.");
            return new LastGapMission(board.Forecast(changes), rules);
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

        internal MissionStep Tick(long step, List<PlanCommand> changes, bool completed)
        {
            if (changes != null) commands.AddRange(changes);
            if (completed) walking = climbing = null;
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
                attackers = Wave == 1
                    ? new[] { Spawn(AttackerKind.Walker) }
                    : new[] { Spawn(AttackerKind.Walker), Spawn(AttackerKind.Climber) };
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

            int next = NextCell(unit.Cell, unit.Kind);
            if (unit.NextCell != next)
            {
                unit.NextCell = next;
                unit.TravelSpent = 0;
            }
            if (next < 0) return;
            var tree = Routes(unit.Kind);
            int cost = tree.Distance(unit.Cell) - tree.Distance(next);
            unit.TravelSpent += Speed;
            if (unit.TravelSpent < cost) return;
            unit.Cell = next;
            unit.NextCell = -1;
            unit.TravelSpent = 0;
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
            if (saved.Rules == null || !saved.Rules.Valid || saved.Commands == null ||
                (uint)saved.Phase > (uint)MissionPhase.Defeat || saved.PhaseStart < 0 || saved.PhaseStart > step ||
                (saved.Phase == MissionPhase.Planning) != (step == 0) ||
                saved.Cauldron < 0 || saved.Cauldron > saved.Rules.CauldronHealth ||
                (saved.Cauldron == 0) != (saved.Phase == MissionPhase.Defeat) ||
                saved.Cooldown < 0 || saved.Cooldown > saved.Rules.ShotInterval ||
                (uint)saved.Wave > 2 || saved.Attackers?.Length != saved.Wave ||
                (saved.Wave == 0) != (saved.Phase is MissionPhase.Planning or MissionPhase.Building) ||
                saved.Phase == MissionPhase.Victory && saved.Wave != 2 ||
                saved.Phase == MissionPhase.Recovery && saved.Wave != 1)
                throw new InvalidDataException("Invalid wave or mission state.");

            for (int i = 0; i < saved.Attackers.Length; i++)
            {
                var a = saved.Attackers[i];
                if (a.Kind != (i == 0 ? AttackerKind.Walker : AttackerKind.Climber) ||
                    (uint)a.Cell >= Count || a.NextCell < -1 || a.NextCell >= Count ||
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
