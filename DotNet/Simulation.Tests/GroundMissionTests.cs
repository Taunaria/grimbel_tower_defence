using System;
using System.Linq;
using Xunit;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class GroundMissionTests
{
    private sealed class Orders(bool accept) : ITerrainOrders
    {
        public int Attempts, Cancelled;
        public bool TryConfirm(int orderId, int cell, out int height, out bool trench)
        {
            Attempts++;
            height = 3;
            trench = true;
            return accept;
        }
        public void Cancel(int orderId) => Cancelled++;
    }

    private static void Send(GameSimulation game, int id, WorkKind kind, int work, WorkAction action = WorkAction.Add)
    {
        game.Schedule(new PlanCommand
        {
            Step = game.Step + 1, Order = id, Author = "Test", Settlement = "Dorf",
            Work = new WorkCommand
            {
                Action = action, Kind = kind, Cell = kind == WorkKind.Terrain ? Cell(14,8) : Tower,
                OrderId = id, WorkSteps = work, Cost = kind == WorkKind.TowerUpgrade ? new Materials(6,2) : default
            }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyConfirmedSectionsChangeTheMap(bool accept)
    {
        var orders = new Orders(accept);
        var game = GameSimulation.CreateGroundMission(orders);
        int Cost() => game.Construction.TravelCost(Cell(14,7), Cell(14,8));
        Send(game, 1, WorkKind.Terrain, 12);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration);
        Assert.Equal(24, Cost());
        Assert.Equal(0, orders.Attempts);
        game.Advance(SimulationTime.StepDuration * 150);
        Assert.Equal(1, orders.Attempts);
        Assert.Equal(accept ? 0 : 1, orders.Cancelled);
        Assert.Equal(accept ? 45 : 24, Cost());
        Assert.Equal(accept ? WorkState.Done : WorkState.Cancelled,
            game.Construction.Capture().Sections.Single().State);
    }

    [Fact]
    public void DamageOccursOnceAndRepairCannotSpendTheWoodTwice()
    {
        var game = GameSimulation.CreateGroundMission(new Orders(true));
        var board = game.Construction;
        Send(game, 1, WorkKind.TowerUpgrade, 600);
        Send(game, 2, WorkKind.Repair, 12);
        game.Paused = false;
        game.Advance(SimulationTime.StepDuration * 450);
        Assert.False(board.TowerDamaged);
        Assert.Single(board.Capture().Sections);
        Assert.True(board.TowerUpgraded);
        Assert.Equal(0, board.Free.Wood);
        while (game.Mission.Phase == MissionPhase.Attack) game.Advance(SimulationTime.StepDuration);
        Assert.True(board.TowerDamaged);
        Send(game, 3, WorkKind.Repair, 12);
        game.Advance(SimulationTime.StepDuration);
        Send(game, 3, WorkKind.Repair, 12, WorkAction.Cancel);
        game.Advance(SimulationTime.StepDuration);
        Assert.True(board.TowerDamaged);
        Assert.Equal(1, board.RepairWood);
        Send(game, 4, WorkKind.Repair, 12);
        Send(game, 5, WorkKind.Repair, 12);
        game.Advance(SimulationTime.StepDuration * 30);
        Assert.False(board.TowerDamaged);
        Assert.Equal(0, board.RepairWood);
        Send(game, 6, WorkKind.Repair, 12);
        game.Advance(SimulationTime.StepDuration * 200);
        Assert.Single(board.Capture().Sections, s => s.Order.Kind == WorkKind.Repair && s.State == WorkState.Done);
        Assert.True(board.TowerUpgraded);
        Assert.False(board.TowerDamaged);
        Assert.Equal(3, game.Mission.Cauldron);
    }
}
