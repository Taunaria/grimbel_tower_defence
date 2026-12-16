using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;
using Xunit.Sdk;

namespace Grimbel.Simulation.Tests;

public class ScenarioTests
{
    private const string Map = "die-letzte-luecke";
    private const string Rules = "planning-1";
    private const uint Seed = 754;
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private static readonly PlanCommand[] Commands =
    {
        new() { Step = 12, Order = 0, Author = "KI", Settlement = "Pilzdorf", Focus = "Turm" },
        new() { Step = 1, Order = 1, Author = "Ada", Settlement = "Miefburg", Focus = "Graben" },
        new() { Step = 1, Order = 0, Author = "KI", Settlement = "Miefburg", Focus = "Mauer" },
        new() { Step = 6, Order = 0, Author = "Bea", Settlement = "Pilzdorf", Focus = "Vorrat" },
        new() { Step = 20, Order = 0, Author = "Ada", Settlement = "Miefburg", Focus = "Turm" }
    };

    [Fact]
    public void SameStepsAtTwoFrameRatesAndAfterLoad()
    {
        var reference = Run(30, reload: false);
        Compare(reference, Run(144, reload: false), "144 FPS");
        Compare(reference, Run(30, reload: true), "30 FPS + reload");
        Compare(reference, Run(144, reload: true), "144 FPS + reload");
    }

    private static List<string> Run(int fps, bool reload)
    {
        var game = new GameSimulation(Map, Rules, Seed);
        var trace = new List<string>();
        long previous = 0;
        try
        {
            foreach (var command in Commands) game.Schedule(command);
            game.Paused = false;
            for (int frame = 1; frame <= 2 * fps; frame++)
            {
                // Round cumulative time once, avoiding drift from repeated rounded frame deltas.
                long now = frame * TimeSpan.TicksPerSecond / fps;
                var events = game.Advance(TimeSpan.FromTicks(now - previous));
                previous = now;
                Assert.Equal(now / SimulationTime.StepDuration.Ticks, game.Step);
                if (events.Count == 0) continue;
                var completed = Assert.Single(events);
                Assert.Equal(trace.Count + 1L, completed.Step);

                if (reload && completed.Step == 7)
                {
                    game.Paused = true;
                    string saved = JsonSerializer.Serialize(game.Capture(), Json);
                    game = GameSimulation.Restore(JsonSerializer.Deserialize<SimulationSnapshot>(saved, Json), Rules);
                    Assert.Empty(game.Advance(TimeSpan.FromMinutes(1)));
                    Assert.Equal(saved, JsonSerializer.Serialize(game.Capture(), Json));
                    game.Paused = false;
                }

                var state = game.Capture();
                Assert.Equal(now % SimulationTime.StepDuration.Ticks, state.RemainingTicks);
                // The fraction of the next step depends on the frame boundary, not the rules.
                state.RemainingTicks = 0;
                trace.Add(JsonSerializer.Serialize(new { completed, state }, Json));
            }
            Assert.Equal(20, trace.Count);
            return trace;
        }
        catch (Exception ex)
        {
            throw Failure(trace.Count + 1, $"{fps} FPS, reload={reload}", ex.ToString());
        }
    }

    private static void Compare(List<string> expected, List<string> actual, string run)
    {
        for (int i = 0; i < Math.Max(expected.Count, actual.Count); i++)
        {
            var left = i < expected.Count ? expected[i] : "missing";
            var right = i < actual.Count ? actual[i] : "missing";
            if (left != right)
                throw Failure(i + 1, run, $"30 FPS: {left}\n{run}: {right}");
        }
    }

    private static XunitException Failure(int step, string run, string detail) =>
        new($"Erste Abweichung in Schritt {step}, {run}, 2 s, Laden ggf. nach Schritt 7.\n" +
            JsonSerializer.Serialize(new { Map, Rules, Seed, Commands }, Json) + "\n" + detail);

    [Fact]
    public void DiagnosticNamesFirstDifferenceAndReplayInputs()
    {
        var error = Assert.Throws<XunitException>(() =>
            Compare(new() { "a", "b", "c" }, new() { "a", "x", "y" }, "144 FPS"));
        Assert.Contains("Schritt 2", error.Message);
        Assert.Contains("144 FPS", error.Message);
        Assert.Contains(Map, error.Message);
        Assert.Contains(Rules, error.Message);
        Assert.Contains(Seed.ToString(), error.Message);
        Assert.Contains(JsonSerializer.Serialize(Commands, Json), error.Message);
    }
}
