using static Grimbel.Map.Words;
using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using LanInput = UnityEngine.Input;

namespace Grimbel.Map
{
    internal sealed partial class MissionHud
    {
        // The approved illustrations are also the source atlas. Reuse the blank wood,
        // parchment and enamel beside the example strings for live, scalable type.
        readonly Dictionary<(string, Rect), Sprite> networkArt = new();
        readonly List<(string key, Rect area, Action run)> controls = new();
        LanPage? lastPage;
        string active, edit, draft, firstRoomId;
        bool details, editingRules;
        LanOptions? optionsDraft;
        LanLineup? teamDraft;
        CoopPartner? partnerDraft;
        VillageMode? villageDraft;
        VillageAssignment? assignmentDraft;
        CoopSeat selectedPlayer, selectedManager;
        int draftRevision;
        int offset;
        int partyIndex, saveIndex;
        bool history;
        float unit, ox, oy;
        double clock;

        Rect Area(float x, float y, float w, float h) => new(ox+x*unit,oy+y*unit,w*unit,h*unit);

        WorkshopImage ArtPart(string source, Rect region, Rect destination)
        {
            if (!networkArt.TryGetValue((source,region),out var sprite))
            {
                var tex=Resources.Load<Texture2D>("A2/Lan"+source);
                var rect=new Rect(region.x*tex.width/960,(540-region.yMax)*tex.height/540,
                    region.width*tex.width/960,region.height*tex.height/540);
                sprite=Sprite.Create(tex,rect,Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
                networkArt.Add((source,region),sprite);
            }
            var pic=Element(panels,images++,destination,Color.white);
            pic.sprite=sprite;
            return pic;
        }

        void TypeAt(float x,float y,float w,string value,int size,Color tint,bool title=false,bool center=true)
        {
            int pixels=Mathf.RoundToInt(unit*size);
            Label(ox+x*unit,oy+y*unit-4,w*unit,value,pixels,tint,title,center);
        }

        void Plate(Art art,float x,float y,float w,float h)
        {
            var r=Area(x,y,w,h);
            Paint(art,r.x,r.y,r.width,r.height);
        }

        void Hit(string id,Rect rect,Action action)
        {
            controls.Add((id,rect,action));
            buttons.Add((rect,()=>{active=id; action();}));
        }

        void Command(string id,string label,float x,float y,float w,float h,Action action,Art style=Art.Schild,int size=19)
        {
            Plate(style,x,y,w,h);
            TypeAt(x+7,y+(h-size)/2,w-14,label,size,style==Art.Aktion ? Ink : Paper);
            if (action!=null) Hit(id,Area(x,y,w,h),action);
        }

        void Heading(string label,float x,float y,float w,float h)
        {
            Plate(Art.Schild,x,y,w,h);
            TypeAt(x+18,y+(h-39)/2,w-36,label,39,Paper,true);
        }

        void Back(LanRoom room,Action close)
        {
            if (assignmentDraft.HasValue)
            {
                if (selectedManager != 0) { active="assign"+selectedManager; selectedManager=default; }
                else { assignmentDraft=null; active="assign"; }
                return;
            }
            if (villageDraft.HasValue) { villageDraft=null; active="villages"; return; }
            if (partnerDraft.HasValue)
            {
                partnerDraft=null;
                active=teamDraft.Value.Computer==LanTeam.None ? "addBot" : "editBot";
                return;
            }
            if (teamDraft.HasValue) { teamDraft=null; selectedPlayer=default; active="teams"; return; }
            if (optionsDraft.HasValue)
            {
                room.CancelPreview();
                optionsDraft=null;
                active=editingRules ? "rules" : "maps";
                return;
            }
            if (edit is "name" or "alias") { edit=null; return; }
            if (details) { details=false; return; }
            switch (room.Page)
            {
                case LanPage.Menu: lastPage=null; close(); break;
                case LanPage.Lobby when room.Host && room.Resuming: room.BackToSaves(); break;
                case LanPage.Saves when history: history=false; active="older"; break;
                case LanPage.Address:
                case LanPage.Connecting:
                case LanPage.Lost when !room.Host: room.Search(Now); break;
                default: room.Menu(); break;
            }
        }

        void Cycle(int step)
        {
            if (controls.Count==0) return;
            int index=controls.FindIndex(c=>c.key==active);
            active=controls[(index+step+controls.Count)%controls.Count].key;
        }

        void Activate() => controls.Find(c=>c.key==active).run?.Invoke();

        internal Action SaveWhileWaiting;

        internal void NetworkInput(LanRoom room,Action close)
        {
            if (lastPage!=room.Page) return;
            if (saveSession!=null)
            {
                SaveInput(LanInput.GetKeyDown,LanInput.inputString);
                if (saveSession!=null) Input(LanInput.mousePosition,LanInput.GetMouseButtonDown(0));
                return;
            }
            if (room.Page==LanPage.Lost && room.Host && LanInput.GetKeyDown(KeyCode.F5))
            {
                SaveWhileWaiting?.Invoke();
                return;
            }
            if (LanInput.GetKeyDown(KeyCode.Escape)) { Back(room,close); return; }
            if (LanInput.GetKeyDown(KeyCode.Tab) || LanInput.GetKeyDown(KeyCode.RightArrow) || LanInput.GetKeyDown(KeyCode.DownArrow))
                Cycle(LanInput.GetKey(KeyCode.LeftShift) ? -1 : 1);
            else if (LanInput.GetKeyDown(KeyCode.UpArrow) || LanInput.GetKeyDown(KeyCode.LeftArrow)) Cycle(-1);
            else if (LanInput.GetKeyDown(KeyCode.Return) || LanInput.GetKeyDown(KeyCode.KeypadEnter) ||
                edit==null && LanInput.GetKeyDown(KeyCode.Space)) Activate();
            else if (edit!=null)
            {
                foreach (char c in LanInput.inputString)
                {
                    if (c=='\b' && draft.Length>0) draft=draft.Substring(0,draft.Length-1);
                    else if (draft.Length<(edit=="ip" ? 15 : 24) &&
                        (edit=="ip" ? char.IsDigit(c) || c=='.' : LanRoom.Valid("a"+c))) draft+=c;
                }
            }
            if (room.Page==LanPage.Search && LanInput.mouseScrollDelta.y!=0)
            {
                offset+=LanInput.mouseScrollDelta.y>0 ? -1 : 1;
                firstRoomId=null;
            }
            if (lastPage==room.Page) Input(LanInput.mousePosition,LanInput.GetMouseButtonDown(0));
        }

        void Ambient(string scene)
        {
            // The scene mesh omits the label rectangles. Back those holes with blank timber.
            ArtPart("Search",new Rect(323,438,275,49),Area(0,0,960,540));
            var art=ArtPart(scene,new Rect(0,0,960,540),Area(0,0,960,540));
            if (Reduced) { art.AnimateScene(scene,0,0); return; }
            float t=(float)clock;
            float look=scene=="Search" ? Pulse(clock-found) : 0;
            float nod=scene=="Lobby" ? Pulse(clock-changed) : 0;
            art.AnimateScene(scene,t,look+nod);
            for (int i=0;i<12;i++)
            {
                float x=(i%2==0 ? 44 : 914)+31*Mathf.Sin(.47f*t+i*7);
                float y=40+i*36+16*Mathf.Cos(.58f*t+i*13);
                Glow(x,y,5+2*Mathf.Sin(t*2+i),Gold);
            }
            float lamp=23+2*Mathf.Sin(7*t)+2*Mathf.Cos(13*t);
            if (scene=="Menu") { Glow(60,200,lamp,Gold); Glow(154,190,lamp,Gold); }
            if (scene=="Search") { Glow(42,221,lamp,Gold); Glow(935,239,lamp,Gold); }
            if (scene=="Lobby") { Glow(45,161,lamp,Gold); Glow(863,64,lamp,Gold); }
        }

        double found,changed;
        static float Pulse(double age) => age>=0 && age<.85 ? Mathf.Sin((float)age*3.696f) : 0;
        void Glow(float x,float y,float radius,Color color)
        {
            var r=Area(x-radius,y-radius,radius*2,radius*2);
            Element(panels,images++,r,color).Pose(WorkshopImage.Layer.Glow);
        }

        internal void DrawNetwork(LanRoom room,Action close)
        {
            Layout();
            BeginFrame();
            controls.Clear();
            if (lastPage!=room.Page)
            {
                active=edit=firstRoomId=null;
                assignmentDraft=null;
                selectedManager=default;
                villageDraft=null;
                optionsDraft=null;
                teamDraft=null;
                partnerDraft=null;
                selectedPlayer=default;
                details=false;
                offset=0;
                lastPage=room.Page;
                if (room.Page==LanPage.Saves) { partyIndex=saveIndex=0; history=false; }
                if (room.Page==LanPage.Address) { edit="ip"; draft=room.Address; }
            }
            unit=Mathf.Min(width/960,height/540);
            ox=(width-960*unit)/2;
            oy=(height-540*unit)/2;
            clock=Now;
            found=room.Discovery?.FoundAt ?? double.NegativeInfinity;
            changed=room.ChangedAt;
            Box(0,0,width,height,new Color32(15,35,34,255));
            void Return() => Back(room,close);
            switch (room.Page)
            {
                case LanPage.Menu:
                    Ambient("Menu");
                    Heading(T("networkHud.network.game"),237,8,490,93);
                    if (room.PreparingProfile || room.ErrorKey == "profile.unavailable")
                    {
                        Command("",room.Error ?? T("profile.preparing"),215,375,530,72,null);
                        Command("profileBack",T("networkHud.back"),14,478,157,54,Return);
                        break;
                    }
                    for (int i=0;i<2;i++)
                    {
                        bool host=i==0;
                        float x=105+392*i;
                        ArtPart("Menu",new Rect(118,346,26,28),Area(x+11,342,334,36));
                        TypeAt(x+10,347,337,host ? T("networkHud.host.your.own.game") : T("networkHud.find.your.friends.on.the"),21,Ink);
                        Plate(Art.Aktion,x+23,381,314,72);
                        TypeAt(x+32,400,295,host ? T("networkHud.host.game") : T("networkHud.join.game"),27,Ink);
                        Hit(host ? "host" : "search",Area(x-10,108,380,365),host ? room.Open : ()=>room.Search(Now));
                    }
                    void Alias()
                    {
                        if (edit==null) { edit="alias"; draft=""; }
                        else { room.SetAlias(draft); edit=null; }
                    }
                    Command("resume",T("resume.title"),281,472,320,61,
                        ()=>room.Browse(CoopSession.OpenArchive(room)),Art.Start,22);
                    Command("alias",edit=="alias" ? draft+"|" : room.Alias ?? T("networkHud.change.player.name"),
                        711,478,235,54,Alias,Art.Schild,17);
                    Command("back",T("networkHud.back"),14,478,157,54,Return);
                    if (room.Error!=null) Command("",room.Error,174,292,612,54,null);
                    break;
                case LanPage.Saves:
                    SavedParties(room,Return);
                    break;
                case LanPage.Search:
                    Search(room,Return);
                    break;
                case LanPage.Lobby:
                    if (assignmentDraft.HasValue) Assignments(room,Return);
                    else if (villageDraft.HasValue) Villages(room,Return);
                    else if (partnerDraft.HasValue) PartnerEditor(room,Return);
                    else if (teamDraft.HasValue) Teams(room,Return);
                    else if (optionsDraft.HasValue && editingRules) Rules(room,Return);
                    else if (optionsDraft.HasValue) MapPreview(room,Return);
                    else Lobby(room,Return);
                    break;
                case LanPage.Address:
                case LanPage.Connecting:
                case LanPage.Lost:
                    Ambient("Search");
                    Heading(room.Host ? T("networkHud.network.game") : T("networkHud.join.game"),248,20,421,105);
                    ArtPart("Search",new Rect(323,438,275,49),Area(112,160,737,337));
                    Plate(Art.Tafel,99,140,770,375);
                    if (room.Page==LanPage.Saves) { partyIndex=saveIndex=0; history=false; }
                if (room.Page==LanPage.Address)
                    {
                        TypeAt(150,185,665,T("networkHud.address.from.connection.details"),26,Paper,true);
                        Plate(Art.Pergament,245,237,480,72);
                        TypeAt(265,258,440,draft+"|",25,Ink);
                        TypeAt(127,338,710,room.Error ?? T("networkHud.host.s.local.ipv.address"),19,Gold);
                        Command("join",T("networkHud.join"),517,401,264,66,()=>room.Join(draft,Now),Art.Aktion);
                        Command("back",T("networkHud.back"),173,401,245,66,Return);
                    }
                    else if (room.Page==LanPage.Connecting)
                    {
                        TypeAt(155,248,650,T("networkHud.connecting"),27,Paper,true);
                        Command("back",T("networkHud.cancel"),327,391,315,66,Return);
                    }
                    else
                    {
                        TypeAt(133,211,698,room.Host ? T("profile.absent",("name",room.GuestName)) : T("networkHud.no.connection"),27,Paper,true);
                        TypeAt(125,275,715,room.LeaveFailed ? T("networkHud.save.failed.check.free.space") :
                            room.Host ? T("networkHud.game.paused.the.guest.can") : room.Error,20,Gold);
                        if (room.Host) Command("save",T("networkHud.save.f"),310,310,340,60,SaveWhileWaiting);
                        if (!room.Host) Command("retry",T("networkHud.reconnect"),502,375,326,65,()=>room.Reconnect(Now),Art.Aktion);
                        Command("back",room.Host ? T("networkHud.leave.game") : T("networkHud.back.to.game.search"),room.Host ? 310 : 137,375,340,65,Return);
                    }
                    break;
            }
            if (saveSession!=null)
            {
                controls.Clear();
                buttons.Clear();
                for (int i=0;i<texts;i++) labels[i].enabled=false;
                Box(0,0,width,height,new Color(0,0,0,.62f));
                DrawSaves();
            }
            if (controls.Count>0 && controls.All(c=>c.key!=active)) active=controls[0].key;
            foreach (var item in controls)
                if (item.key==active || item.area.Contains(cursor)) FocusFrame(item.area);
            Trim();
        }

        void Search(LanRoom room,Action back)
        {
            Ambient("Search");
            Heading(T("networkHud.join.game"),249,20,420,104);
            ArtPart("Search",new Rect(323,438,275,49),Area(122,198,719,238));
            var browser=room.Discovery;
            var games=browser.Games;
            bool empty=games.Count==0;
            string status=room.Error ?? browser.Warning ?? T("networkHud.searching.the.local.network");
            ArtPart("Search",new Rect(567,168,157,24),Area(190,166,614,29));
            Glow(177,181,9,Mint);
            TypeAt(195,169,610,status,19,Gold,false,false);
            if (empty && clock-room.SearchSince>=1.5)
            {
                TypeAt(150,255,665,T("networkHud.no.games.found.yet"),27,Paper,true);
                TypeAt(150,305,665,T("networkHud.are.you.on.the.same"),21,Paper);
                TypeAt(137,339,690,T("networkHud.hosted.games.will.appear.here"),20,Soft);
            }
            int anchor=games.FindIndex(g=>g.Id==firstRoomId);
            offset=Mathf.Clamp(anchor<0 ? offset : anchor,0,Math.Max(0,games.Count-2));
            firstRoomId=empty ? null : games[offset].Id;
            for (int i=0;i<2 && i+offset<games.Count;i++)
            {
                var g=games[offset+i];
                float y=201+115*i;
                Plate(Art.Pergament,125,y,715,113);
                ArtPart("Search",new Rect(150,214,150,87),Area(151,y+13,150,87));
                TypeAt(313,y+24,272,g.Title,23,Ink,false,false);
                TypeAt(313,y+59,282,g.Host+" · "+LanOptions.MapName,16,Ink,false,false);
                if (g.Reserved) TypeAt(597,y+43,75,T("resume.reserved"),16,Ink);
                else TypeAt(593,y+43,63,"1/2",21,Ink);
                Command(g.Id,T("networkHud.join"),669,y+25,153,62,()=>room.Join(g.Address.ToString(),Now,g),Art.Aktion,18);
            }
            if (games.Count>2)
            {
                Command("previous","‹",320,441,55,49,()=>{offset-=2;firstRoomId=null;});
                TypeAt(375,454,100,$"{offset+1}–{offset+2}/{games.Count}",16,Paper);
                Command("next","›",478,441,55,49,()=>{offset+=2;firstRoomId=null;});
            }
            Command("address",T("networkHud.enter.address"),606,438,226,56,room.EnterAddress);
            Command("back",T("networkHud.back"),142,438,171,56,back);
        }

        void Rules(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading(T("networkHud.game.rules"),234,7,494,90);
            var choice=room.Host ? optionsDraft.Value : room.Options;
            string conflict=room.Conflict(choice);
            if (room.Host && draftRevision!=room.Revision)
                conflict=T("networkHud.roster.changed.reopen.the.rules");
            bool editable=room.Host && conflict==null;

            Plate(Art.Pergament,228,297,224,86);
            TypeAt(241,310,196,choice.Map,22,Ink,true);
            TypeAt(241,346,196,room.Lineup.Mode,16,Ink);
            Plate(Art.Pergament,442,111,426,279);
            Plate(Art.Kessel,461,128,63,65);
            TypeAt(535,134,310,T("networkHud.objective"),23,Ink,true,false);
            TypeAt(535,166,310,choice.Goal,18,Ink,false,false);

            Plate(Art.Sanduhr,461,207,63,78);
            TypeAt(535,205,310,T("networkHud.build.time"),23,Ink,true,false);
            TypeAt(535,238,310,T("networkHud.then.the.first.wave.begins"),17,Ink,false,false);
            TypeAt(597,269,185,choice.Protection,21,Ink);
            if (editable)
            {
                Command("decrease","‹",535,257,56,48,()=>optionsDraft=choice.NextTime(-1),Art.Aktion,25);
                Command("increase","›",788,257,56,48,()=>optionsDraft=choice.NextTime(1),Art.Aktion,25);
            }

            Plate(Art.Sonne,461,311,63,63);
            TypeAt(535,312,310,T("networkHud.weather", ("weather", choice.Weather)),23,Ink,true,false);
            TypeAt(535,346,310,T("networkHud.no.frost.or.thaw"),17,Ink,false,false);
            Command("back",T("networkHud.back"),106,404,editable ? 112 : 247,70,back);
            if (editable)
            {
                Command("defaults",T("networkHud.defaults"),220,404,172,70,()=>optionsDraft=LanOptions.Default,Art.Schild,18);
                Command("applyRules",T("networkHud.apply"),565,397,297,83,()=>
                {
                    if (room.Confirm(choice,draftRevision,Now)) back();
                },Art.Start,24);
            }
            else Command("",conflict==null ? T("networkHud.host.sets.the.rules") : T("networkHud.cannot.apply"),
                565,397,297,83,null,Art.Schild,19);
            if (conflict!=null) Command("",conflict,105,117,335,60,null,Art.Schild,17);
        }

        void MapPreview(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading(room.Host ? T("networkHud.choose.map") : T("networkHud.map.preview"),234,7,494,90);
            var choice=room.Preview ?? (room.Host ? optionsDraft.Value : room.Options);
            bool stale=room.Host && draftRevision!=room.Revision;
            int count=room.Compatible(choice).Count;
            string conflict=stale ? T("networkHud.roster.changed.reopen.map.selection") :
                room.Conflict(choice) ?? (count==0 ? T("networkHud.no.matching.map.check.teams") : null);
            bool editable=room.Host && !stale;
            ArtPart("Search",new Rect(323,438,275,49),Area(68,104,824,378));
            Plate(Art.Tafel,60,96,840,396);
            Plate(Art.Schild,84,116,258,229);
            string quip=DiceCard();
            Plate(Art.Pergament,84,279,258,69);
            TypeAt(95,289,236,T("networkHud.random.map"),21,Ink,true);
            TypeAt(96,317,234,T("networkHud.matching.maps.matching.map", ("count", count)),16,Ink);

            // Only the text-free gate from A2 #267 belongs to the playable map.
            ArtPart("Dice",new Rect(349,122,262,172),Area(354,116,263,173));
            Plate(Art.Pergament,353,279,265,69);
            TypeAt(364,289,243,choice.Map,21,Ink,true);
            TypeAt(363,317,245,room.Lineup.Mode,16,Ink);
            Plate(Art.Kessel,716,117,65,66);
            TypeAt(629,186,238,T("networkHud.players.player", ("count", choice.Seats)),21,Gold,true);
            TypeAt(625,218,248,choice.Goal,18,Paper);
            TypeAt(630,258,236,T("networkHud.map.build.time"),17,Gold);
            TypeAt(683,295,130,T("networkHud.seconds", ("seconds", choice.BuildSeconds)),25,Paper,true);
            if (editable && conflict==null)
            {
                void Adjust(int direction)
                {
                    if (room.Revision!=draftRevision) return;
                    room.CancelPreview();
                    optionsDraft=choice.NextTime(direction);
                }
                Command("shorter","‹",634,285,53,49,()=>Adjust(-1),Art.Aktion,27);
                Command("longer","›",808,285,53,49,()=>Adjust(1),Art.Aktion,27);
                Command("applyMap",T("networkHud.apply.map"),565,405,297,75,()=>
                {
                    if (room.Confirm(choice,draftRevision,Now)) back();
                },Art.Start,23);
            }
            else Command("",conflict!=null ? T("networkHud.cannot.apply") : T("networkHud.host.chooses"),565,405,297,75,null,Art.Schild,21);

            if (editable && count>0)
            {
                void Roll()
                {
                    if (!room.Draw(choice,draftRevision,Now)) return;
                    optionsDraft=room.Preview;
                    ThrowDice(diceMotion.Next(5)==0);
                }
                Command("draw",room.Preview.HasValue && count>1 ? T("networkHud.roll.again") :
                    count==1 ? T("networkHud.show.map") : T("networkHud.roll.for.map"),317,408,242,69,Roll,Art.Aktion,20);
                Hit("dice",Area(84,116,258,232),Roll);
            }
            else Command("",count==0 ? T("networkHud.no.match") : T("networkHud.random.map"),317,409,242,68,null,Art.Schild,19);
            string hint=room.Preview.HasValue ? T("networkHud.preview.s", ("map", choice.Map), ("seconds", choice.BuildSeconds)) :
                count==1 ? T("networkHud.only.this.map.matches.your") : T("networkHud.everyone.needs.the.map.installed");
            TypeAt(87,359,786,conflict ?? quip ?? hint,19,conflict!=null ? Gold : Paper);
            Command("back",T("networkHud.back"),98,408,211,69,back,Art.Schild,22);
        }

        void Badge(LanTeam team,float x,float y,float side)
        {
            bool blue=team==LanTeam.Blue;
            var tint=blue ? new Color32(30,95,172,255) : new Color32(174,35,28,255);
            Element(panels,images++,Area(x,y,side,side),tint).Pose(WorkshopImage.Layer.Crest,blue ? 0 : 1);
        }

        static string StrengthLabel(PartnerStrength value) => value switch
        {
            PartnerStrength.Easy => T("networkHud.easy"), PartnerStrength.Strong => T("networkHud.strong"), _ => T("networkHud.normal")
        };

        static string StyleLabel(PartnerStyle value) => value switch
        {
            PartnerStyle.Build => T("networkHud.building"), PartnerStyle.Defend => T("networkHud.defence"), _ => T("networkHud.balanced")
        };

        static string Profile(CoopPartner partner) => StrengthLabel(partner.Strength)+" · "+StyleLabel(partner.Style);

        void PartnerEditor(LanRoom room,Action back)
        {
            Ambient("Lobby");
            var lineup=teamDraft.Value;
            var partner=partnerDraft.Value;
            bool adding=lineup.Computer==LanTeam.None;
            bool editable=room.Host && draftRevision==room.Revision;
            Heading(adding ? T("networkHud.add.ai") : T("networkHud.edit.ai"),234,7,494,90);
            ArtPart("Search",new Rect(323,438,275,49),Area(99,113,762,276));
            Plate(Art.Tafel,92,105,776,291);
            Plate(Art.Pergament,109,122,209,255);
            Plate(Art.Baumeister,126,136,175,155);
            var team=adding ? lineup.Host : lineup.Computer;
            Badge(team,185,267,57);
            TypeAt(121,330,185,LanLineup.Name(team),22,Ink,true);
            TypeAt(329,121,515,T("networkHud.strength"),23,Paper,true);
            void Strength(PartnerStrength value,float x) =>
                Command("strength"+value,StrengthLabel(value),x,152,168,53,
                    editable ? ()=>partnerDraft=new CoopPartner(value,partner.Style) : null,
                    value==partner.Strength ? Art.Aktion : Art.Schild,20);
            Strength(PartnerStrength.Easy,329);
            Strength(PartnerStrength.Normal,501);
            Strength(PartnerStrength.Strong,673);
            TypeAt(329,210,515,T("networkHud.play.style"),23,Paper,true);
            void Style(PartnerStyle value,Art icon,float x)
            {
                bool chosen=value==partner.Style;
                Plate(chosen ? Art.Aktion : Art.Pergament,x,241,168,91);
                Plate(icon,x+60,246,48,46);
                TypeAt(x+7,297,154,StyleLabel(value),18,Ink);
                if (editable) Hit("style"+value,Area(x,241,168,91),
                    ()=>partnerDraft=new CoopPartner(partner.Strength,value));
            }
            Style(PartnerStyle.Build,Art.Mauer,329);
            Style(PartnerStyle.Balanced,Art.Graben,501);
            Style(PartnerStyle.Defend,Art.Balliste,673);
            string first=partner.Style==PartnerStyle.Build ? T("networkHud.wall") :
                partner.Style==PartnerStyle.Defend ? T("networkHud.tower.upgrade") : T("networkHud.trench");
            TypeAt(327,345,518,editable ? T("networkHud.plan.every.s.first", ("seconds", partner.Seconds), ("building", first)) :
                T("networkHud.slot.changed.return.to.teams"),18,Gold);
            Command("back",T("networkHud.back"),106,404,247,70,back,Art.Schild,22);
            if (editable)
                Command("saveBot",adding ? T("networkHud.add.ai") : T("networkHud.edit.ai"),565,397,297,83,()=>
                {
                    if (draftRevision!=room.Revision) return;
                    teamDraft=lineup.WithRoster(lineup.Guest,adding ? lineup.Host : lineup.Computer,partner);
                    partnerDraft=null;
                    active="applyTeams";
                },Art.Start,24);
        }

        void Teams(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading(room.Host ? T("networkHud.edit.teams") : T("networkHud.teams"),234,7,494,90);
            bool stale=room.Host && draftRevision!=room.Revision;
            bool editable=room.Host && !stale;
            var lineup=editable ? teamDraft.Value : room.Lineup;
            string conflict=room.MapConflict ?? room.TeamConflict(lineup);
            ArtPart("Search",new Rect(323,438,275,49),Area(99,113,762,276));
            Plate(Art.Tafel,92,105,776,291);

            void Column(LanTeam team,float x)
            {
                int count=lineup.Count(team);
                Plate(Art.Schild,x+13,115,336,64);
                Badge(team,x+37,120,54);
                TypeAt(x+96,133,227,T("networkHud.total", ("team", LanLineup.Name(team)), ("members", count), ("seats", room.Options.Seats)),24,Paper,true);
                float y=173;
                void Player(CoopSeat seat,string name,string role)
                {
                    bool selected=selectedPlayer==seat;
                    Plate(selected ? Art.Aktion : Art.Pergament,x,y,362,57);
                    Badge(team,x+12,y+9,39);
                    TypeAt(x+51,y+17,192,name,19,Ink);
                    TypeAt(x+244,y+18,108,role,16,Ink);
                    if (editable) Hit("member"+seat,Area(x,y,362,57),()=>
                    {
                        selectedPlayer=selected ? default : seat;
                        if (!selected) active="move";
                    });
                    y+=58;
                }
                if (lineup.Host==team) Player(CoopSeat.Host,room.HostName,T("networkHud.host"));
                if (lineup.Guest==team) Player(CoopSeat.Guest,room.GuestName,T("networkHud.guest"));
                if (lineup.Computer==team)
                {
                    bool selected=selectedPlayer==CoopSeat.Partner;
                    Plate(selected ? Art.Aktion : Art.Pergament,x,y,362,57);
                    TypeAt(x+9,y+18,114,lineup.Partner.Name+T("networkHud.ai"),18,Ink);
                    if (editable) Hit("memberPartner",Area(x,y,123,57),()=>
                    {
                        selectedPlayer=selected ? default : CoopSeat.Partner;
                        if (!selected) active="move";
                    });
                    if (editable && selectedPlayer==0)
                    {
                        Command("editBot",T("networkHud.edit"),x+123,y+6,108,45,
                            ()=>partnerDraft=lineup.Partner,Art.Aktion,17);
                        Command("removeBot",T("networkHud.remove"),x+232,y+6,121,45,
                            ()=>teamDraft=lineup.WithRoster(lineup.Guest,LanTeam.None,default),Art.Schild,17);
                    }
                    else TypeAt(x+123,y+18,227,Profile(lineup.Partner),17,Ink);
                    y+=58;
                }
                var source=selectedPlayer==CoopSeat.Host ? lineup.Host :
                    selectedPlayer==CoopSeat.Partner ? lineup.Computer : lineup.Guest;
                if (editable && count<room.Options.Seats && selectedPlayer!=0 && team!=source)
                    Command("move",T("networkHud.move.here"),x+23,y,316,56,()=>
                    {
                        teamDraft=lineup.MoveTeam(selectedPlayer,team);
                        active="member"+selectedPlayer;
                        selectedPlayer=default;
                    },Art.Aktion,21);
                else if (editable && selectedPlayer==0 && lineup.Computer==LanTeam.None &&
                    count<room.Options.Seats && team==lineup.Host)
                    Command("addBot",T("networkHud.empty.add.ai"),x+23,y,316,56,
                        ()=>partnerDraft=new CoopPartner(),Art.Aktion,21);
                else if (count==0) Command("",T("networkHud.free.slot"),x+23,y,316,56,null);
            }
            Column(LanTeam.Blue,109);
            Column(LanTeam.Red,489);
            string hint=stale ? T("networkHud.roster.changed.go.back.and") :
                !room.Host ? T("networkHud.the.host.edits.teams.in") :
                selectedPlayer!=0 ? T("networkHud.choose.move.here.on.the") :
                conflict ?? (lineup.Computer!=LanTeam.None ? T("networkHud.choose.a.village.under.manage", ("name", lineup.Partner.Name), ("profile", Profile(lineup.Partner))) :
                T("networkHud.select.a.player.then.an"));
            TypeAt(121,350,718,hint,19,Gold);
            Command("back",T("networkHud.back"),106,404,247,70,back,Art.Schild,22);
            if (!stale && selectedPlayer==0 && room.TeamConflict(lineup)==null)
                Command("villages",T("networkHud.manage.villages"),355,404,209,70,()=>
                {
                    villageDraft=lineup.Village(lineup.Host);
                    active=lineup.Custom ? "assign" : room.Host && lineup.Separate ? "separate" : "shared";
                },Art.Aktion,19);
            if (editable && conflict==null && selectedPlayer==0)
                Command("applyTeams",T("networkHud.apply"),565,397,297,83,()=>
                {
                    if (room.ConfirmTeams(lineup,draftRevision,Now)) back();
                },Art.Start,24);
            else Command("",room.Host ? T("networkHud.cannot.apply") : T("networkHud.co.op.one.team"),
                565,397,297,83,null,Art.Schild,19);
        }

        void Villages(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading(T("networkHud.manage.villages"),207,5,546,91);
            bool stale=room.Host && room.Revision!=draftRevision;
            var lineup=room.Host ? teamDraft.Value : room.Lineup;
            var team=lineup.Host;
            var chosen=room.Host ? villageDraft.Value : lineup.Village(team);
            string conflict=stale ? T("networkHud.roster.changed.reopen.teams") : room.MapConflict;
            bool editable=room.Host && conflict==null;
            ArtPart("Search",new Rect(323,438,275,49),Area(78,105,804,286));
            Plate(Art.Tafel,72,97,816,304);
            Plate(Art.Schild,324,74,312,65);
            Badge(team,364,81,48);
            TypeAt(413,91,178,LanLineup.Name(team),24,Paper,true);
            void Card(VillageMode mode,float x)
            {
                bool split=mode==VillageMode.Separate;
                bool selected=chosen==mode;
                string reason=lineup.WithVillage(team,mode).VillageConflict(team,room.Options.VillagePlaces);
                Plate(selected ? Art.Aktion : Art.Pergament,x,141,385,243);
                TypeAt(x+12,157,selected ? 251 : 361,split ? T("networkHud.separate.villages") : T("networkHud.shared.village"),25,Ink,true);
                // Only sample the two illustrations from A2. All captions and states are live.
                ArtPart("Villages",new Rect(split ? 508 : 114,244,337,111),Area(x+22,193,341,112));
                TypeAt(x+12,313,361,split ? T("networkHud.separate.supplies.and.orders") : T("networkHud.you.share.supplies.and.orders"),18,Ink);
                TypeAt(x+12,339,361,reason ?? (split ? T("networkHud.one.goblin.per.village") : T("networkHud.two.goblins.for.the.team")),17,Ink);
                if (selected) Command("",T("networkHud.selected"),x+263,147,108,44,null,Art.Start,16);
                if (editable && reason==null)
                    Hit(split ? "separate" : "shared",Area(x,141,385,243),()=>villageDraft=mode);
            }
            Card(VillageMode.Shared,90);
            Card(VillageMode.Separate,485);
            Command("back",T("networkHud.back"),106,404,239,70,back,Art.Schild,22);
            if (conflict!=null) Command("",conflict,348,404,511,70,null,Art.Schild,18);
            else
            {
                bool available=lineup.Count(team)>=2 && room.Options.VillagePlaces>=2;
                if (available && (editable || lineup.Separate))
                    Command("assign",editable ? T("networkHud.edit.assignment") : T("networkHud.view.assignment"),341,404,227,70,()=>
                    {
                        assignmentDraft=lineup.WithVillage(team,chosen).Assignment;
                        active="assignHost";
                    },chosen==VillageMode.Custom ? Art.Start : Art.Aktion,18);
                else Command("",lineup.Count(team)<2 ? T("networkHud.player.missing") : T("networkHud.one.team.one.cauldron"),347,404,215,70,null,Art.Schild,18);
                if (editable)
                    Command("applyVillage",T("networkHud.apply"),565,397,297,83,()=>
                    {
                        if (!room.ConfirmTeams(lineup.WithVillage(team,chosen),draftRevision,Now)) return;
                        villageDraft=null;
                        back();
                    },Art.Start,24);
                else Command("",T("networkHud.host.chooses"),565,397,297,83,null,Art.Schild,21);
            }
        }

        void Assignments(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading(T("networkHud.assign.villages"),225,4,510,84);
            var lineup=room.Host ? teamDraft.Value : room.Lineup;
            var draft=room.Host ? assignmentDraft.Value : lineup.Assignment;
            bool stale=room.Host && draftRevision!=room.Revision;
            bool editable=room.Host && !stale && room.MapConflict==null;
            bool choosing=selectedManager!=0;
            string conflict=stale ? T("networkHud.roster.changed.reopen.teams") : room.MapConflict ??
                (!room.Host && !lineup.Separate ? T("networkHud.this.team.now.manages.a") :
                room.TeamConflict(lineup.WithAssignment(draft)));
            ArtPart("Search",new Rect(323,438,275,49),Area(81,99,798,303));
            Plate(Art.Tafel,72,86,816,330);
            Plate(Art.Schild,306,70,348,63);
            Badge(lineup.Host,351,78,46);
            TypeAt(402,87,196,LanLineup.Name(lineup.Host),23,Paper,true);

            void Column(bool second,float x)
            {
                var members=second ? draft.Pilzdorf : draft.Miefburg;
                string key=second ? "pilzdorf" : "miefburg";
                Plate(choosing ? Art.Aktion : Art.Pergament,x,126,367,128);
                ArtPart("Assignment",new Rect(second ? 514 : 130,153,319,87),Area(x+15,134,337,82));
                TypeAt(x+10,219,347,second ? T("networkHud.mushroom.village") : T("networkHud.miefburg"),22,Ink,true);
                if (choosing && editable)
                    Hit(key,Area(x,126,367,128),()=>
                    {
                        assignmentDraft=draft.Move(selectedManager,second);
                        active="assign"+selectedManager;
                        selectedManager=default;
                    });
                int rows=members==lineup.Members && lineup.Count(lineup.Host)==3 ? 3 : 2;
                float y=254,h=115f/rows;
                void Manager(CoopSeat seat,string name,float portraitX,float portraitY)
                {
                    if ((members & seat)==0) return;
                    string id="assign"+seat;
                    Plate(selectedManager==seat ? Art.Aktion : Art.Pergament,x,y,367,h);
                    ArtPart("Assignment",new Rect(portraitX,portraitY,49,49),Area(x+15,y+4,h-8,h-8));
                    TypeAt(x+61,y+(h-20)/2,287,name,20,Ink,true);
                    if (editable && !choosing)
                        Hit(id,Area(x,y,367,h),()=>
                        {
                            selectedManager=seat;
                            active=second ? "miefburg" : "pilzdorf";
                        });
                    y+=h;
                }
                bool same=room.HostName==room.GuestName;
                Manager(CoopSeat.Host,same ? room.HostName+T("networkHud.host.suffix") : room.HostName,150,291);
                Manager(CoopSeat.Guest,same ? room.GuestName+T("networkHud.guest.suffix") : room.GuestName,150,356);
                Manager(CoopSeat.Partner,lineup.Partner.Name+T("networkHud.ai"),531,291);
            }
            if (room.Host || lineup.Separate)
            {
                Column(false,104);
                Column(true,489);
            }
            string hint=choosing && editable ? T("networkHud.choose.the.target.village.above") : conflict ??
                (editable ? T("networkHud.select.a.name.to.change") : T("networkHud.the.host.assigns.villages"));
            TypeAt(111,372,738,hint,19,Gold);
            Command("back",choosing ? T("networkHud.cancel") : T("networkHud.back"),106,414,247,70,back,Art.Schild,22);
            if (!editable || choosing || conflict!=null)
                Command("",!room.Host ? T("networkHud.view.only") : choosing ? T("networkHud.choose.village") : T("networkHud.cannot.apply"),
                    565,410,297,82,null,Art.Schild,22);
            else
                Command("applyAssignment",T("networkHud.apply"),565,410,297,82,()=>
                {
                    if (!room.ConfirmTeams(lineup.WithAssignment(draft),draftRevision,Now)) return;
                    assignmentDraft=null;
                    villageDraft=null;
                    back();
                },Art.Start,24);
        }

        void SavedParties(LanRoom room,Action back)
        {
            Ambient("Search");
            Heading(history ? T("resume.older") : T("resume.title"),224,20,512,104);
            ArtPart("Search",new Rect(323,438,275,49),Area(124,162,712,325));
            var parties=room.Parties;
            if (parties.Length==0)
            {
                TypeAt(137,266,686,room.Error ?? T("resume.empty"),24,Paper,true);
                Command("back",T("networkHud.back"),363,415,234,64,back);
                return;
            }
            var group=parties[partyIndex];
            int count=history ? group.Length : parties.Length;
            int index=history ? saveIndex : partyIndex;
            void Select(int i)
            {
                if (history) saveIndex=i;
                else { partyIndex=i; saveIndex=0; }
                active="pick"+i;
            }
            int first=index/2*2;
            TypeAt(144,164,672,room.Error ?? (history ? group[0].Title ?? T("resume.invalid") :
                parties.Any(g=>g.Any(e=>e.ErrorKey!=null)) ? T("resume.warning") : T("resume.choose")),18,Gold);
            for (int i=first;i<Math.Min(count,first+2);i++)
            {
                int row=i;
                var entry=history ? group[i] : parties[i][0];
                float y=188+(i-first)*117;
                Plate(Art.Pergament,121,y,718,116);
                if (entry.ErrorKey!=null)
                {
                    TypeAt(155,y+24,644,T(entry.ErrorKey),21,Ink,true);
                    TypeAt(155,y+60,644,T("resume.party",("id",entry.Party.Substring(0,6))),18,Ink);
                }
                else
                {
                    ArtPart("Search",new Rect(150,214,150,87),Area(141,y+15,145,85));
                    string name=entry.Reason==SaveReason.Manual ? entry.Name : T("save.auto");
                    TypeAt(301,y+14,355,history ? name : entry.Title,22,Ink,true,false);
                    if (!history || i==0) TypeAt(657,y+19,155,T("resume.latest"),16,Ink,true);
                    TypeAt(301,y+45,515,T("resume.info",("map",entry.Rules.Map),("mode",entry.Lineup.Mode),
                        ("wave",entry.Wave)),17,Ink,false,false);
                    long seconds=entry.Step/SimulationTime.StepsPerSecond;
                    TypeAt(301,y+72,515,T("resume.time",("time",new DateTime(entry.Time,DateTimeKind.Utc).ToLocalTime()),
                        ("duration",$"{seconds/3600}:{seconds/60%60:00}:{seconds%60:00}"),("number",entry.Number)),17,Ink,false,false);
                }
                if (i==index && entry.ErrorKey==null) Plate(Art.Sonne,116,y+3,39,39);
                Hit("pick"+i,Area(121,y,718,116),()=>Select(row));
            }
            if (first>0) Command("prev","‹",58,267,59,68,()=>Select(first-2));
            if (first+2<count) Command("next","›",843,267,59,68,()=>Select(first+2));
            var chosen=group[history ? saveIndex : 0];
            if (chosen.ErrorKey==null)
                Command("resumeLobby",T("resume.lobby"),573,422,264,65,()=>room.Resume(chosen),Art.Start,22);
            if (!history && group.Length>1)
                Command("older",T("resume.older"),313,426,258,58,()=>{ history=true; Select(0); },Art.Aktion,18);
            else TypeAt(315,444,250,$"{index+1} / {count}",19,Gold);
            Command("back",T("networkHud.back"),122,426,185,58,back);
        }

        void ResumeRoster(LanRoom room)
        {
            bool guest=room.Lineup.Guest!=LanTeam.None;
            ArtPart("Search",new Rect(323,438,275,49),Area(576,115,283,269));
            TypeAt(580,126,275,T("resume.present",("here",room.GuestHere ? 2 : 1),("total",guest ? 2 : 1)),22,Paper,true);
            void Seat(CoopSeat role,float y,string name,string state,bool ready)
            {
                string village=(room.Lineup.Allies & role)==0 ? T("networkHud.miefburg") : T("networkHud.mushroom.village");
                Plate(Art.Pergament,574,y,290,74);
                Plate(ready ? Art.Sonne : Art.Sanduhr,580,y+18,36,36);
                TypeAt(614,y+10,236,name,18,Ink,true);
                TypeAt(601,y+38,252,state+" · "+village,16,Ink);
            }
            Seat(CoopSeat.Host,156,room.HostName,T("networkHud.host"),true);
            if (guest) Seat(CoopSeat.Guest,232,room.GuestName,!room.GuestHere ? T("resume.absent") :
                room.Ready ? T("networkHud.guest.ready") : T("networkHud.guest.waiting"),room.Ready);
            if (room.Lineup.Computer!=LanTeam.None)
                Seat(CoopSeat.Partner,guest ? 308 : 232,room.Lineup.Partner.Name,T("role.ai"),true);
            if (!details)
                Command("",room.MapConflict ?? T("resume.wave",("team",LanLineup.Name(room.Lineup.Host)),
                    ("wave",room.ResumeWave.Value)),229,243,334,54,null,Art.Schild,19);
        }

        void Lobby(LanRoom room,Action back)
        {
            Ambient("Lobby");
            bool occupied=room.GuestName!=null;
            bool bot=room.Lineup.Computer!=LanTeam.None;
            var team=room.Lineup.Host;
            Heading(edit=="name" ? draft+"|" : room.Title,234,7,494,90);
            var options=room.Options;
            int revision=room.Revision;
            if (room.MapConflict!=null)
                Command("",T("networkHud.map.unavailable"),565,397,297,83,null,Art.Schild,20);
            else if (room.Host && !room.CanStart)
                Command("",occupied ? T("networkHud.waiting.for", ("player", room.GuestName)) : T("networkHud.waiting.for.players"),565,397,297,83,null,Art.Schild,18);
            else Command("primary",room.Host ? (room.Resuming ? T("resume.title") : T("networkHud.start.game")) : room.Ready ? T("networkHud.unready") : T("networkHud.ready"),
                565,397,297,83,room.Host ? room.Start : ()=>room.Toggle(revision),Art.Start,26);

            Command("details",details ? T("networkHud.close.details") : T("networkHud.connection.details"),19,27,210,54,()=>details=!details,Art.Schild,17);
            if (room.Host && !room.Resuming)
            {
                void Rename()
                {
                    if (edit==null) { edit="name"; draft=""; active="name"; }
                    else { room.Rename(draft); edit=null; }
                }
                Command("name",edit==null ? T("networkHud.change.name") : T("networkHud.apply"),735,27,192,54,Rename,Art.Schild,17);
                Hit("title",Area(244,13,474,76),Rename);
            }

            // Mission attackers remain outside the team roster.
            Plate(Art.Pergament,229,298,334,85);
            TypeAt(243,305,306,options.Map,24,Ink,true);
            TypeAt(240,333,312,options.Goal,16,Ink);
            string villageMode=room.Lineup.Custom ? T("networkHud.village.assignment") : room.Lineup.Separate ? T("networkHud.separate.villages") : T("networkHud.shared.village");
            TypeAt(242,354,308,T("networkHud.lobby.summary", ("mode", villageMode), ("seconds", options.BuildSeconds), ("weather", options.Weather)),16,Ink);
            if (!room.Resuming && !details && edit==null)
            {
                void OpenOptions(bool rules)
                {
                    editingRules=rules;
                    fumble=quip=false;
                    diceStart=Now;
                    optionsDraft=options;
                    draftRevision=revision;
                }
                Command("maps",room.Host ? T("networkHud.choose.map") : T("networkHud.view.map"),231,247,121,48,()=>OpenOptions(false),Art.Aktion,16);
                Command("rules",T("networkHud.game.rules"),353,247,116,48,()=>OpenOptions(true),Art.Aktion,16);
                Command("teams",T("networkHud.teams"),470,247,92,48,()=>
                {
                    teamDraft=room.Lineup;
                    draftRevision=room.Revision;
                },Art.Aktion,17);
                if (room.MapConflict!=null)
                    Command("",room.MapConflict,105,159,452,61,null,Art.Schild,17);
                else if (room.Preview is LanOptions preview)
                    Command("",T("networkHud.preview.s", ("map", preview.Map), ("seconds", preview.BuildSeconds)),105,159,452,61,null,Art.Schild,18);
            }
            if (room.Resuming) ResumeRoster(room);
            else LobbyRoster(room,occupied,bot,team,options);
            if (details)
            {
                Plate(Art.Schild,105,152,451,134);
                TypeAt(126,169,406,T("networkHud.local.address"),18,Gold);
                TypeAt(120,199,418,room.Host ? room.Discovery.Address : room.Address,20,Paper);
                TypeAt(120,234,418,T("profile.local",("id",room.LocalProfile.Substring(0,10))),18,Paper);
            }
            if (!Reduced)
            {
                int count=room.Ready ? 9 : 3;
                for (int i=0;i<count;i++)
                {
                    float phase=((float)clock*(room.Ready ? 1.4f : .45f)+i*.382f)%1;
                    float radius=3+5*Mathf.Sin(phase*Mathf.PI);
                    float x=466+Mathf.Sin(i*12.23f+phase*3)*25;
                    float y=427-phase*(room.Ready ? 51 : 31);
                    Glow(x,y,radius*1.35f,new Color32(199,255,36,255));
                    Glow(x-radius*.25f,y-radius*.25f,radius*.65f,Paper);
                }
            }
            if (room.Host && !room.GuestHere && room.Discovery.Warning!=null && !details)
                Command("",room.Discovery.Warning,108,112,443,41,null,Art.Schild,15);
            Command("back",edit=="name" ? T("networkHud.cancel") : details ? T("networkHud.back") : T("networkHud.leave.lobby"),106,404,247,70,back);
        }

        void LobbyRoster(LanRoom room,bool occupied,bool bot,LanTeam team,LanOptions options)
        {
            ArtPart("Search",new Rect(323,438,275,49),Area(580,116,275,43));
            Badge(team,589,115,44);
            TypeAt(632,123,217,T("networkHud.lobby.team", ("team", LanLineup.Name(team)), ("members", room.Lineup.Count(team)), ("seats", options.Seats)),24,Paper,true);
            if (occupied && bot)
            {
                ArtPart("Search",new Rect(323,438,275,49),Area(577,160,284,186));
                void Member(float y,string name,string role,bool ready)
                {
                    Plate(Art.Pergament,578,y,282,60);
                    Plate(ready ? Art.Sonne : Art.Sanduhr,590,y+14,31,31);
                    TypeAt(621,y+6,224,name,19,Ink);
                    TypeAt(621,y+30,224,role,16,Ink);
                }
                Member(161,room.HostName,T("networkHud.host.ready"),true);
                Member(222,room.GuestName,room.Ready ? T("networkHud.guest.ready") : T("networkHud.guest.waiting"),room.Ready);
                Member(283,room.Lineup.Partner.Name+T("networkHud.ai"),Profile(room.Lineup.Partner),true);
            }
            else for (int i=0;i<2;i++)
            {
                bool host=i==0;
                float y=170+i*90;
                if (!host && !occupied)
                {
                    ArtPart("Search",new Rect(323,438,275,49),Area(577,y-9,284,92));
                    Plate(Art.Pergament,580,y-6,279,85);
                    if (bot)
                    {
                        TypeAt(591,y+9,254,room.Lineup.Partner.Name+T("networkHud.ai.ready"),21,Ink);
                        TypeAt(591,y+40,254,Profile(room.Lineup.Partner),18,Ink);
                    }
                    else TypeAt(591,y+22,254,T("networkHud.free.slot"),21,Ink);
                    continue;
                }
                Plate(Art.Pergament,672,y,185,69);
                TypeAt(679,y+8,168,host ? room.HostName : room.GuestName,21,Ink);
                bool ok=host || room.Ready;
                Plate(ok ? Art.Sonne : Art.Sanduhr,681,y+36,23,23);
                TypeAt(705,y+38,139,host ? T("networkHud.host.ready") : ok ? T("networkHud.guest.ready") : T("networkHud.guest.waiting"),16,
                    ok ? new Color32(43,75,14,255) : Ink);
            }
            Plate(Art.Schild,578,346,284,41);
            TypeAt(587,357,266,options.Opposition,17,Paper);
        }
    }
}
