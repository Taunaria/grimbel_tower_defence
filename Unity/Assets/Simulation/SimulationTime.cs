using System;

namespace Grimbel.Simulation
{
    public static class SimulationTime
    {
        public const int StepsPerSecond = 10;
        public static TimeSpan StepDuration => TimeSpan.FromTicks(TimeSpan.TicksPerSecond / StepsPerSecond);
    }
}
