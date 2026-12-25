#if GRIMBEL_PLAYTEST
using System;
using static Grimbel.Map.Words;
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
        internal void CheckLabels()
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
            if (!VisibleResult(T("networkHud.matching.maps.matching.map", ("count", 1))) || !VisibleResult(T("networkHud.random.map")) ||
                controls.Any(c=>c.key=="draw")!=room.Host || controls.Any(c=>c.key=="dice")!=room.Host ||
                !VisibleResult(room.Options.Map) || !VisibleResult(room.Options.Goal) ||
                !VisibleResult(room.Lineup.Mode) || !VisibleResult(T("networkHud.players.player", ("count", room.Options.Seats))) ||
                !VisibleResult(seconds+" s") || controls.Any(c=>c.key=="applyMap")!=room.Host ||
                controls.Any(c=>c.key=="longer")!=room.Host || !controls.Any(c=>c.key=="back"))
                throw new InvalidOperationException("Map preview content or role mismatch");
        }
        internal void DiceFixture(double start,bool miss,bool speech,bool reduced)
        {
            Speech=speech;
            Reduced=reduced;
            TestTime=start;
            ThrowDice(miss);
        }

        internal bool DiceSpeech => VisibleResult(DiceLine);
        internal void CheckRules(LanRoom room,int seconds)
        {
            CheckLabels();
            if (!VisibleResult(room.Options.Map) || !VisibleResult(room.Options.Goal) ||
                !VisibleResult(new LanOptions(seconds).Protection) || !VisibleResult(room.Options.Weather) ||
                !controls.Any(c=>c.key=="back"))
                throw new InvalidOperationException("Missing rule details");
            foreach (string key in new[]{"decrease","increase","defaults","applyRules"})
                if (controls.Any(c=>c.key==key)!=(room.Host && room.MapConflict==null))
                    throw new InvalidOperationException("Incorrect rule access: "+key);
        }
        internal void CheckMapConflict(LanRoom room)
        {
            CheckLabels();
            if (room.MapConflict==null || !VisibleResult(room.MapConflict) ||
                controls.Any(c=>c.key is "primary" or "applyMap" or "shorter" or "longer" or "draw" or "dice") ||
                !controls.Any(c=>c.key=="back"))
                throw new InvalidOperationException("Missing map warning or unsafe control");
        }
        internal void CheckTeams(LanRoom room,bool canApply)
        {
            CheckLabels();
            if (!VisibleResult(T("lanLineup.blue.team")) || !VisibleResult(T("lanLineup.red.team")) || !VisibleResult(room.HostName) ||
                room.GuestName!=null && !VisibleResult(room.GuestName) ||
                controls.Any(c=>c.key=="applyTeams")!=canApply ||
                controls.Any(c=>c.key=="memberHost")!=room.Host ||
                controls.Any(c=>c.key=="addBot") && !room.Host ||
                !room.Host && controls.Any(c=>c.key is not ("back" or "villages")))
                throw new InvalidOperationException("Incorrect team content or permissions");
        }

        internal void CheckVillages(LanRoom room)
        {
            CheckLabels();
            if (!VisibleResult(T("networkHud.shared.village")) || !VisibleResult(T("networkHud.separate.villages")) ||
                !VisibleResult(LanLineup.Name(room.Lineup.Host)) || !VisibleResult(room.Host ? T("networkHud.edit.assignment") : room.Lineup.Separate ? T("networkHud.view.assignment") : T("networkHud.shared.village")) ||
                !controls.Any(c=>c.key=="back") || !room.Host && controls.Any(c=>c.key is not ("back" or "assign")) ||
                room.Host && !controls.Any(c=>c.key=="applyVillage"))
                throw new InvalidOperationException("Village cards or role mismatch");
        }

        internal void CheckLobby(LanRoom room)
        {
            CheckLabels();
            if (!VisibleResult(room.Options.Map) || !VisibleResult(room.Options.Goal) ||
                !VisibleResult(LanLineup.Name(room.Lineup.Host)) || !VisibleResult(room.Options.Opposition) ||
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
    public sealed partial class LanCheck : MonoBehaviour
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

        IEnumerator CheckDraw(bool host)
        {
            int revision=room.Revision;
            if (host)
            {
                Require(Hud.NetworkFocus=="shorter","initial map focus");
                Hud.NetworkTab();
                Hud.NetworkTab();
                Hud.NetworkTab();
                Require(Hud.NetworkFocus=="draw","draw focus");
                Hud.NetworkEnter();
                Require(room.Preview.HasValue,"preview must not wait for animation");
                Hud.NetworkEnter();
            }
            yield return Until(()=>room.Preview.HasValue,"shared dice preview");
            yield return Shot("draw");
            Hud.CheckMap(room,45);
            Require(room.Revision==revision && room.Ready && !room.Started &&
                room.Preview.Value.Equals(room.Options),"draw changed lobby");
            yield return Barrier("draw");
            if (host)
            {
                bool speech=Hud.Speech;
                foreach (string pose in new[]{"normal","drop","muted","still"})
                {
                    double start=(Hud.TestTime ?? Time.unscaledTimeAsDouble)+70;
                    Hud.DiceFixture(start,pose!="normal",pose!="muted",pose=="still");
                    foreach (double offset in new[]{.20,.95,1.35})
                    {
                        Hud.TestTime=start+offset;
                        yield return Shot("dice-"+pose+"-"+Math.Round(offset*100));
                        Hud.CheckMap(room,45);
                        Require(Hud.DiceSpeech==(pose=="drop" && offset>.8),"dice line "+pose);
                    }
                    if (pose=="drop")
                    {
                        Hud.DiceFixture(start+6,true,true,false);
                        Hud.TestTime=start+7;
                        yield return Shot("cooldown");
                        Require(!Hud.DiceSpeech,"repeated dice line");
                    }
                }
                Hud.Speech=speech;
                Hud.Reduced=false;
                Hud.TestTime=null;
                Hud.NetworkClick("back");
            }
            yield return Until(()=>!room.Preview.HasValue,"preview cancelled");
            yield return Shot("draw-cancel");
            Require(room.Ready && room.Revision==revision,"draw cancel reset readiness");
            if (host)
            {
                Hud.NetworkEnter();
                yield return null;
                yield return rendered;
            }
            yield return Barrier("draw-cancel");
        }

        IEnumerator CheckFreeSeat()
        {
            Hud.NetworkClick("teams");
            yield return Shot("free");
            Hud.CheckTeams(room,true);
            Hud.NetworkClick("addBot");
            yield return Shot("bot");
            Hud.CheckLabels();
            Require(Hud.NetworkFocus=="strengthEasy" && Hud.VisibleResult(T("networkHud.plan.every.s.first", ("seconds", 7), ("building", T("networkHud.trench")))),"default partner");
            Hud.NetworkClick("saveBot");
            yield return Shot("bot-team");
            Hud.CheckTeams(room,true);
            Require(room.Lineup.Free,"draft occupied a seat");
            Hud.NetworkClick("applyTeams");
            yield return Shot("reserved");
            Require(room.CanStart && room.WithPartner && Hud.VisibleResult(T("networkHud.normal")+" · "+T("networkHud.balanced")),"computer start gate");
            Hud.NetworkClick("teams");
            yield return null;
            yield return rendered;
            Hud.NetworkClick("removeBot");
            yield return null;
            yield return rendered;
            Hud.NetworkClick("applyTeams");
            yield return null;
            yield return rendered;
            Require(room.Lineup.Free && !room.CanStart,"seat still reserved");
        }

        IEnumerator CheckPartner()
        {
            foreach (string key in new[]{"teams","addBot","saveBot","editBot"})
            {
                Hud.NetworkClick(key);
                yield return null;
                yield return rendered;
            }
            Hud.NetworkTab();
            Hud.NetworkTab();
            Require(Hud.NetworkFocus=="strengthStrong","strength focus");
            Hud.NetworkEnter();
            yield return null;
            yield return rendered;
            Hud.NetworkTab();
            Hud.NetworkTab();
            Hud.NetworkTab();
            Require(Hud.NetworkFocus=="styleDefend","style focus");
            Hud.NetworkEnter();
            yield return Shot("partner-edit");
            Hud.CheckLabels();
            Require(Hud.VisibleResult(T("networkHud.plan.every.s.first", ("seconds", 3), ("building", T("networkHud.tower.upgrade")))),"edited priorities");
            foreach (string key in new[]{"saveBot","editBot","strengthEasy","back"})
            {
                Hud.NetworkClick(key);
                yield return null;
                yield return rendered;
            }
            Require(Hud.VisibleResult(T("networkHud.strong")+" · "+T("networkHud.defence")) && room.Lineup.Free,"cancel partner edit");
            Hud.NetworkClick("applyTeams");
            yield return Shot("partner-lobby");
            Hud.CheckLabels();
            Require(room.CanStart && Hud.VisibleResult(T("networkHud.strong")+" · "+T("networkHud.defence")),"partner not confirmed");
            Hud.NetworkClick("primary");
            yield return Until(()=>view.Coop?.Connected==true,"partner start");
            view.Begin();
            view.Advance(TimeSpan.FromSeconds(3));
            var order=view.Game.Mission.Capture().Commands.Single();
            Require(order.Author==CoopOrders.Partner && order.Step==30 &&
                order.Work.Kind==WorkKind.TowerUpgrade && room.GuestName==null,"partner simulation");
            Debug.Log($"LanCheck L5 {Screen.width}x{Screen.height} {order.Author} {order.Work.Kind} step={order.Step}");
            yield return Shot("partner-game");
            view.LeaveNetwork();
        }

        IEnumerator CheckTeams(bool host)
        {
            int revision=room.Revision;
            Hud.NetworkClick("teams");
            yield return Shot("teams");
            Hud.CheckTeams(room,host);
            yield return Barrier("teams");
            if (host)
            {
                Require(Hud.NetworkFocus=="memberHost","initial team focus");
                Hud.NetworkTab();
                Hud.NetworkEnter();
                yield return Shot("select");
                Require(Hud.NetworkFocus=="move","keyboard destination");
                Hud.NetworkEnter();
                yield return Shot("split");
                Hud.CheckTeams(room,false);
                Require(Hud.VisibleResult(T("lanLineup.co.op.requires.one.team")),"missing team conflict");
                Hud.NetworkClick("back");
                yield return Shot("teams-cancel");
                Require(Hud.NetworkFocus=="teams" && room.CanStart && room.Revision==revision &&
                    room.Lineup.Host==LanTeam.Blue,"cancel changed lineup");
                Hud.NetworkEnter();
                foreach (string key in new[]{"memberHost","move","memberGuest","move"})
                {
                    yield return null;
                    yield return rendered;
                    Hud.NetworkClick(key);
                }
                yield return Shot("team-draft");
                Hud.CheckTeams(room,true);
                Require(room.Lineup.Host==LanTeam.Blue && room.CanStart,"draft leaked");
                Hud.NetworkClick("applyTeams");
            }
            yield return Until(()=>room.Revision==revision+1,"team sync");
            yield return Shot("team-applied");
            Require(!room.Ready && room.Lineup.Count(LanTeam.Red)==2,"team mismatch");
            if (!host)
            {
                Hud.CheckTeams(room,false);
                Require(Hud.VisibleResult(T("networkHud.lobby.team", ("team", LanLineup.Name(LanTeam.Red)), ("members", 2), ("seats", room.Options.Seats))),"guest did not follow host");
                Hud.NetworkEnter();
            }
            yield return Shot("team-lobby");
            Hud.CheckLobby(room);
            yield return Barrier("team-lobby");
            if (!host) Hud.NetworkClick("primary");
            yield return Until(()=>room.Ready,"ready after team change");
            yield return null;
            yield return rendered;
            Debug.Log($"LanCheck L4 {role} {Screen.width}x{Screen.height} revision={room.Revision} red={room.Lineup.Count(LanTeam.Red)}");
        }

        IEnumerator Enter(string key)
        {
            for (int i=0;i<20 && Hud.NetworkFocus!=key;i++) Hud.NetworkTab();
            Require(Hud.NetworkFocus==key,"keyboard focus "+key);
            Hud.NetworkEnter();
            yield return null;
            yield return rendered;
        }

        IEnumerator CheckAssignment(bool host,bool move)
        {
            string tag=move ? "moved" : "mixed";
            room.SetAlias(host ? "Alexander" : "Jürgen");
            if (host) room.Open();
            yield return Barrier(tag+"open");
            if (!host)
            {
                room.Search(Time.unscaledTimeAsDouble);
                room.Join("127.0.0.1",Time.unscaledTimeAsDouble);
            }
            yield return Until(()=>room.Page==LanPage.Lobby && room.GuestName!=null,tag+" join");
            yield return null;
            yield return rendered;
            int revision=room.Revision;
            if (!host) yield return Enter("primary");
            yield return Until(()=>room.Ready,tag+" ready");
            if (host)
            {
                foreach (string key in new[]{"teams","addBot","saveBot","villages","assign"})
                    yield return Enter(key);
                yield return Enter("assignPartner");
                yield return Enter("miefburg");
                Require(Hud.VisibleResult(T("lanLineup.mushroom.village.is.empty.assign")) && Hud.VisibleResult(T("networkHud.cannot.apply")),"empty village");
                yield return Shot(tag+"-empty");
                Hud.CheckLabels();
                yield return Enter("back");
                Require(room.Ready && room.Revision==revision && !room.WithPartner,"cancelled assignment");
                yield return Enter("assign");
                yield return Enter("applyAssignment");
            }
            yield return Until(()=>room.Revision==revision+1,tag+" initial assignment");
            Require(!room.Ready && !room.CanStart && room.Lineup.Allies==CoopSeat.Partner,"initial villages");
            yield return Shot(tag+"-lobby");
            Hud.CheckLobby(room);
            if (!host) yield return Enter("primary");
            yield return Until(()=>room.Ready,tag+" renewed");
            foreach (string key in new[]{"teams","villages","assign"}) yield return Enter(key);
            yield return Barrier(tag+"draft");
            if (host)
            {
                if (move)
                {
                    yield return Enter("assignGuest");
                    yield return Enter("pilzdorf");
                }
                yield return Shot(tag);
                Hud.CheckLabels();
                Require(room.Ready && room.Lineup.Allies==CoopSeat.Partner,"preview changed room");
                yield return Enter("applyAssignment");
                Require(room.CanStart!=move,"unexpected start gate");
            }
            if (move) yield return Until(()=>room.Revision==revision+2,"move sync");
            if (!host)
            {
                yield return Shot(tag);
                Hud.CheckLabels();
                Require(Hud.VisibleResult("Alexander") && Hud.VisibleResult("Jürgen") &&
                    Hud.VisibleResult("Pip") && Hud.VisibleResult(T("networkHud.view.only")) && Hud.NetworkFocus=="back","guest assignment");
                for (int i=0;i<3;i++) yield return Enter("back");
                if (move) yield return Enter("primary");
            }
            yield return Until(()=>room.Ready,tag+" final ready");
            yield return Barrier(tag+"start");
            if (host) yield return Enter("primary");
            yield return Until(()=>view.Coop?.Connected==true,tag+" game");
            yield return Barrier(tag+"play");
            if (!host) view.Place(WorkKind.Wall,LastGap.Gap);
            yield return Until(()=>view.Board.Sections.Length==1,tag+" wall");
            int village=move ? 1 : 0;
            void CheckStock()
            {
                Require(view.LocalVillage==(host ? 0 : village) && view.Game.Allies==room.Lineup.Allies &&
                    view.Board.Stock(village).Equals(default(Materials)) &&
                    view.Board.Stock(1-village).Equals(new Materials(6,2)) &&
                    view.Board.Sections.Single().Order.Village==village,"wrong stock or assignment");
            }
            CheckStock();
            if (host) view.Coop.Submit(view.Game,new CoopRequest { Action=WorkAction.Cancel, OrderId=1 });
            yield return Until(()=>view.Coop.Current.HostResult=="coop.owner","order ownership");
            yield return Barrier(tag+"drop");
            if (!host) view.Coop.Disconnect();
            yield return Until(()=>room.Page==LanPage.Lost,tag+" lost");
            yield return Shot(tag+"-lost");
            yield return Barrier(tag+"lost");
            if (!host) yield return Enter("retry");
            yield return Until(()=>view.Coop.Connected && view.Board.Sections.Length==1,tag+" resume");
            CheckStock();
            yield return Shot(tag+"-stock");
            yield return Barrier(tag+"resume");
            if (!host) view.Coop.Submit(view.Game,new CoopRequest { Action=WorkAction.Cancel, OrderId=1 });
            yield return Until(()=>view.Board.Sections.Single().State==WorkState.Cancelled,tag+" refund");
            Require(view.Board.Stock(village).Equals(new Materials(6,2)),"missing refund");
            if (host)
            {
                view.Begin();
                view.Advance(TimeSpan.FromSeconds(7));
            }
            yield return Until(()=>view.Game.Step>=70,tag+" partner");
            Require(view.Game.Mission.Capture().Commands.Any(c=>c.Author==CoopOrders.Partner &&
                c.Work.Village==1),"partner assignment");
            Debug.Log($"LanCheck L7 {role} {tag} {Screen.width}x{Screen.height} revision={room.Revision} wall={village} resume, refund, KI=1");
            yield return Barrier(tag+"end");
            view.LeaveNetwork();
        }

        IEnumerator CheckVillages(bool host)
        {
            if (!host) yield return Enter("primary");
            yield return Until(()=>room.Ready,"ready before villages");
            int revision=room.Revision;
            yield return Enter("teams");
            yield return Enter("villages");
            yield return Shot("villages");
            Hud.CheckVillages(room);
            yield return Barrier("villages");
            if (host)
            {
                yield return Enter("separate");
                yield return Enter("back");
                yield return Enter("villages");
                yield return Enter("applyVillage");
                Require(room.Ready && room.Revision==revision && !room.Lineup.Separate,"discard or unchanged choice");
                yield return Enter("teams");
                yield return Enter("villages");
                yield return Enter("separate");
                yield return Shot("separate");
                Hud.CheckVillages(room);
                Require(room.Ready && !room.Lineup.Separate,"leaked draft");
                yield return Enter("applyVillage");
            }
            yield return Until(()=>room.Revision==revision+1,"village sync");
            Require(!room.Ready && room.Lineup.Separate,"wrong village or stale ready");
            if (!host)
            {
                yield return Shot("separate");
                Hud.CheckVillages(room);
                yield return Enter("back");
                yield return Enter("back");
                yield return Enter("primary");
            }
            yield return Until(()=>room.Ready,"ready after villages");
            yield return Shot("separate-lobby");
            yield return Barrier("separate-lobby");
            if (host) yield return Enter("primary");
            yield return Until(()=>view.Coop?.Connected==true,"separate start");
            yield return Barrier("separate-start");
            if (!host) view.Place(WorkKind.Wall,LastGap.Gap);
            yield return Until(()=>view.Board.Sections.Length==1,"guest wall");
            Require(view.Board.Separate && view.Board.Free.Equals(new Materials(6,2)) &&
                view.Board.AllyFree.Equals(default(Materials)) && view.Board.Sections.Single().Order.Village==1 &&
                view.LocalVillage==(host ? 0 : 1),"wrong village debited");
            yield return Shot("separate-stock");
            yield return Barrier("stock");
            if (!host) view.Coop.Disconnect();
            yield return Until(()=>room.Page==LanPage.Lost,"separate loss");
            yield return Shot("separate-lost");
            yield return Barrier("separate-lost");
            if (!host) Hud.NetworkClick("retry");
            yield return Until(()=>view.Coop.Connected && view.Board.Sections.Length==1,"separate reconnect");
            Require(room.Lineup.Separate && view.Board.Free.Equals(new Materials(6,2)) &&
                view.Board.AllyFree.Equals(default(Materials)),"lost village stock");
            yield return Barrier("separate-resume");
            if (host) view.Place(WorkKind.TowerUpgrade,LastGap.Tower);
            yield return Until(()=>view.Board.Sections.Length==2,"host tower");
            Require(view.Board.Free.Equals(default(Materials)) && view.Board.AllyFree.Equals(default(Materials)),
                "wrong final stock");
            Debug.Log($"LanCheck L6 {role} {Screen.width}x{Screen.height} revision={room.Revision} guest wall, resume, host tower");
            yield return Barrier("separate-end");
            view.LeaveNetwork();
        }

        IEnumerator CheckRules(bool host)
        {
            int revision=room.Revision;
            yield return null;
            yield return rendered;
            Hud.NetworkClick("rules");
            yield return Shot("rules");
            Hud.CheckRules(room,60);
            yield return Barrier("rules");
            if (host)
            {
                Require(Hud.NetworkFocus=="decrease","rules focus");
                Hud.NetworkTab();
                Hud.NetworkEnter();
                yield return Shot("rules-draft");
                Hud.CheckRules(room,180);
                Hud.NetworkClick("back");
                yield return Shot("rules-cancel");
                Require(Hud.NetworkFocus=="rules" && room.CanStart && room.Revision==revision &&
                    room.Options.BuildSeconds==60,"cancel changed rules");
                Hud.NetworkEnter();
                yield return null;
                yield return rendered;
                Hud.NetworkClick("defaults");
                yield return Shot("rules-reset");
                Hud.CheckRules(room,45);
                Require(room.CanStart && room.Options.BuildSeconds==60,"reset leaked before apply");
                Hud.NetworkTab();
                Require(Hud.NetworkFocus=="applyRules","apply focus");
                Hud.NetworkEnter();
            }
            yield return Until(()=>room.Revision==revision+1,"reset sync");
            Require(!room.Ready && room.Options.Equals(LanOptions.Default),"reset not applied");
            yield return Shot("defaults");
            if (!host) Hud.CheckRules(room,45);
            yield return Barrier("defaults");
            if (host)
            {
                Hud.NetworkClick("rules");
                yield return null;
                yield return rendered;
                Hud.NetworkEnter();
                yield return Shot("rules-max");
                Hud.CheckRules(room,600);
                Hud.NetworkClick("applyRules");
            }
            yield return Until(()=>room.Revision==revision+2,"rules sync");
            Require(!room.Ready && room.Options.BuildSeconds==600,"wrong final rules");
            yield return Shot("rules-applied");
            if (!host)
            {
                Hud.CheckRules(room,600);
                Hud.NetworkEnter();
                yield return null;
                yield return rendered;
                Hud.NetworkClick("primary");
            }
            yield return Until(()=>room.Ready,"ready after rule change");
            yield return null;
            yield return rendered;
        }

        IEnumerator ContinueFromMenu(bool host)
        {
            if (host)
            {
                yield return Shot("resume-menu");
                Hud.CheckLabels();
                for (int pass=0;pass<2;pass++)
                {
                    yield return Enter("resume");
                    Hud.CheckLabels();
                    yield return Shot("parties");
                    yield return Enter("older");
                    Hud.CheckLabels();
                    yield return Shot("history");
                    Require(Hud.VisibleResult("Mauer am Kessel"),"manual save missing");
                    yield return Enter("pick1");
                    yield return Enter("resumeLobby");
                    Require(room.Resuming && !room.CanStart && !room.GuestPresent,"empty reservation");
                    if (pass==0)
                    {
                        yield return Enter("back");
                        yield return Enter("back");
                    }
                }
                yield return Shot("reserved");
                Hud.CheckLabels();
                Require(Hud.VisibleResult(T("resume.absent")) && room.Restored==null,"premature restore");
            }
            yield return Barrier("continue-search");
            if (!host)
            {
                yield return Enter("search");
                yield return Until(()=>room.Discovery.Games.Any(g=>g.Reserved),"reserved discovery");
                yield return Shot("reserved-search");
                Hud.CheckLabels();
                yield return Enter(room.Discovery.Games.First(g=>g.Reserved).Id);
            }
            yield return Until(()=>room.Page==LanPage.Lobby && room.GuestHere,"returning player");
            yield return Shot("present");
            Hud.CheckLabels();
            Require(room.Resuming && !room.Ready && !room.CanStart && view.Coop==null,"started on join");
            yield return Barrier("continue-present");
            if (!host) yield return Enter("primary");
            yield return Until(()=>room.Ready,"fresh readiness");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("continue-ready");
            Hud.CheckLabels();
            Require(view.Coop==null && room.Restored==null && !room.Started,"advanced while waiting");
            yield return Barrier("continue-ready");
            if (host) yield return Enter("primary");
        }

        IEnumerator CheckRestart(bool host,bool resume)
        {
            var args=Environment.GetCommandLineArgs();
            bool replace=args.Contains("-replaceProfile") && !args.Contains("-rebound");
            string tag=replace ? "replace" : args.Contains("-rebound") ? "rebound" : resume ? "resume" : "reference";
            bool fromMenu=args.Contains("-continueLan");
            room.SetAlias(resume ? "Robin" : "Kim");
            if (fromMenu) yield return ContinueFromMenu(host);
            else
            {
                if (host) room.Open();
                yield return Barrier(tag+"open");
                if (!host)
                {
                    room.Search(Time.unscaledTimeAsDouble);
                    room.Join("127.0.0.1",Time.unscaledTimeAsDouble);
                }
                yield return Until(()=>room.Page==LanPage.Lobby && room.GuestName!=null,"lobby");
                if (!host)
                {
                    if (replace)
                    {
                        Hud.NetworkClick("details");
                        yield return Shot("profile-details");
                        Hud.CheckLabels();
                        Require(Hud.VisibleResult(room.LocalProfile.Substring(0,10)),"missing profile identifier");
                        Hud.NetworkClick("details");
                    }
                    room.Toggle(room.Revision);
                }
                yield return Until(()=>room.Ready,"ready");
                if (host) room.Start();
            }
            yield return Until(()=>view.Coop?.Connected==true,"connected");
            yield return Barrier(tag+"start");
            Require((view.Coop.Archive!=null)==host,"guest archive");
            if (host && !fromMenu)
            {
                if (!resume)
                {
                    view.Begin();
                    view.Advance(TimeSpan.FromSeconds(35));
                    view.Place(WorkKind.Wall,LastGap.Gap);
                    view.Advance(TimeSpan.FromSeconds(11));
                    view.SaveOrLoad(false);
                    Hud.SaveInput(_=>false,"Mauer am Kessel");
                    yield return Shot("save");
                    Hud.CheckLabels();
                    Require(Hud.VisibleResult("Mauer am Kessel"),"save name");
                }
                else
                {
                    view.SaveOrLoad(true);
                    yield return Shot("list");
                    Hud.CheckLabels();
                    Require(Hud.VisibleResult(T("save.auto")),"exit save");
                    for (int i=0;i<6 && !Hud.VisibleResult("Mauer am Kessel");i++)
                    {
                        Hud.SaveInput(k=>k==KeyCode.DownArrow,"");
                        yield return null;
                        yield return rendered;
                    }
                    Require(Hud.VisibleResult("Mauer am Kessel"),"named save");
                    yield return Shot("load");
                    Hud.CheckLabels();
                }
                if (replace)
                {
                    var previous=view.Coop.Archive.Party;
                    Hud.SaveInput(k=>k==KeyCode.Return,"");
                    yield return Shot("profile-reserved");
                    Hud.CheckLabels();
                    Require(Hud.VisibleResult(T("profile.scope")),"missing profile confirmation");
                    Hud.SaveInput(k=>k==KeyCode.Escape,"");
                    Require(Hud.Modal && view.Coop.Archive.Party==previous && view.Game.Step==0,"cancel changed game");
                    Hud.SaveInput(k=>k==KeyCode.Return,"");
                    Hud.SaveInput(k=>k==KeyCode.Tab,"");
                    yield return Shot("profile-confirm");
                    Hud.CheckLabels();
                }
                Hud.SaveInput(k=>k==KeyCode.Return,"");
                Require(!Hud.Modal && view.Coop.SaveError==null,"save or load failed");
            }
            yield return Until(()=>view.Game.Step==460,"wave checkpoint");
            if (fromMenu)
            {
                Require(view.Game.Mission.Wave==room.ResumeWave && view.Game.MapId==LastGap.Id &&
                    view.Game.Allies==room.Lineup.Allies,"restored mission mismatch");
                Debug.Log($"LanCheck N3 {role} step={view.Game.Step} wave={room.ResumeWave} map={view.Game.MapId} villages={view.Game.Allies}");
            }
            var wall=view.Board.Sections.Single();
            Require(view.Game.Mission.Phase==MissionPhase.Attack && wall.Progress>0 &&
                wall.Progress<wall.Order.WorkSteps && wall.Reserved.Stone>0,"partial wall");
            yield return Shot(tag+"-wave");
            yield return Barrier(tag+"wave");
            string log=Path.Combine(folder,role+"-"+tag+".txt");
            using (var output=new StreamWriter(log))
            using (var sha=System.Security.Cryptography.SHA256.Create())
            {
                for (int i=0;i<=60;i++)
                {
                    if (i>0 && host) view.Advance(SimulationTime.StepDuration);
                    if (i>0) yield return Until(()=>view.Game.Step==460+i,"step "+i);
                    var snap=view.Game.Capture();
                    var section=view.Board.Sections.Single();
                    var bytes=System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(snap));
                    string digest=Convert.ToBase64String(sha.ComputeHash(bytes));
                    string line=$"step={snap.Step} wave={snap.Mission.Wave} rng={snap.RandomState} progress={section.Progress} reserved={section.Reserved.Stone}/{section.Reserved.Wood} sha256={digest}";
                    output.WriteLine(line);
                    if (i==0 || i==60) Debug.Log("LanCheck N1 "+tag+" "+role+" "+line);
                    yield return Barrier(tag+i);
                }
            }
            yield return Barrier(tag+"done");
            Debug.Log($"LanCheck passed {role} {tag} {Screen.width}x{Screen.height} {Application.buildGUID}");
            Application.Quit(0);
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
            var args=Environment.GetCommandLineArgs();
            if (host && args.Contains("-checkLanSave") && !args.Contains("-resumeSave"))
            {
                var store=view.LocalSaves;
                store.Apply(0,"Fips",0);
                store.Save(Guid.NewGuid().ToString("N"),view.Game.Capture(),new byte[]{1});
            }
            if (args.Contains("-continueLan"))
            {
                view.OpenMainMenu();
                if (host)
                {
                    Hud.CheckMenuLayout(MenuFlow.Page.Main,"continue");
                    Hud.ClickMenu("continue");
                    Require(view.OwnsMission && view.Network==null && view.Game!=original,"solo before newer LAN");
                    view.OpenMainMenu();
                }
                Hud.ClickMenu("network");
            }
            else
            {
                float scale=Mathf.Min(Screen.width/1220f,Screen.height/720f);
                Require(view.HandleHud(new Vector3(Screen.width/2f+505*scale,Screen.height-84*scale),true)
                    && view.Network!=null,"workshop network button");
            }
            room=view.Network;
            yield return Until(()=>!room.PreparingProfile,"local profile");
            Require(room.LocalProfile!=null,"profile unavailable");
            yield return null;
            yield return rendered;
            Debug.Log($"LanCheck {role} language={Words.Current.Language}");
#if GTD_G7
            if (args.Contains("-checkLanEarth"))
            {
                yield return CheckEarth(host,args.Contains("-splitVillages"));
                yield break;
            }
#endif
            if (Environment.GetCommandLineArgs().Contains("-checkLanSave"))
            {
                yield return CheckRestart(host,Environment.GetCommandLineArgs().Contains("-resumeSave"));
                yield break;
            }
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
                Debug.Log("LanCheck host LAN address available="+(room.Discovery.Address!=T("lanDiscovery.no.lan.found")));
                yield return Shot("open");
                yield return CheckFreeSeat();
                Hud.NetworkClick("details");
                yield return Shot("details");
                Hud.NetworkClick("details");
            }
            yield return Barrier("available");
            if (!host)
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
            yield return CheckDraw(host);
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
            yield return CheckRules(host);
            yield return CheckTeams(host);
            if (host) Hud.NetworkClick("primary");
            yield return Until(()=>view.Coop?.Connected==true,"start");
            var rules=view.Game.Mission.Rules;
            Require(rules.BuildSeconds==600 && rules.ThawStep==0 && view.Game.Construction.CrossingState==Crossing.Dry &&
                view.Game.Mission.Cauldron==rules.CauldronHealth && view.Game.Mission.Phase==MissionPhase.Planning,"lobby rules");
            Debug.Log($"LanCheck L3 {role} {Screen.width}x{Screen.height} revision={room.Revision} protection={rules.BuildSeconds} weather={view.Game.Construction.CrossingState} cauldron={view.Game.Mission.Cauldron}");
            Debug.Log($"LanCheck L1 {role} {Screen.width}x{Screen.height} revision={room.Revision} options={room.Options.Encode()}");
            yield return Barrier("play");
            view.Place(WorkKind.Wall,LastGap.Gap);
            yield return Until(()=>!string.IsNullOrEmpty(view.Coop.Current.GuestResult) &&
                !string.IsNullOrEmpty(view.Coop.Current.HostResult),"collision");
            var state=view.Coop.Current;
            var work=view.Board.Sections.Single();
            Require(view.Game.Step==0 && view.Board.Free.Equals(default(Materials)) &&
                work.Reserved.Equals(new Materials(6,2)) && state.Snapshot.Pending.Length==1 &&
                new[]{state.HostResult,state.GuestResult}.Count(r=>r=="coop.accepted")==1,"one charge");
            Debug.Log($"LanCheck {role} collision host={state.HostResult} guest={state.GuestResult} pending=1 free=0/0 reserved=6/2");
            yield return Shot("collision");
            Require(Hud.VisibleResult(Words.Feedback(host ? state.HostResult : state.GuestResult)),"missing order feedback");
            yield return Barrier("drop");
            if (!host) view.Coop.Disconnect();
            yield return Until(()=>room.Page==LanPage.Lost,"loss");
            yield return Shot("lost");
            yield return Barrier("lost");
            if (!host) Hud.NetworkClick("retry");
            yield return Until(()=>view.Coop.Connected && view.Board.Sections.Length==1,"reconnect");
            Require(room.Lineup.Count(LanTeam.Red)==2,"team lost on resume");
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
            yield return CheckVillages(host);
            yield return Barrier("left");
            yield return CheckAssignment(host,false);
            yield return Barrier("second-assignment");
            yield return CheckAssignment(host,true);
            yield return Barrier("after-assignments");
            if (host)
            {
                Hud.NetworkClick("host");
                yield return null;
                yield return rendered;
                yield return CheckPartner();
            }
            yield return null;
            yield return rendered;
            Hud.NetworkClick("back");
            Require(view.Network==null && view.Game==original,"return");
            // Simulate a missing installation without deleting any player assets.
            // Both processes run the ordinary handshake and render the same HUD.
            using var fixture=new LanRoom("map-check",installedMap:host ? LanOptions.LastGapId : "",
                profilePath:Path.Combine(folder,role+".key"));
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
            Require(Hud.VisibleResult(T("networkHud.matching.maps.matching.map", ("count", 0))),"missing empty draw");
            Hud.CheckMapConflict(room);
            Hud.NetworkClick("back");
            Hud.DrawNetwork(room,()=>{});
            Hud.NetworkClick("rules");
            yield return Shot("rules-blocked",true);
            Hud.CheckMapConflict(room);
            Hud.CheckRules(room,45);
            yield return Barrier("blocked");
            Debug.Log($"LanCheck passed {role} direct, discovery, resume, solo {Application.buildGUID}");
            Application.Quit(0);
        }
    }
}
#endif
