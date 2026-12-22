using System;
using Grimbel.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Grimbel.Map.Words;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        bool? originalPostProcessing;
        Volume glow;
        VolumeProfile glowProfile;
        Vector3 pan;
        internal Attacker[] Units;
        internal bool SaveFailed;
        int lastHealth;
        long lastSeenStep, damageUntil;

        void GraphicsOptions(UniversalAdditionalCameraData data)
        {
            if (Settings.bloom && !glow)
            {
                glow=canvas.gameObject.AddComponent<Volume>();
                glowProfile=ScriptableObject.CreateInstance<VolumeProfile>();
                glow.sharedProfile=glowProfile;
                glow.isGlobal=true;
                glow.priority=110;
                var bloom=glowProfile.Add<Bloom>();
                bloom.intensity.Override(.22f);
                bloom.threshold.Override(1.05f);
            }
            if (glow) glow.enabled=Settings.bloom;
            originalPostProcessing ??= data.renderPostProcessing;
            data.renderPostProcessing=originalPostProcessing.Value || Settings.aa || Settings.bloom;
        }

        internal void Pan(Vector3 point)
        {
            if (!Settings.edge) { pan=Vector3.zero; return; }
            if (!Application.isFocused || !camera.pixelRect.Contains(point)) return;
            float Edge(float n,float limit) => n<12 ? -1 : n>limit-12 ? 1 : 0;
            var direction=new Vector3(Edge(point.x,camera.pixelWidth),0,Edge(point.y,camera.pixelHeight));
            direction=Quaternion.Euler(0,camera.transform.eulerAngles.y,0)*direction.normalized;
            pan=Vector3.ClampMagnitude(pan+direction*(Settings.speed*.05f*Time.unscaledDeltaTime),4);
        }

        void DrawExtras(GameSimulation game)
        {
            var m=game.Mission;
            if (m==null || m.Finished)
            {
                lastHealth=0;
                damageUntil=0;
                return;
            }
            if (game.Step<lastSeenStep || m.Cauldron>lastHealth) damageUntil=0;
            else if (m.Cauldron<lastHealth) damageUntil=game.Step+3*SimulationTime.StepsPerSecond;
            lastSeenStep=game.Step;
            lastHealth=m.Cauldron;
            if (Modal) return;
            float x=Settings.map==1 ? left+12 : left+1048;
            if (Settings.map!=0)
            {
                Panel(x,116,160,103);
                void Mark(int cell,Color color,float size)
                {
                    float u=x+14+(cell%Width)*133f/(Width-1);
                    float v=202-(cell/Width)*70f/(Depth-1);
                    Box(u-size/2,v-size/2,size,size,color);
                }
                Mark(Goal,Gold,12);
                Mark(Tower,Mint,10);
                foreach (var section in game.Construction.Capture().Sections)
                    if (section.State==WorkState.Done) Mark(section.Order.Cell,Paper,5);
                if (Units!=null)
                    foreach (var a in Units) if (a.OnMap) Mark(a.Cell,Coral,7);
            }
            if (Settings.bars!=0 && Units!=null)
            {
                int hp=m.Rules.AttackerHealth;
                foreach (var a in Units)
                {
                    if (!a.Active || Settings.bars==1 && a.Health>=hp) continue;
                    var p=Project(MissionModels.Point(a.Cell));
                    Box(p.x-21,p.y-37,42,8,Color.black);
                    Box(p.x-20,p.y-36,40f*a.Health/hp,6,Mint);
                }
            }
            bool wave=Settings.warnings && (m.Phase==MissionPhase.Building || m.Phase==MissionPhase.Recovery) && Deadline(game)-game.Step<=50;
            bool hit=game.Step<damageUntil;
            if (SaveFailed || hit || wave)
            {
                Box(left+392,113,436,38,Settings.contrast ? Color.black : Ink);
                Label(left+400,118,420,(Settings.symbols?"!  ":"")+S(hit?"warning":SaveFailed?"saveError":"wave"),18,Gold,true,true);
            }
        }
    }

    public sealed partial class MissionView
    {
        long nextSave, lastStep;
        int interval;
        bool saving;

        void CheckAutoSave()
        {
            int minutes=hud.Settings.saveMinutes;
            if (interval!=minutes || lastStep>Game.Step)
            {
                interval=minutes;
                nextSave=Game.Step+minutes*60L*SimulationTime.StepsPerSecond;
                hud.SaveFailed=false;
            }
            lastStep=Game.Step;
            if (minutes==0 || !CanUseSolo || Game.Paused || Game.Mission.Finished ||
                saving || hud.Modal || Game.Step<nextSave) return;
            nextSave=Game.Step+minutes*60L*SimulationTime.StepsPerSecond;
            try
            {
                if (!OwnsMission) { hud.SaveFailed=true; return; }
                saving=true;
                SaveSolo(ok=>{ saving=false; hud.SaveFailed=!ok; });
            }
            catch (Exception ex) when (SoloArchive.FileError(ex))
            {
                saving=false;
                hud.SaveFailed=true;
            }
        }
    }
}
