#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        internal string NetworkFocus => active;
        internal bool VisibleResult(string result) => labels.Any(l=>l.enabled && l.text.Contains(result));
        void CheckLabels()
        {
            foreach (var label in labels.Where(l=>l.enabled && !string.IsNullOrEmpty(l.text)))
            {
                var layout=label.cachedTextGenerator;
                if (layout.characterCountVisible<label.text.Length || layout.fontSizeUsedForBestFit<14)
                    throw new InvalidOperationException("Lobby text clipped or too small: "+label.text);
            }
        }
        internal void CheckMap(LanRoom room,int seconds)
        {
            CheckLabels();
            if (!VisibleResult(room.Options.Map) || !VisibleResult(room.Options.Goal) ||
                !VisibleResult(room.Options.Mode) || !VisibleResult(room.Options.Seats+" Spieler") ||
                !VisibleResult(seconds+" s") || controls.Any(c=>c.key=="applyMap")!=room.Host ||
                controls.Any(c=>c.key=="longer")!=room.Host || !controls.Any(c=>c.key=="back"))
                throw new InvalidOperationException("Map preview content or role mismatch");
        }
        internal void CheckMapConflict(LanRoom room)
        {
            CheckLabels();
            if (room.MapConflict==null || !VisibleResult(room.MapConflict) ||
                controls.Any(c=>c.key is "primary" or "applyMap" or "shorter" or "longer") ||
                !controls.Any(c=>c.key=="back"))
                throw new InvalidOperationException("Missing map warning or unsafe control");
        }
        internal void CheckLobby(LanRoom room)
        {
            CheckLabels();
            if (!VisibleResult(room.Options.Map) || !VisibleResult(room.Options.Goal) ||
                !VisibleResult(room.Options.Team) || !VisibleResult(room.Options.Opposition) ||
                !VisibleResult(room.HostName) || !VisibleResult(room.GuestName) ||
                controls.Any(c=>c.key=="name")!=room.Host ||
                controls.Any(c=>c.key=="primary")!=(!room.Host || room.CanStart))
                throw new InvalidOperationException("Lobby content or role mismatch");
        }
        internal void NetworkTab() => Cycle(1);
        internal void NetworkEnter() => Activate();
        internal void AddressInput(string value) => draft=value;
        internal void NetworkClick(string key)
        {
            var p=controls.Single(c=>c.key==key).area.center;
            if (!Input(new Vector3(p.x*scale,(height-p.y)*scale),true))
                throw new InvalidOperationException("No control "+key);
        }
    }

    // Two standalone players. Files synchronize evidence capture only. Discovery, lobby,
    // start, collision and resume all use the ordinary sockets and UI actions.
    public sealed class LanCheck : MonoBehaviour
    {
        readonly WaitForEndOfFrame rendered=new();
        MissionView view;
        LanRoom room;
        string folder,role,other;
        MissionHud Hud => view.Hud;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Environment.GetCommandLineArgs().Contains("-checkLan")) return;
            Application.runInBackground=true;
            Application.logMessageReceived+=(_,_,type)=>{
                if (type is LogType.Exception or LogType.Error or LogType.Assert) Application.Quit(1);
            };
            Camera.main.gameObject.AddComponent<LanCheck>();
        }

        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("LanCheck "+detail);
        }

        IEnumerator Until(Func<bool> done,string name)
        {
            double limit=Time.realtimeSinceStartupAsDouble+30;
            while (!done())
            {
                Require(Time.realtimeSinceStartupAsDouble<limit,$"{role} timeout {name}, {room?.Page} {room?.Error} {room?.Discovery?.Warning}");
                yield return null;
            }
        }

        IEnumerator Barrier(string name)
        {
            File.WriteAllText(Path.Combine(folder,role+name+".ok"),"ok");
            yield return Until(()=>File.Exists(Path.Combine(folder,other+name+".ok")),name);
        }

        IEnumerator Shot(string name,bool renderFixture=false)
        {
            yield return null;
            if (renderFixture) Hud.DrawNetwork(room,()=>{});
            yield return rendered;
            var pic=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            pic.ReadPixels(new Rect(0,0,pic.width,pic.height),0,0);
            File.WriteAllBytes(Path.Combine(folder,role+"-"+name+".jpg"),pic.EncodeToJPG(90));
            Destroy(pic);
            Debug.Log($"LanCheck {role} {name} page={room?.Page} ready={room?.Ready} hits={room?.Discovery?.Discoveries} focus={Hud.NetworkFocus}");
        }

        IEnumerator Start()
        {
            bool host=Environment.GetCommandLineArgs().Contains("-lanHost");
            role=host ? "host" : "guest";
            other=host ? "guest" : "host";
            folder=Path.GetDirectoryName(Application.consoleLogPath);
            Time.timeScale=0;
            yield return null;
            yield return rendered;
            view=GetComponent<GapView>().Mission;
            Hud.Reduced=false;
            var original=view.Game;
            float scale=Mathf.Min(Screen.width/1220f,Screen.height/720f);
            Require(view.HandleHud(new Vector3(Screen.width/2f+505*scale,Screen.height-84*scale),true)
                && view.Network!=null,"workshop network button");
            room=view.Network;
            yield return Shot("menu");
            Require(Hud.NetworkFocus=="host","initial focus");
            Hud.NetworkTab();
            yield return Shot("focus");
            Require(Hud.NetworkFocus=="search","Tab");
            if (!host)
            {
                Hud.NetworkClick("search");
                yield return new WaitForSecondsRealtime(1.7f);
                yield return Shot("empty");
            }
            yield return Barrier("empty");
            if (host)
            {
                Hud.NetworkClick("host");
                Require(room.Page==LanPage.Lobby,"one click");
                Debug.Log("LanCheck host LAN address available="+(room.Discovery.Address!="Kein LAN gefunden"));
                yield return Shot("open");
                Hud.NetworkClick("details");
                yield return Shot("details");
                Hud.NetworkClick("details");
            }
            else
            {
                yield return Until(()=>room.Discovery.Games.Count>0,"discovery");
                var item=room.Discovery.Games.First();
                var seen=item.Seen;
                var focus=Hud.NetworkFocus;
                yield return new WaitForSecondsRealtime(.32f);
                yield return Shot("new");
                yield return Until(()=>item.Seen>seen,"duplicate");
                yield return Shot("repeat");
                Require(room.Discovery.Discoveries==1 && Hud.NetworkFocus==focus,"unstable results");
                Hud.NetworkClick(item.Id);
            }
            yield return Until(()=>room.Page==LanPage.Lobby && room.GuestName!=null,"lobby");
            yield return Shot("waiting");
            Hud.CheckLobby(room);
            Require(room.Options.Equals(LanOptions.Default),"unexpected defaults");
            int revision=room.Revision;
            Debug.Log($"LanCheck {role} lobby clicks={(host ? 1 : 2)}");
            for (int i=0;i<3;i++)
            {
                yield return Barrier("before"+i);
                if (!host) Hud.NetworkClick("primary");
                yield return Until(()=>room.Ready==(i!=1),"toggle"+i);
                yield return new WaitForSecondsRealtime(.31f);
                yield return Shot("ready"+i);
                Hud.CheckLobby(room);
                Require(room.CanStart==(host && i!=1),"start gate");
                if (host && i==0)
                {
                    string title=room.Title;
                    Hud.NetworkClick("name");
                    yield return null;
                    yield return rendered;
                    Hud.AddressInput("Entwurf");
                    Hud.NetworkClick("back");
                    Require(room.Title==title && room.CanStart && revision==room.Revision,"cancel changed room");
                }
            }
            yield return Barrier("ready");
            Hud.NetworkClick("maps");
            yield return Shot("preview");
            Hud.CheckMap(room,45);
            yield return Barrier("preview");
            if (host)
            {
                Require(Hud.NetworkFocus=="shorter","initial map focus");
                Hud.NetworkTab();
                Hud.NetworkEnter();
                yield return Shot("draft");
                Hud.CheckMap(room,60);
                Hud.NetworkClick("back");
                yield return Shot("cancel");
                Hud.CheckLobby(room);
                Require(Hud.NetworkFocus=="maps" && room.CanStart && room.Revision==revision &&
                    room.Options.Equals(LanOptions.Default),"cancelled map changed lobby");
                Hud.NetworkEnter();
                yield return null;
                yield return rendered;
                Hud.NetworkClick("longer");
                yield return null;
                yield return rendered;
                Hud.NetworkTab();
                Require(Hud.NetworkFocus=="applyMap","apply focus");
                Hud.NetworkEnter();
            }
            yield return Until(()=>room.Revision==revision+1,"map sync");
            Require(!room.Ready && !room.CanStart && room.Options.BuildSeconds==60,"map settings");
            yield return Shot("applied");
            if (!host)
            {
                Hud.CheckMap(room,60);
                Hud.NetworkEnter();
            }
            yield return Shot("synced");
            Hud.CheckLobby(room);
            Debug.Log($"LanCheck L2 {role} {Screen.width}x{Screen.height} revision={room.Revision} options={room.Options.Encode()}");
            yield return Barrier("synced");
            if (!host) Hud.NetworkClick("primary");
            yield return Until(()=>room.Ready,"ready after map change");
            yield return null;
            yield return rendered;
            if (host) Hud.NetworkClick("primary");
            yield return Until(()=>view.Coop?.Connected==true,"start");
            Require(view.Game.Mission.Rules.BuildSeconds==room.Options.BuildSeconds,"lobby rules");
            Debug.Log($"LanCheck L1 {role} {Screen.width}x{Screen.height} revision={room.Revision} options={room.Options.Encode()}");
            yield return Barrier("play");
            view.Place(WorkKind.Wall,LastGap.Gap);
            yield return Until(()=>!string.IsNullOrEmpty(view.Coop.Current.GuestResult) &&
                !string.IsNullOrEmpty(view.Coop.Current.HostResult),"collision");
            var state=view.Coop.Current;
            var work=view.Board.Sections.Single();
            Require(view.Game.Step==0 && view.Board.Free.Equals(default(Materials)) &&
                work.Reserved.Equals(new Materials(6,2)) && state.Snapshot.Pending.Length==1 &&
                new[]{state.HostResult,state.GuestResult}.Count(r=>r=="angenommen")==1,"one charge");
            Debug.Log($"LanCheck {role} collision host={state.HostResult} guest={state.GuestResult} pending=1 free=0/0 reserved=6/2");
            yield return Shot("collision");
            Require(Hud.VisibleResult(host ? state.HostResult : state.GuestResult),"missing order feedback");
            yield return Barrier("drop");
            if (!host) view.Coop.Disconnect();
            yield return Until(()=>room.Page==LanPage.Lost,"loss");
            yield return Shot("lost");
            yield return Barrier("lost");
            if (!host) Hud.NetworkClick("retry");
            yield return Until(()=>view.Coop.Connected && view.Board.Sections.Length==1,"reconnect");
            yield return Shot("resumed");
            yield return Barrier("resume");
            string address=room.Address;
            view.LeaveNetwork();
            Require(view.Game==original && view.Coop==null,"solo restored");
            yield return Barrier("menu");
            if (host) Hud.NetworkClick("host");
            else
            {
                Hud.NetworkClick("search");
                yield return null;
                yield return rendered;
                Hud.NetworkClick("address");
                yield return null;
                yield return rendered;
                Hud.AddressInput(address);
                yield return Shot("address");
            }
            yield return Barrier("direct");
            if (!host) Hud.NetworkEnter();
            yield return Until(()=>room.Page==LanPage.Lobby && room.GuestName!=null,"direct join");
            Require(!room.Ready,"new room carried readiness");
            Hud.Reduced=true;
            yield return Shot("direct");
            yield return Barrier("done");
            if (host) yield return Until(()=>room.GuestName==null,"guest exit");
            Hud.NetworkClick("back");
            yield return null;
            yield return rendered;
            Hud.NetworkClick("back");
            Require(view.Network==null && view.Game==original,"return");
            // Simulate a missing installation without deleting any player assets.
            // Both processes run the ordinary handshake and render the same HUD.
            using var fixture=new LanRoom("map-check",installedMap:host ? LanOptions.LastGapId : "");
            room=fixture;
            if (host) room.Open();
            yield return Barrier("fixture");
            if (!host)
            {
                room.Search(Time.unscaledTimeAsDouble);
                room.Join("127.0.0.1",Time.unscaledTimeAsDouble);
            }
            yield return Until(()=>
            {
                room.Tick(Time.unscaledTimeAsDouble);
                return room.GuestName!=null && room.Page==LanPage.Lobby;
            },"missing map");
            yield return Shot("missing",true);
            Hud.CheckMapConflict(room);
            Hud.NetworkClick("maps");
            yield return Shot("blocked",true);
            Hud.CheckMapConflict(room);
            yield return Barrier("blocked");
            Debug.Log($"LanCheck passed {role} direct, discovery, resume, solo {Application.buildGUID}");
            Application.Quit(0);
        }
    }
}
#endif
