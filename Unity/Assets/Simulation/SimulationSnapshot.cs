using System;

namespace Grimbel.Simulation
{
    // Field-based value data for Unity and external serializers. No live engine references.
    [Serializable]
    public struct PlanCommand
    {
        public long Step;
        public int Order;
        public string Author;
        public string Settlement;
        public string Focus;
        public WorkCommand Work;
    }

    [Serializable]
    public sealed class SimulationSnapshot
    {
        public const int CurrentVersion = 1;

        public int Version;
        public string MapId;
        public string RuleVersion;
        public uint Seed;
        public uint RandomState;
        public long Step;
        public long RemainingTicks;
        public bool Paused;
        public PlanCommand[] Plans;
        public PlanCommand[] Pending;
        // Optional for planning-only games and their existing saves.
        public CoopSeat Allies;
        public ConstructionSnapshot Construction;
        public MissionSnapshot Mission;
    }
}
