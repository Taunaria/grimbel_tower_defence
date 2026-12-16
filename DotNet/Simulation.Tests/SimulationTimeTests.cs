using System;
using Xunit;

namespace Grimbel.Simulation.Tests;

public class SimulationTimeTests
{
    [Fact]
    public void TenStepsTakeExactlyOneSecond()
    {
        Assert.Equal(10, SimulationTime.StepsPerSecond);
        Assert.Equal(TimeSpan.FromSeconds(1), SimulationTime.StepDuration * SimulationTime.StepsPerSecond);
    }
}
