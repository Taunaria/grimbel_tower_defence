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
        public MissionStep? Mission { get; }

        internal StepCompleted(long step, uint randomValue, IReadOnlyList<PlanCommand> changes,
            IReadOnlyList<int> completedSections, MissionStep? mission)
        {
            Step = step;
            RandomValue = randomValue;
            PlanChanges = changes;
            CompletedSections = completedSections;
            Mission = mission;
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

        public bool IsHome => RuleVersion == HomeVillage.Rules;
        public string MapId { get; }
        public string RuleVersion { get; }
        public uint Seed { get; }
        public long Step { get; private set; }
        public bool Paused { get; set; } = true;
        public Construction Construction { get; private set; }
        // A zero mask on legacy two-village saves put both non-host roles in village two.
        public CoopSeat Allies { get; private set; }

        private static CoopSeat ResolveAllies(bool separate, CoopSeat allies)
        {
            const CoopSeat all = CoopSeat.Host | CoopOrders.DefaultAllies;
            if ((!separate && allies != 0) || (allies & ~all) != 0 || allies == all)
                throw new InvalidDataException("Invalid village assignment.");
            return separate && allies == 0 ? CoopOrders.DefaultAllies : allies;
        }

        public LastGapMission Mission { get; private set; }

        public static GameSimulation CreateMission(uint seed, Materials stock, MissionRules rules = null, bool separate = false,
            CoopSeat allies = default, ITerrainOrders earth = null)
        {
            var game = new GameSimulation(LastGap.Id, LastGapMission.Version, seed)
                { Construction = new Construction(stock, separate: separate), Allies = ResolveAllies(separate, allies) };
            game.Construction.AttachTerrain(earth);
            game.Mission = new LastGapMission(game.Construction, rules ?? new MissionRules());
            game.Mission.UpdateWeather(0);
            return game;
        }

        public static GameSimulation CreateWeatherTrial(int thawStep = 51)
        {
            if (thawStep <= MissionRules.FrostStep) throw new ArgumentOutOfRangeException(nameof(thawStep));
            var game = CreateMission(764, new Materials(6, 2), new MissionRules
                { BuildSeconds = 1, AttackerHealth = 100, ThawStep = thawStep });
            // A second excavation on the far bank keeps both goblins travelling at frost.
            game.Schedule(new PlanCommand
            {
                Step = 23, Author = CoopOrders.Host, Settlement = "Dorf",
                Work = WorkCommand.Build(1, WorkKind.Trench, LastGap.Cell(5, 7))
            });
            return game;
        }

        // G4 saves an ordered input log. Never load a grid-less legacy snapshot into it.
        public static GameSimulation CreateGroundMission(ITerrainOrders orders)
        {
            var game = CreateLastGap("last-gap-ground-1", 758, new Materials(6, 2));
            game.Construction.AttachTerrain(orders ?? throw new ArgumentNullException(nameof(orders)));
            game.Construction.RepairWood = 1;
            game.Mission = new LastGapMission(game.Construction, new MissionRules());
            return game;
        }

        public GameSimulation RestartMission()
        {
            if (Mission == null || Construction.Earth != null) throw new InvalidOperationException("No mission to restart.");
            return Mission.Rules.ThawStep == 0 ? CreateMission(Seed, Construction.Initial, Mission.Rules, Construction.Separate, Allies)
                : CreateWeatherTrial(Mission.Rules.ThawStep);
        }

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
            command.Work.Village == CoopOrders.Village(Allies, command.Author) &&
            (!IsHome || (command.Author == CoopOrders.Host && HomeVillage.Allows(command.Work))) &&
            !string.IsNullOrWhiteSpace(command.Author) &&
            !string.IsNullOrWhiteSpace(command.Settlement) &&
            (command.Work.Action == WorkAction.None
                ? !string.IsNullOrWhiteSpace(command.Focus)
                : Construction != null && command.Work.IsValid(Construction.Earth != null) &&
                  (command.Work.Kind != WorkKind.Support && command.Work.Action != WorkAction.Dismantle ||
                   Construction.Earth is ISlopeOrders) &&
                  (Mission == null || LastGapMission.Allows(command.Work)));

        public void Schedule(PlanCommand command)
        {
            if (Mission?.Finished == true) throw new InvalidOperationException("Mission finished.");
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
            if (Paused || Mission?.Finished == true) return Array.Empty<StepCompleted>();

            long ticks = checked(remainingTicks + elapsed.Ticks);
            int count = checked((int)(ticks / StepTicks));
            if (Step > long.MaxValue - count) throw new OverflowException();
            var events = new StepCompleted[count];
            remainingTicks = ticks % StepTicks;
            for (int i = 0; i < count; i++)
            {
                events[i] = RunStep();
                if (Mission?.Finished == true)
                {
                    remainingTicks = 0;
                    Array.Resize(ref events, i + 1);
                    break;
                }
            }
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
            Mission?.UpdateWeather(Step);
            var completed = Construction?.Tick() ?? Array.Empty<int>();
            bool routesChanged = Construction?.Flow() == true;
            return new StepCompleted(Step, randomState,
                changes == null ? Array.Empty<PlanCommand>() : changes.AsReadOnly(), completed,
                Mission?.Tick(Step, changes, completed.Count > 0 || routesChanged));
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
            Allies = Allies,
            Construction = Construction?.Capture(),
            Mission = Mission?.Capture()
        };

        public static GameSimulation Restore(SimulationSnapshot snapshot, string expectedRuleVersion, ITerrainOrders earth = null)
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
                Allies = ResolveAllies(snapshot.Construction?.Separate == true, snapshot.Allies),
                Construction = snapshot.Construction == null ? null : Construction.Restore(snapshot.Construction, earth: earth),
                randomState = snapshot.RandomState
            };
            if (game.Construction?.Separate == true && snapshot.Mission == null)
                throw new InvalidDataException("Separate villages require a mission.");
            if (snapshot.Mission != null)
            {
                if (game.Construction == null || game.RuleVersion != LastGapMission.Version ||
                    snapshot.Construction.Blocked.Any(b => b) ||
                    snapshot.Construction.Sections.Any(s => !LastGapMission.Allows(s.Order)))
                    throw new InvalidDataException("Mission requires the Last Gap board and rules.");
                game.Mission = LastGapMission.Restore(game.Construction, snapshot.Mission, game.Step);
                foreach (var command in snapshot.Mission.Commands)
                    if (!game.IsValid(command)) throw new InvalidDataException("Invalid mission command.");
            }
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
