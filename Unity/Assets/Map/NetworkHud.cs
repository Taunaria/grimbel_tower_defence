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
            var art=ArtPart(scene,new Rect(0,0,960,540),Area(0,0,960,540));
            if (Reduced) return;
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
                    Heading("Netzwerkspiel",237,8,490,93);
                    for (int i=0;i<2;i++)
                    {
                        bool host=i==0;
                        float x=105+392*i;
                        ArtPart("Menu",new Rect(118,346,26,28),Area(x+11,342,334,36));
                        TypeAt(x+10,347,337,host ? "Eröffne eine eigene Partie." : "Finde deine Freunde im Netzwerk.",21,Ink);
                        Plate(Art.Aktion,x+23,381,314,72);
                        TypeAt(x+32,400,295,host ? "Spiel bereitstellen" : "Spiel beitreten",27,Ink);
                        Hit(host ? "host" : "search",Area(x-10,108,380,365),host ? room.Open : ()=>room.Search(Now));
                    }
                    void Alias()
                    {
                        if (edit==null) { edit="alias"; draft=""; }
                        else { room.SetAlias(draft); edit=null; }
                    }
                    Command("alias",edit=="alias" ? draft+"|" : room.Alias ?? "Spielername ändern",
                        711,478,235,54,Alias,Art.Schild,17);
                    Command("back","Zurück",14,478,157,54,Return);
                    if (room.Error!=null) Command("",room.Error,174,478,532,54,null);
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
                    Heading("Spiel beitreten",248,20,421,105);
                    ArtPart("Search",new Rect(323,438,275,49),Area(112,160,737,337));
                    Plate(Art.Tafel,99,140,770,375);
                    if (room.Page==LanPage.Address)
                    {
                        TypeAt(150,185,665,"Adresse aus den Verbindungsdetails",26,Paper,true);
                        Plate(Art.Pergament,245,237,480,72);
                        TypeAt(265,258,440,draft+"|",25,Ink);
                        TypeAt(127,338,710,room.Error ?? "Lokale IPv4-Adresse des Gastgebers",19,Gold);
                        Command("join","Beitreten",517,401,264,66,()=>room.Join(draft,Now),Art.Aktion);
                        Command("back","Zurück",173,401,245,66,Return);
                    }
                    else if (room.Page==LanPage.Connecting)
                    {
                        TypeAt(155,248,650,"Verbindung wird aufgebaut …",27,Paper,true);
                        Command("back","Abbrechen",327,391,315,66,Return);
                    }
                    else
                    {
                        TypeAt(133,211,698,room.Host ? "Verbindung zum Gast verloren" : "Keine Verbindung",27,Paper,true);
                        TypeAt(125,275,715,room.LeaveFailed ? "Sichern fehlgeschlagen. Speicherplatz prüfen." :
                            room.Host ? "Partie angehalten. Der Gast kann sich erneut verbinden." : room.Error,20,Gold);
                        if (room.Host) Command("save","Sichern   F5",310,310,340,60,SaveWhileWaiting);
                        if (!room.Host) Command("retry","Erneut verbinden",502,375,326,65,()=>room.Reconnect(Now),Art.Aktion);
                        Command("back",room.Host ? "Partie verlassen" : "Zurück zur Spielsuche",room.Host ? 310 : 137,375,340,65,Return);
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
            Heading("Spiel beitreten",249,20,420,104);
            ArtPart("Search",new Rect(323,438,275,49),Area(122,198,719,238));
            var browser=room.Discovery;
            var games=browser.Games;
            bool empty=games.Count==0;
            string status=room.Error ?? browser.Warning ?? "Suche im lokalen Netzwerk …";
            ArtPart("Search",new Rect(567,168,157,24),Area(190,166,614,29));
            Glow(177,181,9,Mint);
            TypeAt(195,169,610,status,19,Gold,false,false);
            if (empty && clock-room.SearchSince>=1.5)
            {
                TypeAt(150,255,665,"Noch kein Spiel gefunden.",27,Paper,true);
                TypeAt(150,305,665,"Seid ihr im selben Netzwerk?",21,Paper);
                TypeAt(137,339,690,"Sobald jemand ein Spiel bereitstellt, erscheint es hier.",20,Soft);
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
                TypeAt(593,y+43,63,"1/2",21,Ink);
                Command(g.Id,"Beitreten",669,y+25,153,62,()=>room.Join(g.Address.ToString(),Now,g),Art.Aktion,18);
            }
            if (games.Count>2)
            {
                Command("previous","‹",320,441,55,49,()=>{offset-=2;firstRoomId=null;});
                TypeAt(375,454,100,$"{offset+1}–{offset+2}/{games.Count}",16,Paper);
                Command("next","›",478,441,55,49,()=>{offset+=2;firstRoomId=null;});
            }
            Command("address","Adresse eingeben",606,438,226,56,room.EnterAddress);
            Command("back","Zurück",142,438,171,56,back);
        }

        void Rules(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading("Spielregeln",234,7,494,90);
            var choice=room.Host ? optionsDraft.Value : room.Options;
            string conflict=room.Conflict(choice);
            if (room.Host && draftRevision!=room.Revision)
                conflict="Belegung geändert. Öffne die Regeln erneut.";
            bool editable=room.Host && conflict==null;

            Plate(Art.Pergament,228,297,224,86);
            TypeAt(241,310,196,choice.Map,22,Ink,true);
            TypeAt(241,346,196,room.Lineup.Mode,16,Ink);
            Plate(Art.Pergament,442,111,426,279);
            Plate(Art.Kessel,461,128,63,65);
            TypeAt(535,134,310,"Spielziel",23,Ink,true,false);
            TypeAt(535,166,310,choice.Goal,18,Ink,false,false);

            Plate(Art.Sanduhr,461,207,63,78);
            TypeAt(535,205,310,"Startschutz",23,Ink,true,false);
            TypeAt(535,238,310,"Danach beginnt die erste Welle.",17,Ink,false,false);
            TypeAt(597,269,185,choice.Protection,21,Ink);
            if (editable)
            {
                Command("decrease","‹",535,257,56,48,()=>optionsDraft=choice.NextTime(-1),Art.Aktion,25);
                Command("increase","›",788,257,56,48,()=>optionsDraft=choice.NextTime(1),Art.Aktion,25);
            }

            Plate(Art.Sonne,461,311,63,63);
            TypeAt(535,312,310,"Wetter · "+choice.Weather,23,Ink,true,false);
            TypeAt(535,346,310,"Kein Frost, kein Tauwetter.",17,Ink,false,false);
            Command("back","Zurück",106,404,editable ? 112 : 247,70,back);
            if (editable)
            {
                Command("defaults","Standardwerte",220,404,172,70,()=>optionsDraft=LanOptions.Default,Art.Schild,18);
                Command("applyRules","Übernehmen",565,397,297,83,()=>
                {
                    if (room.Confirm(choice,draftRevision,Now)) back();
                },Art.Start,24);
            }
            else Command("",conflict==null ? "Gastgeber legt Regeln fest" : "Übernahme gesperrt",
                565,397,297,83,null,Art.Schild,19);
            if (conflict!=null) Command("",conflict,105,117,335,60,null,Art.Schild,17);
        }

        void MapPreview(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading(room.Host ? "Karte wählen" : "Kartenvorschau",234,7,494,90);
            var choice=room.Preview ?? (room.Host ? optionsDraft.Value : room.Options);
            bool stale=room.Host && draftRevision!=room.Revision;
            int count=room.Compatible(choice).Count;
            string conflict=stale ? "Belegung geändert. Öffne die Kartenauswahl erneut." :
                room.Conflict(choice) ?? (count==0 ? "Keine passende Karte. Prüfe Teams und Dörfer." : null);
            bool editable=room.Host && !stale;
            ArtPart("Search",new Rect(323,438,275,49),Area(68,104,824,378));
            Plate(Art.Tafel,60,96,840,396);
            Plate(Art.Schild,84,116,258,229);
            string quip=DiceCard();
            Plate(Art.Pergament,84,279,258,69);
            TypeAt(95,289,236,"Zufallskarte",21,Ink,true);
            TypeAt(96,317,234,count==1 ? "1 passende Karte" : count+" passende Karten",16,Ink);

            // Only the text-free gate from A2 #267 belongs to the playable map.
            ArtPart("Dice",new Rect(349,122,262,172),Area(354,116,263,173));
            Plate(Art.Pergament,353,279,265,69);
            TypeAt(364,289,243,choice.Map,21,Ink,true);
            TypeAt(363,317,245,room.Lineup.Mode,16,Ink);
            Plate(Art.Kessel,716,117,65,66);
            TypeAt(629,186,238,$"{choice.Seats} Spieler",21,Gold,true);
            TypeAt(625,218,248,choice.Goal,18,Paper);
            TypeAt(630,258,236,"Aufbauzeit",17,Gold);
            TypeAt(683,295,130,choice.BuildSeconds+" s",25,Paper,true);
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
                Command("applyMap","Karte übernehmen",565,405,297,75,()=>
                {
                    if (room.Confirm(choice,draftRevision,Now)) back();
                },Art.Start,23);
            }
            else Command("",conflict!=null ? "Übernahme gesperrt" : "Gastgeber wählt",565,405,297,75,null,Art.Schild,21);

            if (editable && count>0)
            {
                void Roll()
                {
                    if (!room.Draw(choice,draftRevision,Now)) return;
                    optionsDraft=room.Preview;
                    ThrowDice(diceMotion.Next(5)==0);
                }
                Command("draw",room.Preview.HasValue && count>1 ? "Erneut auslosen" :
                    count==1 ? "Karte zeigen" : "Karte auslosen",317,408,242,69,Roll,Art.Aktion,20);
                Hit("dice",Area(84,116,258,232),Roll);
            }
            else Command("",count==0 ? "Kein Treffer" : "Zufallskarte",317,409,242,68,null,Art.Schild,19);
            string hint=room.Preview.HasValue ? "Vorschau · "+choice.Map+" · "+choice.BuildSeconds+" s" :
                count==1 ? "Nur diese Karte passt zu euren Teams und Regeln." : "Alle müssen die Karte installiert haben.";
            TypeAt(87,359,786,conflict ?? quip ?? hint,19,conflict!=null ? Gold : Paper);
            Command("back","Zurück",98,408,211,69,back,Art.Schild,22);
        }

        void Badge(LanTeam team,float x,float y,float side)
        {
            bool blue=team==LanTeam.Blue;
            var tint=blue ? new Color32(30,95,172,255) : new Color32(174,35,28,255);
            Element(panels,images++,Area(x,y,side,side),tint).Pose(WorkshopImage.Layer.Crest,blue ? 0 : 1);
        }

        static string StrengthLabel(PartnerStrength value) => value switch
        {
            PartnerStrength.Easy => "Leicht", PartnerStrength.Strong => "Stark", _ => "Normal"
        };

        static string StyleLabel(PartnerStyle value) => value switch
        {
            PartnerStyle.Build => "Aufbau", PartnerStyle.Defend => "Verteidigung", _ => "Ausgewogen"
        };

        static string Profile(CoopPartner partner) => StrengthLabel(partner.Strength)+" · "+StyleLabel(partner.Style);

        void PartnerEditor(LanRoom room,Action back)
        {
            Ambient("Lobby");
            var lineup=teamDraft.Value;
            var partner=partnerDraft.Value;
            bool adding=lineup.Computer==LanTeam.None;
            bool editable=room.Host && draftRevision==room.Revision;
            Heading(adding ? "KI hinzufügen" : "KI ändern",234,7,494,90);
            ArtPart("Search",new Rect(323,438,275,49),Area(99,113,762,276));
            Plate(Art.Tafel,92,105,776,291);
            Plate(Art.Pergament,109,122,209,255);
            Plate(Art.Baumeister,126,136,175,155);
            var team=adding ? lineup.Host : lineup.Computer;
            Badge(team,185,267,57);
            TypeAt(121,330,185,LanLineup.Name(team),22,Ink,true);
            TypeAt(329,121,515,"Stärke",23,Paper,true);
            void Strength(PartnerStrength value,float x) =>
                Command("strength"+value,StrengthLabel(value),x,152,168,53,
                    editable ? ()=>partnerDraft=new CoopPartner(value,partner.Style) : null,
                    value==partner.Strength ? Art.Aktion : Art.Schild,20);
            Strength(PartnerStrength.Easy,329);
            Strength(PartnerStrength.Normal,501);
            Strength(PartnerStrength.Strong,673);
            TypeAt(329,210,515,"Spielweise",23,Paper,true);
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
            string first=partner.Style==PartnerStyle.Build ? "Mauer" :
                partner.Style==PartnerStyle.Defend ? "Turmausbau" : "Graben";
            TypeAt(327,345,518,editable ? $"Alle {partner.Seconds} s planen · zuerst {first}" :
                "Platz geändert. Zurück zu den Teams.",18,Gold);
            Command("back","Zurück",106,404,247,70,back,Art.Schild,22);
            if (editable)
                Command("saveBot",adding ? "KI hinzufügen" : "KI ändern",565,397,297,83,()=>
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
            Heading(room.Host ? "Teams ändern" : "Teams",234,7,494,90);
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
                TypeAt(x+96,133,227,$"{LanLineup.Name(team)}  {count}/{room.Options.Seats}",24,Paper,true);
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
                if (lineup.Host==team) Player(CoopSeat.Host,room.HostName,"Gastgeber");
                if (lineup.Guest==team) Player(CoopSeat.Guest,room.GuestName,"Gast");
                if (lineup.Computer==team)
                {
                    bool selected=selectedPlayer==CoopSeat.Partner;
                    Plate(selected ? Art.Aktion : Art.Pergament,x,y,362,57);
                    TypeAt(x+9,y+18,114,lineup.Partner.Name+" · KI",18,Ink);
                    if (editable) Hit("memberPartner",Area(x,y,123,57),()=>
                    {
                        selectedPlayer=selected ? default : CoopSeat.Partner;
                        if (!selected) active="move";
                    });
                    if (editable && selectedPlayer==0)
                    {
                        Command("editBot","Ändern",x+123,y+6,108,45,
                            ()=>partnerDraft=lineup.Partner,Art.Aktion,17);
                        Command("removeBot","Entfernen",x+232,y+6,121,45,
                            ()=>teamDraft=lineup.WithRoster(lineup.Guest,LanTeam.None,default),Art.Schild,17);
                    }
                    else TypeAt(x+123,y+18,227,Profile(lineup.Partner),17,Ink);
                    y+=58;
                }
                var source=selectedPlayer==CoopSeat.Host ? lineup.Host :
                    selectedPlayer==CoopSeat.Partner ? lineup.Computer : lineup.Guest;
                if (editable && count<room.Options.Seats && selectedPlayer!=0 && team!=source)
                    Command("move","Hierher wechseln",x+23,y,316,56,()=>
                    {
                        teamDraft=lineup.MoveTeam(selectedPlayer,team);
                        active="member"+selectedPlayer;
                        selectedPlayer=default;
                    },Art.Aktion,21);
                else if (editable && selectedPlayer==0 && lineup.Computer==LanTeam.None &&
                    count<room.Options.Seats && team==lineup.Host)
                    Command("addBot","+ KI hinzufügen",x+23,y,316,56,
                        ()=>partnerDraft=new CoopPartner(),Art.Aktion,21);
                else if (count==0) Command("","Platz frei",x+23,y,316,56,null);
            }
            Column(LanTeam.Blue,109);
            Column(LanTeam.Red,489);
            string hint=stale ? "Belegung geändert. Gehe zurück und öffne die Teams erneut." :
                !room.Host ? "Der Gastgeber ändert die Teams. Im Koop spielt ihr zusammen." :
                selectedPlayer!=0 ? "Wähle „Hierher wechseln“ im anderen Team." :
                conflict ?? (lineup.Computer!=LanTeam.None ? lineup.Partner.Name+" · "+Profile(lineup.Partner)+" · Dorf unter „Dörfer verwalten“ wählen." :
                "Wähle einen Spieler und dann einen freien Platz im anderen Team.");
            TypeAt(121,350,718,hint,19,Gold);
            Command("back","Zurück",106,404,247,70,back,Art.Schild,22);
            if (!stale && selectedPlayer==0 && room.TeamConflict(lineup)==null)
                Command("villages","Dörfer verwalten",355,404,209,70,()=>
                {
                    villageDraft=lineup.Village(lineup.Host);
                    active=lineup.Custom ? "assign" : room.Host && lineup.Separate ? "separate" : "shared";
                },Art.Aktion,19);
            if (editable && conflict==null && selectedPlayer==0)
                Command("applyTeams","Übernehmen",565,397,297,83,()=>
                {
                    if (room.ConfirmTeams(lineup,draftRevision,Now)) back();
                },Art.Start,24);
            else Command("",room.Host ? "Übernahme gesperrt" : "Koop · Gemeinsames Team",
                565,397,297,83,null,Art.Schild,19);
        }

        void Villages(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading("Dörfer verwalten",207,5,546,91);
            bool stale=room.Host && room.Revision!=draftRevision;
            var lineup=room.Host ? teamDraft.Value : room.Lineup;
            var team=lineup.Host;
            var chosen=room.Host ? villageDraft.Value : lineup.Village(team);
            string conflict=stale ? "Belegung geändert. Öffne die Teams erneut." : room.MapConflict;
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
                TypeAt(x+12,157,selected ? 251 : 361,split ? "Eigene Dörfer" : "Gemeinsames Dorf",25,Ink,true);
                // Only sample the two illustrations from A2. All captions and states are live.
                ArtPart("Villages",new Rect(split ? 508 : 114,244,337,111),Area(x+22,193,341,112));
                TypeAt(x+12,313,361,split ? "Eigene Vorräte und Aufträge" : "Ihr teilt Vorräte und Aufträge.",18,Ink);
                TypeAt(x+12,339,361,reason ?? (split ? "Ein Goblin pro Dorf" : "Zwei Goblins für das Team"),17,Ink);
                if (selected) Command("","Gewählt",x+263,147,108,44,null,Art.Start,16);
                if (editable && reason==null)
                    Hit(split ? "separate" : "shared",Area(x,141,385,243),()=>villageDraft=mode);
            }
            Card(VillageMode.Shared,90);
            Card(VillageMode.Separate,485);
            Command("back","Zurück",106,404,239,70,back,Art.Schild,22);
            if (conflict!=null) Command("",conflict,348,404,511,70,null,Art.Schild,18);
            else
            {
                bool available=lineup.Count(team)>=2 && room.Options.VillagePlaces>=2;
                if (available && (editable || lineup.Separate))
                    Command("assign",editable ? "Zuordnung anpassen" : "Zuordnung ansehen",341,404,227,70,()=>
                    {
                        assignmentDraft=lineup.WithVillage(team,chosen).Assignment;
                        active="assignHost";
                    },chosen==VillageMode.Custom ? Art.Start : Art.Aktion,18);
                else Command("",lineup.Count(team)<2 ? "Mitspieler fehlt" : "Ein Team · ein Kessel",347,404,215,70,null,Art.Schild,18);
                if (editable)
                    Command("applyVillage","Übernehmen",565,397,297,83,()=>
                    {
                        if (!room.ConfirmTeams(lineup.WithVillage(team,chosen),draftRevision,Now)) return;
                        villageDraft=null;
                        back();
                    },Art.Start,24);
                else Command("","Gastgeber wählt",565,397,297,83,null,Art.Schild,21);
            }
        }

        void Assignments(LanRoom room,Action back)
        {
            Ambient("Lobby");
            Heading("Dörfer zuordnen",225,4,510,84);
            var lineup=room.Host ? teamDraft.Value : room.Lineup;
            var draft=room.Host ? assignmentDraft.Value : lineup.Assignment;
            bool stale=room.Host && draftRevision!=room.Revision;
            bool editable=room.Host && !stale && room.MapConflict==null;
            bool choosing=selectedManager!=0;
            string conflict=stale ? "Belegung geändert. Öffne die Teams erneut." : room.MapConflict ??
                (!room.Host && !lineup.Separate ? "Das Team verwaltet jetzt ein gemeinsames Dorf." :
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
                TypeAt(x+10,219,347,second ? "Pilzdorf" : "Miefburg",22,Ink,true);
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
                Manager(CoopSeat.Host,same ? room.HostName+" · Gastgeber" : room.HostName,150,291);
                Manager(CoopSeat.Guest,same ? room.GuestName+" · Gast" : room.GuestName,150,356);
                Manager(CoopSeat.Partner,lineup.Partner.Name+" · KI",531,291);
            }
            if (room.Host || lineup.Separate)
            {
                Column(false,104);
                Column(true,489);
            }
            string hint=choosing && editable ? "Wähle oben das Zieldorf." : conflict ??
                (editable ? "Wähle einen Namen, um das Dorf zu wechseln." : "Der Gastgeber legt die Zuordnung fest.");
            TypeAt(111,372,738,hint,19,Gold);
            Command("back",choosing ? "Abbrechen" : "Zurück",106,414,247,70,back,Art.Schild,22);
            if (!editable || choosing || conflict!=null)
                Command("",!room.Host ? "Nur Ansicht" : choosing ? "Zieldorf wählen" : "Übernahme gesperrt",
                    565,410,297,82,null,Art.Schild,22);
            else
                Command("applyAssignment","Übernehmen",565,410,297,82,()=>
                {
                    if (!room.ConfirmTeams(lineup.WithAssignment(draft),draftRevision,Now)) return;
                    assignmentDraft=null;
                    villageDraft=null;
                    back();
                },Art.Start,24);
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
                Command("","Karte nicht verfügbar",565,397,297,83,null,Art.Schild,20);
            else if (room.Host && !room.CanStart)
                Command("",occupied ? "Wir warten auf "+room.GuestName : "Warten auf Mitspieler …",565,397,297,83,null,Art.Schild,18);
            else Command("primary",room.Host ? "Spiel starten" : room.Ready ? "Zurücknehmen" : "Bereit",
                565,397,297,83,room.Host ? room.Start : ()=>room.Toggle(revision),Art.Start,26);

            Command("details",details ? "Details schließen" : "Verbindungsdetails",19,27,210,54,()=>details=!details,Art.Schild,17);
            if (room.Host)
            {
                void Rename()
                {
                    if (edit==null) { edit="name"; draft=""; active="name"; }
                    else { room.Rename(draft); edit=null; }
                }
                Command("name",edit==null ? "Name ändern" : "Übernehmen",735,27,192,54,Rename,Art.Schild,17);
                Hit("title",Area(244,13,474,76),Rename);
            }

            // Mission attackers remain outside the team roster.
            Plate(Art.Pergament,229,298,334,85);
            TypeAt(243,305,306,options.Map,24,Ink,true);
            TypeAt(240,333,312,options.Goal,16,Ink);
            TypeAt(242,354,308,$"{(room.Lineup.Custom ? "Dorfzuordnung" : room.Lineup.Separate ? "Eigene Dörfer" : "Gemeinsames Dorf")} · {options.BuildSeconds} s · {options.Weather}",16,Ink);
            if (!details && edit==null)
            {
                void OpenOptions(bool rules)
                {
                    editingRules=rules;
                    fumble=quip=false;
                    diceStart=Now;
                    optionsDraft=options;
                    draftRevision=revision;
                }
                Command("maps",room.Host ? "Karte wählen" : "Karte ansehen",231,247,121,48,()=>OpenOptions(false),Art.Aktion,16);
                Command("rules","Spielregeln",353,247,116,48,()=>OpenOptions(true),Art.Aktion,16);
                Command("teams","Teams",470,247,92,48,()=>
                {
                    teamDraft=room.Lineup;
                    draftRevision=room.Revision;
                },Art.Aktion,17);
                if (room.MapConflict!=null)
                    Command("",room.MapConflict,105,159,452,61,null,Art.Schild,17);
                else if (room.Preview is LanOptions preview)
                    Command("","Vorschau · "+preview.Map+" · "+preview.BuildSeconds+" s",105,159,452,61,null,Art.Schild,18);
            }
            ArtPart("Search",new Rect(323,438,275,49),Area(580,116,275,43));
            Badge(team,589,115,44);
            TypeAt(632,123,217,$"{LanLineup.Name(team)}  {room.Lineup.Count(team)}/{options.Seats}",24,Paper,true);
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
                Member(161,room.HostName,"Gastgeber · bereit",true);
                Member(222,room.GuestName,room.Ready ? "Gast · bereit" : "Gast · wartet",room.Ready);
                Member(283,room.Lineup.Partner.Name+" · KI",Profile(room.Lineup.Partner),true);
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
                        TypeAt(591,y+9,254,room.Lineup.Partner.Name+" · KI · bereit",21,Ink);
                        TypeAt(591,y+40,254,Profile(room.Lineup.Partner),18,Ink);
                    }
                    else TypeAt(591,y+22,254,"Platz frei",21,Ink);
                    continue;
                }
                Plate(Art.Pergament,672,y,185,69);
                TypeAt(679,y+8,168,host ? room.HostName : room.GuestName,21,Ink);
                bool ok=host || room.Ready;
                Plate(ok ? Art.Sonne : Art.Sanduhr,681,y+36,23,23);
                TypeAt(705,y+38,139,host ? "Gastgeber · bereit" : ok ? "Gast · bereit" : "Gast · wartet",16,
                    ok ? new Color32(43,75,14,255) : Ink);
            }
            Plate(Art.Schild,578,346,284,41);
            TypeAt(587,357,266,options.Opposition,17,Paper);
            if (details)
            {
                Plate(Art.Schild,105,173,451,100);
                TypeAt(126,192,406,"Lokale Adresse",18,Gold);
                TypeAt(120,226,418,room.Host ? room.Discovery.Address : room.Address,20,Paper);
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
            if (room.Host && room.GuestName==null && room.Discovery.Warning!=null && !details)
                Command("",room.Discovery.Warning,108,112,443,41,null,Art.Schild,15);
            Command("back",edit=="name" ? "Abbrechen" : details ? "Zurück" : "Lobby verlassen",106,404,247,70,back);
        }
    }
}
