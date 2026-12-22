#if GTD_V5
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Grimbel.Map;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

public static partial class GroundCheck
{
    static string Point(int cell) => $"{cell%Width},{cell/Width}";

    static int[] PathToGoal(LastGapMission route,AttackerKind kind)
    {
        var path=new List<int>();
        for(int cell=Entrance;cell!=Goal;cell=route.NextCell(cell,kind))
        {
            Check(cell>=0 && path.Count<Count,"blocked route "+kind);
            path.Add(cell);
        }
        path.Add(Goal);
        return path.ToArray();
    }

    static string State() => JsonUtility.ToJson(Game.Capture())+
        $"/{S.Soil}/{S.Fill}/{S.HeldSoil}/{S.HeldFill}/{S.Revision}/{Game.Construction.TowerDamaged}/{Game.Construction.RepairWood}";

    static void ConfirmRestart()
    {
        string endState=State();
        View.Toggle();
        View.Frame();
        Check(State()==endState,"restart without confirmation");
#if GRIMBEL_PLAYTEST
        Check(View.Ready, "restart confirmation not ready");
        View.Hud.ClickMenu("confirm");
#else
        float scale=Mathf.Min(eye.pixelWidth/1220f,eye.pixelHeight/720f);
        Check(View.HandleHud(new Vector3(eye.pixelWidth/2f+120*scale,eye.pixelHeight/2f-55*scale),true),
            "restart confirmation missed");
#endif
    }

    static async Task Waves()
    {
        var initial=State();
        foreach(int cell in new[]{Entrance,Gap,Cell(4,5),Cell(10,2),Cell(17,7),Goal})
        {
            View.Preview(cell);
            Check(View.Bill==null && S.Revision==0,"protected road");
        }
        Earth(Brush.Graben,Cell(12,7),4);
        View.Toggle();
        Until(()=>S.Revision==2);
        View.Change(WorkAction.Cancel);
        View.Advance(Tick);
        Check(S.Order==0 && S.Soil==54 && S.Suggestion()==null,"partial excavation");
        Earth(Brush.Erdwall,Cell(14,7),2);
        Until(()=>S.Revision==3);
        View.Change(WorkAction.Cancel);
        View.Advance(Tick);
        Check(S.Order==0 && S.Soil==36 && S.HeldSoil==0,"refund");
        Debug.Log($"G5 cancelled tick={Game.Step} soil={S.Soil} held={S.HeldSoil}");
        View.Restart();
        await Settle("reset");
        View.Toggle();
        Until(()=>Game.Mission.Finished);
        Check(Game.Mission.Phase==MissionPhase.Defeat && Game.Mission.Cauldron==0,"defeat");
        Debug.Log($"G5 defeat tick={Game.Step}");
        ConfirmRestart();
        await Settle("again");
        Check(State()==initial && Game.Paused,"restart after defeat");
        Capture("before");

        var fork=Cell(4,7);
        int[] direct=PathToGoal(Game.Mission,AttackerKind.Walker);
        Check(direct.Length==20,"straight road");
        int soil=0;
        foreach(var brush in new[]{Brush.Graben,Brush.Erdwall,Brush.Rampe,Brush.Bauplatz})
        {
            View.Suggest();
            var bill=View.Bill;
            Check(View.Tool==brush && bill!=null,"guide "+brush+" "+View.Notice);
            int[] predicted=PathToGoal(bill.Route,AttackerKind.Walker);
            if(brush==Brush.Erdwall)
            {
                View.ToggleGrid();
                Capture("forecast");
                View.ToggleGrid();
            }
            Debug.Log($"G5 {brush} tick={Game.Step} at={Point(View.CellSelected)} length={View.Length} cost={bill.Soil} return={bill.Recovered}");
            View.Place(WorkKind.Terrain);
            Check(S.Order>0 && S.HeldSoil==bill.Soil,"reserve "+brush);
            View.Toggle();
            Until(()=>S.Order==0);
            View.Toggle();
            await Settle(brush.ToString());
            Capture(brush.ToString());
            soil+=bill.Recovered-bill.Soil;
            Check(Game.Step<450 && S.Soil==soil && S.HeldSoil==0 && S.Fill==36 &&
                predicted.SequenceEqual(PathToGoal(Game.Mission,AttackerKind.Walker)),"plan "+brush);
        }
        for(int x=0;x<3;x++)
        for(int z=18;z<21;z++)
        {
            Check(S.Heights[39+x,z]==33,"level pad");
            Check(S.Heights[36+x,z]==31+x,"slope");
        }
        Check(S.Revision==7 && S.Soil==81 && !Game.Construction.IsWall(Gap) &&
            !Game.Construction.TowerUpgraded && Game.Construction.Free.Equals(new Materials(6,2)),"terrain only");
        var walker=PathToGoal(Game.Mission,AttackerKind.Walker);
        var climber=PathToGoal(Game.Mission,AttackerKind.Climber);
        Check(walker.Contains(fork-Width) && !walker.Contains(Gap) && climber.Contains(Gap),"diversion");
        Debug.Log("G5 walker "+string.Join(" ",walker.Select(Point)));
        Debug.Log("G5 climber "+string.Join(" ",climber.Select(Point)));
        Capture("ready");
        // Show both routes through the same options menu as the player.
        float scale=Mathf.Min(eye.pixelWidth/1220f,eye.pixelHeight/720f);
        Check(View.HandleHud(new Vector3(eye.pixelWidth/2f+570*scale,eye.pixelHeight-30*scale),true),"options");
        View.Frame();
#if GRIMBEL_PLAYTEST
        View.Hud.ClickMenu("option1");
#else
        Check(View.HandleHud(new Vector3(eye.pixelWidth/2f+120*scale,eye.pixelHeight/2f+52*scale),true),"paths");
#endif
        Capture("routes");
        View.Toggle();
        Until(()=>Game.Mission.Phase==MissionPhase.Recovery);
        View.Toggle();
        Check(Game.Construction.TowerDamaged && Game.Mission.Cauldron==3,"wave one");
        Capture("damage");
        var saved=State();
        string file=Path.Combine(output,"interval.json");
        View.SaveFile(true,file);
        Check(File.ReadAllText(file)==S.Save(),"save");
        var control=await SecondWave(false);
        View.SaveFile(false,file);
        await Settle("load-interval");
        Check(View.Notice==Words.T("groundView.loaded.paused"),"load notice: "+View.Notice);
        Check(Game.Paused && saved==State(),"load");
        var replay=await SecondWave(true);
        Check(control.SequenceEqual(replay),"replay");
        Debug.Log($"G5 replay ticks={replay.Count} health={Game.Mission.Cauldron} soil={S.Soil} fill={S.Fill}");
        ConfirmRestart();
        await Settle("victory-reset");
        Check(Game.Paused && State()==initial,"reset after victory");
    }

    static async Task<List<string>> SecondWave(bool pictures)
    {
        long start=Game.Step;
        var states=new List<string>();
        View.Place(WorkKind.Repair);
        View.Toggle();
        while(!Game.Mission.Finished)
        {
            Check(Game.Step<1100,"wave two timeout");
            bool damaged=Game.Construction.TowerDamaged;
            View.Advance(Tick);
            states.Add(State());
            if(damaged && !Game.Construction.TowerDamaged)
            {
                Debug.Log($"G5 repair tick={Game.Step} elapsed={Game.Step-start}");
                Check(Game.Step-start<50 && Game.Construction.RepairWood==0,"repair in interval");
            }
            if(pictures && Game.Step==start+70)
            {
                await Settle("attack");
                Capture("attack");
            }
        }
        Check(Game.Mission.Phase==MissionPhase.Victory && !Game.Construction.TowerDamaged &&
            Game.Construction.RepairWood==0 && Game.Mission.Wave==2,"victory");
        Debug.Log($"G5 victory tick={Game.Step} wave2={start+50} health={Game.Mission.Cauldron}");
        if(pictures) Capture("victory");
        return states;
    }
}
#endif
