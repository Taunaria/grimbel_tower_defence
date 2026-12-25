using System;
using System.Collections;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    public sealed partial class MissionView
    {
        internal bool CanUseSolo => session==null && Network==null && Game?.Mission!=null;

        SoloArchive archive;
        string soloOwner, soloParty;
        internal SoloArchive LocalSaves
        {
            get
            {
                if (archive!=null) return archive;
                string root=Application.persistentDataPath;
#if GRIMBEL_PLAYTEST
                if (Environment.GetCommandLineArgs().Any(arg=>arg.StartsWith("-check",StringComparison.Ordinal)))
                    root=Path.GetDirectoryName(Application.consoleLogPath);
#endif
                ITerrainOrders validation=null;
#if GTD_G7
                validation=MissionEarth.ValidationGround();
#endif
                archive=new SoloArchive(Path.Combine(root,"Solo"),s=>JsonUtility.ToJson(s),
                    JsonUtility.FromJson<SimulationSnapshot>,validation);
                soloOwner=archive.Active?.Id;
                return archive;
            }
        }

        void StartSoloParty()
        {
            soloParty=Guid.NewGuid().ToString("N");
            soloOwner=archive?.Active?.Id;
        }

        // A profile switch must never turn the current mission into a copy owned by another player.
        internal void BindFirstProfile() => soloOwner ??= LocalSaves.Active?.Id;
        internal bool OwnsMission => CanUseSolo && LocalSaves.Active!=null && LocalSaves.Active.Id==soloOwner;

        internal void SaveSolo(Action<bool> done)
        {
            if (!OwnsMission) { done(false); return; }
            land.StartCoroutine(CaptureSolo(done));
        }

        IEnumerator CaptureSolo(Action<bool> done)
        {
            var snapshot=Game.Capture();
            byte[] ground=null;
#if GTD_G7
            ground=Earth.CaptureGround(elapsedTicks%SimulationTime.StepDuration.Ticks,walkingSteps);
#endif
            hud.HideForPicture(true);
            yield return new WaitForEndOfFrame();
            bool saved=false;
            Texture2D full=null,small=null;
            RenderTexture buffer=null,previous=RenderTexture.active;
            try
            {
                full=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
                full.ReadPixels(new Rect(0,0,full.width,full.height),0,0);
                full.Apply();
                int h=Math.Max(1,512*full.height/full.width);
                buffer=RenderTexture.GetTemporary(512,h,0);
                Graphics.Blit(full,buffer);
                RenderTexture.active=buffer;
                small=new Texture2D(512,h,TextureFormat.RGB24,false);
                small.ReadPixels(new Rect(0,0,512,h),0,0);
                if (OwnsMission)
                {
                    LocalSaves.Save(soloParty,snapshot,small.EncodeToJPG(85),ground);
                    saved=true;
                }
            }
            catch (Exception ex) when (SoloArchive.FileError(ex) || ex is UnityException) { }
            finally
            {
                RenderTexture.active=previous;
                if (buffer) RenderTexture.ReleaseTemporary(buffer);
                if (small) GapView.Release(small);
                if (full) GapView.Release(full);
                hud.HideForPicture(false);
            }
            done(saved);
        }

        internal void LoadSolo(SoloArchive.Entry entry) => PrepareSoloRestore(entry)();

        internal Action PrepareSoloRestore(SoloArchive.Entry entry)
        {
            if (!CanUseSolo) throw new InvalidOperationException();
            var restored=LocalSaves.Load(entry,out var record);
            var snapshot=restored.Capture();
            // Derive counters from both applied and queued work before accepting new orders.
            var orders=snapshot.Mission.Commands.Concat(snapshot.Plans).Concat(snapshot.Pending).ToArray();
            int last=snapshot.Construction.Sections.Select(s=>s.Order.OrderId)
                .Concat(orders.Select(c=>c.Work.OrderId)).DefaultIfEmpty().Max();
            int next=checked(orders.Select(c=>c.Order).DefaultIfEmpty(-1).Max()+1);
#if GTD_G7
            var ground=MissionEarth.Restore(snapshot,record,out long ticks,out int walking);
            restored=ground.Game;
#endif
            int savedPriority=Math.Max(1,orders.Select(c=>c.Work.Priority).DefaultIfEmpty().Max());
            return ()=>
            {
#if GTD_G7
                terrain?.Hide();
                terrain=ground;
#endif
                soloOwner=entry.Owner;
                soloParty=entry.Party;
                DisplayGame(restored);
                nextId=last;
                sequence=next;
                priority=savedPriority;
#if GTD_G7
                elapsedTicks=ticks;
                walkingSteps=walking;
#endif
                if (restored.Paused && !restored.Mission.Finished && snapshot.Pending.Length>0) Preview();
                Frame();
            };
        }
    }
}
