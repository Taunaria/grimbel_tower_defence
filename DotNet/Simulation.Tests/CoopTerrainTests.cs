using System.Linq;
using Xunit;
using static Grimbel.Simulation.CoopOrders;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation.Tests;

public class CoopTerrainTests
{
    // Reject at completion to exercise rollback on the second worker's village.
    sealed class Ground : ICoopTerrain
    {
        public int Held, Village, Attempts;
        public SoilProfile Current(int cell) => new(6);
        public SoilProfile Target(int id,int cell) => new(5);
        public ITerrainOrders Prediction() => new Ground();
        public bool TryConfirm(int id,int cell,out int height,out bool trench)
        {
            Attempts++;
            height=6;
            trench=false;
            return false;
        }
        public void Cancel(int id) { if(id==Held) Held=0; }
        public OrderResult Reserve(CoopRequest request,int id,int village,out WorkCommand[] orders,out string focus)
        {
            focus="cut";
            orders=request.Cells.Select(cell=>new WorkCommand { OrderId=id, Kind=WorkKind.Terrain,
                Action=WorkAction.Add, Cell=cell, WorkSteps=4, Priority=1 }).ToArray();
            if(Held!=0) return OrderResult.Occupied;
            Held=id;
            Village=village;
            return OrderResult.Accepted;
        }
    }

    [Theory]
    [InlineData(Guest,Host,true)]
    [InlineData(Host,Guest,true)]
    [InlineData(Partner,Guest,true)]
    [InlineData(Guest,Partner,false)]
    public void OneReservationAndRollbackInTheRightVillage(string first,string other,bool separate)
    {
        var ground=new Ground();
        var game=GameSimulation.CreateMission(758,new Materials(6,2),separate:separate,earth:ground);
        var request=new CoopRequest { Epoch="a", Action=WorkAction.Add, Kind=WorkKind.Terrain, Cells=new[]{Cell(15,8)} };
        Assert.Equal(OrderResult.Stale,Submit(game,"b",first,request));
        Assert.Equal(OrderResult.Accepted,Submit(game,"a",first,request));
        Assert.Equal(OrderResult.Occupied,Submit(game,"a",other,request));
        var section=Assert.Single(Project(game.Capture(),ground).Sections);
        Assert.Equal(Village(game.Allies,first),section.Order.Village);
        Assert.Equal(ground.Village,section.Order.Village);
        Assert.Equal(OrderResult.NotOwner,Submit(game,"a",other,new CoopRequest { Epoch="a", Action=WorkAction.Cancel, OrderId=1 }));
        game.Paused=false;
        game.Advance(SimulationTime.StepDuration*120);
        Assert.Equal(1,ground.Attempts);
        Assert.Equal(0,ground.Held);
        Assert.Equal(WorkState.Cancelled,Assert.Single(game.Capture().Construction.Sections).State);
    }

    [Fact]
    public void SupportReservesOnlyItsVillagesStoneAndProtectsTheEdge()
    {
        var ground=new Ground();
        var game=GameSimulation.CreateMission(758,new Materials(6,2),separate:true,earth:ground);
        var edge=new CoopRequest { Epoch="a", Action=WorkAction.Add, Kind=WorkKind.Support, Cells=new[]{Cell(14,6),Cell(13,6)} };
        Assert.Equal(OrderResult.Accepted,Submit(game,"a",Guest,edge));
        edge.Cells=edge.Cells.Reverse().ToArray();
        Assert.Equal(OrderResult.Occupied,Submit(game,"a",Host,edge));
        var board=Project(game.Capture(),ground);
        Assert.Equal(4,board.AllyFree.Stone);
        Assert.Equal(6,board.Free.Stone);
        game.Paused=false;
        game.Advance(SimulationTime.StepDuration*120);
        var remove=new CoopRequest { Epoch="a", Action=WorkAction.Dismantle, OrderId=1 };
        Assert.Equal(OrderResult.NotOwner,Submit(game,"a",Host,remove));
        Assert.Equal(OrderResult.Accepted,Submit(game,"a",Guest,remove));
        Assert.True(Assert.Single(Project(game.Capture(),ground).Sections).Removed);
    }
}
