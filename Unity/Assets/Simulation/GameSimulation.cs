using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Grimbel.Simulation
{
    public readonly struct StepCompleted
    {
        public long Step { get; }
        public uint RandomValue { get; }
        public IReadOnlyList<PlanCommand> PlanChanges { get; }
        // Stable indices into ConstructionSnapshot.Sections, including across save/load.
        public IReadOnlyList<int> CompletedSections { get; }

        internal StepCompleted(long step, uint randomValue, IReadOnlyList<PlanCommand> changes,
            IReadOnlyList<int> completedSections)
        {
            Step = step;
            RandomValue = randomValue;
            PlanChanges = changes;
            CompletedSections = completedSections;
        }
    }

    public sealed class GameSimulation
    {
        private static readonly long StepTicks = SimulationTime.StepDuration.Ticks;
        private readonly SortedDictionary<string, PlanCommand> plans = new(StringComparer.Ordinal);
        private readonly SortedSet<PlanCommand> pending = new(Comparer<PlanCommand>.Create(
            (a, b) => a.Step != b.Step ? a.Step.CompareTo(b.Step) : a.Order.CompareTo(b.Order)));

        private long remainingTicks;
        private uint randomState;

        public string MapId { get; }
        public string RuleVersion { get; }
        public uint Seed { get; }
        public long Step { get; private set; }
        public bool Paused { get; set; } = true;
        public Construction Construction { get; private set; }

        public static GameSimulation CreateLastGap(string ruleVersion, uint seed, Materials stock) =>
            new(LastGap.Id, ruleVersion, seed) { Construction = new Construction(stock) };

        public GameSimulation(string mapId, string ruleVersion, uint seed)
        {
            if (string.IsNullOrWhiteSpace(mapId)) throw new ArgumentException(nameof(mapId));
            if (string.IsNullOrWhiteSpace(ruleVersion)) throw new ArgumentException(nameof(ruleVersion));
            MapId = mapId;
            RuleVersion = ruleVersion;
            Seed = randomState = seed;
        }

        private bool IsValid(PlanCommand command) =>
            command.Step > 0 && command.Order >= 0 &&
            !string.IsNullOrWhiteSpace(command.Author) &&
            !string.IsNullOrWhiteSpace(command.Settlement) &&
            (command.Work.Action == WorkAction.None
                ? !string.IsNullOrWhiteSpace(command.Focus)
                : Construction != null && command.Work.IsValid());

        public void Schedule(PlanCommand command)
        {
            if (!IsValid(command) || command.Step <= Step)
                throw new ArgumentException("Expected a complete plan for a future step.", nameof(command));
            if (!pending.Add(command))
                throw new ArgumentException("Order already taken in this step.", nameof(command));
        }

        public bool TryGetPlan(string settlement, out PlanCommand plan) =>
            plans.TryGetValue(settlement, out plan);

        public IReadOnlyList<StepCompleted> Advance(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
            if (Paused) return Array.Empty<StepCompleted>();

            long ticks = checked(remainingTicks + elapsed.Ticks);
            int count = checked((int)(ticks / StepTicks));
            if (Step > long.MaxValue - count) throw new OverflowException();
            var events = new StepCompleted[count];
            remainingTicks = ticks % StepTicks;
            for (int i = 0; i < count; i++)
                events[i] = RunStep();
            return events;
        }

        private StepCompleted RunStep()
        {
            Step++;
            // One LCG draw per logical step, including for seed zero. Overflow is intentional.
            randomState = unchecked(1664525u * randomState + 1013904223u);
            List<PlanCommand> changes = null;
            while (pending.Count > 0 && pending.Min.Step == Step)
            {
                var command = pending.Min;
                pending.Remove(command);
                plans[command.Settlement] = command;
                Construction?.Apply(command.Work);
                (changes ??= new List<PlanCommand>()).Add(command);
            }
            return new StepCompleted(Step, randomState,
                changes == null ? Array.Empty<PlanCommand>() : changes.AsReadOnly(),
                Construction?.Tick() ?? Array.Empty<int>());
        }

        public SimulationSnapshot Capture() => new()
        {
            Version = SimulationSnapshot.CurrentVersion,
            MapId = MapId,
            RuleVersion = RuleVersion,
            Seed = Seed,
            RandomState = randomState,
            Step = Step,
            RemainingTicks = remainingTicks,
            Paused = Paused,
            Plans = plans.Values.ToArray(),
            Pending = pending.ToArray(),
            Construction = Construction?.Capture()
        };

        public static GameSimulation Restore(SimulationSnapshot snapshot, string expectedRuleVersion)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (snapshot.Version != SimulationSnapshot.CurrentVersion ||
                string.IsNullOrWhiteSpace(snapshot.RuleVersion) || snapshot.RuleVersion != expectedRuleVersion)
                throw new InvalidDataException("Unsupported snapshot or rule version.");
            if (string.IsNullOrWhiteSpace(snapshot.MapId) || snapshot.Step < 0 ||
                snapshot.RemainingTicks < 0 || snapshot.RemainingTicks >= StepTicks ||
                snapshot.Plans == null || snapshot.Pending == null ||
                (snapshot.Construction != null && snapshot.MapId != LastGap.Id))
                throw new InvalidDataException("Invalid simulation state.");

            var game = new GameSimulation(snapshot.MapId, snapshot.RuleVersion, snapshot.Seed)
            {
                Step = snapshot.Step,
                remainingTicks = snapshot.RemainingTicks,
                Paused = snapshot.Paused,
                Construction = snapshot.Construction == null ? null : Construction.Restore(snapshot.Construction),
                randomState = snapshot.RandomState
            };
            foreach (var plan in snapshot.Plans)
                if (!game.IsValid(plan) || plan.Step > game.Step || !game.plans.TryAdd(plan.Settlement, plan))
                    throw new InvalidDataException("Invalid active plan.");
            foreach (var command in snapshot.Pending)
                if (!game.IsValid(command) || command.Step <= game.Step || !game.pending.Add(command))
                    throw new InvalidDataException("Invalid pending plan.");
            return game;
        }
    }
}
