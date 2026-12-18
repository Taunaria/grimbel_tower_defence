using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using UnityEngine.UI;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // One camera canvas for the game and rendered editor checks. Reuse its graphics
    // and hit rectangles, including the projected route markers.
    internal sealed partial class MissionHud : IDisposable
    {
        public const int Side=312;
        private readonly Camera camera;
        private readonly Canvas canvas;
        private readonly RectTransform background;
        private readonly Font font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly List<Image> panels=new();
        private readonly List<Text> labels=new();
        private readonly List<(Rect area,Action click)> buttons=new();
        private int images, texts;
        private int header;
        private float width,height,scale;
        private Vector2 cursor;
        private static readonly Color Ink=new Color32(16,32,39,255), Slate=new Color32(33,57,63,255),
            Mint=new Color32(117,235,191,255), Gold=new Color32(255,195,94,255),
            Paper=new Color32(254,245,219,255), Soft=new Color32(171,201,198,255),
            Coral=new Color32(255,128,100,255);

        public MissionHud(Camera camera)
        {
            this.camera=camera;
            canvas=new GameObject("Dorfwacht",typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=camera;
            canvas.planeDistance=1;
            // Keep every pooled image below the text, even when the number of
            // actions changes between planning, construction and the result.
            background=new GameObject("Flächen",typeof(RectTransform)).GetComponent<RectTransform>();
            background.SetParent(canvas.transform,false);
            background.anchorMin=Vector2.zero;
            background.anchorMax=Vector2.one;
            background.offsetMin=background.offsetMax=Vector2.zero;
        }

        public float Layout()
        {
            scale=Mathf.Min(camera.pixelWidth/1220f,camera.pixelHeight/720f);
            canvas.scaleFactor=scale;
            width=camera.pixelWidth/scale;
            height=camera.pixelHeight/scale;
            return scale;
        }

        private T Element<T>(List<T> pool,int index,Rect rect,Color color) where T:Graphic
        {
            if (index==pool.Count)
            {
                var obj=new GameObject(typeof(T).Name,typeof(RectTransform),typeof(T));
                obj.transform.SetParent(typeof(T)==typeof(Image) ? background : canvas.transform,false);
                var graphic=obj.GetComponent<T>();
                graphic.raycastTarget=false;
                pool.Add(graphic);
            }
            var item=pool[index];
            item.enabled=true;
            var t=item.rectTransform;
            t.anchorMin=t.anchorMax=t.pivot=Vector2.up;
            t.anchoredPosition=new Vector2(rect.x,-rect.y);
            t.sizeDelta=rect.size;
            t.localRotation=Quaternion.identity;
            item.color=color;
            return item;
        }

        private Image Box(float x,float y,float w,float h,Color color) =>
            Element(panels,images++,new Rect(x,y,w,h),color);

        private void Label(float x,float y,float w,string value,int size,Color color,bool bold=false,bool center=false)
        {
            var label=Element(labels,texts++,new Rect(x,y,w,size+8),color);
            label.font=font;
            label.fontSize=size;
            label.fontStyle=bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.horizontalOverflow=HorizontalWrapMode.Overflow;
            label.verticalOverflow=VerticalWrapMode.Overflow;
            label.text=value;
        }

        private void Button(float x,float y,float w,float h,string title,Action click,bool highlight=false)
        {
            var area=new Rect(x,y,w,h);
            buttons.Add((area,click));
            Box(x,y,w,h,area.Contains(cursor) ? Paper : highlight ? Gold : Slate);
            Label(x,y+(h-23)/2,w,title,15,highlight || area.Contains(cursor) ? Ink : Paper,true,true);
        }

        public bool Input(Vector3 mouse, bool pressed)
        {
            cursor=new Vector2(mouse.x/scale,height-mouse.y/scale);
            foreach (var b in buttons)
                if (b.area.Contains(cursor))
                {
                    if (pressed) b.click();
                    return true;
                }
            return cursor.x>=width-Side || cursor.y<header || cursor.y>height-55;
        }

        private static string Title(WorkKind kind) => kind switch
        {
            WorkKind.Wall=>"Mauer", WorkKind.Trench=>"Graben", _=>"Turmausbau"
        };

        private static string State(WorkState state) => state switch
        {
            WorkState.MissingMaterials=>"Material fehlt", WorkState.NoAccess=>"Kein Zugang",
            WorkState.Paused=>"Pausiert", WorkState.Disabled=>"Anteil 0 %", WorkState.Done=>"Fertig",
            WorkState.Walking=>"Anmarsch", WorkState.Working=>"In Arbeit", _=>"Wartet"
        };

        public void Draw(GameSimulation game,ConstructionSnapshot board,IGrouping<int,WorkSection>[] jobs,
            int selected,int walking,WorkKind tool,bool grid,string notice,Action<WorkKind> choose,
            Action confirm,Action<int> select,Action<WorkAction> change,Action toggle,Action start,bool hasForecast,
            CoopSession coop, Action returnHome = null)
        {
            images=texts=0;
            buttons.Clear();
            float left=width-Side, x=left+20;
            header=coop==null ? 66 : 125;
            bool guest=coop is { Host: false };
            var m=game.Mission;
            var rules=m.Rules;
            string phase=m.Phase switch {
                MissionPhase.Planning=>"Planung", MissionPhase.Building=>"Aufbau", MissionPhase.Attack=>"Angriff",
                MissionPhase.Recovery=>"Atempause", MissionPhase.Victory=>"Sieg", _=>"Niederlage" };
            long remaining=(m.Phase==MissionPhase.Recovery ? rules.RecoverySeconds : rules.BuildSeconds)*10L
                -(game.Step-m.PhaseStart);
            string timer=m.Phase==MissionPhase.Attack || m.Finished ? $"{game.Step*.1:0.0} s" :
                $"{Math.Max(0,remaining)*.1:0.0} s bis Angriff";
            Box(0,0,width,66,Ink);
            Box(left,0,Side,height,Ink);
            Box(0,64,left,2,Slate);
            Box(left,0,2,height,Slate);
            Label(24,16,270,"Die letzte Lücke",25,Paper,true);
#if GTD_V5
            Button(left-310,15,126,36,"Gelände   F4",()=>camera.GetComponent<GapView>().GroundRequested=true);
#endif
            Label(285,20,190,$"WELLE   {m.Wave} / 2",17,Soft,true);
            Label(453,20,190,$"KESSEL   {m.Cauldron} / {rules.CauldronHealth}",17,m.Cauldron<=1 ? Coral : Mint,true);
            Button(left-172,15,152,36,grid ? "Raster aus   G" : "Raster ein   G",toggle);
            if (returnHome!=null)
            {
                Button(left-320,15,140,36,"Heimatdorf   H",returnHome,m.Finished);
                if (m.Finished && notice=="Speichern fehlgeschlagen") Label(x,410,270,notice,16,Coral);
            }
            if (coop!=null)
            {
                var state=coop.Current;
                Box(0,66,left,59,Ink);
                Label(24,70,260,$"{coop.Role}   ·   {(coop.Connected ? "verbunden" : "warte auf Verbindung")}",
                    14,coop.Connected ? Mint : Coral,true);
                Label(24,95,260,coop.Host ? "F5  Speichern     F9  Laden" : "F8  Neu verbinden",14,Soft);
                Label(305,70,280,"Gastgeber   ·   "+(state.HostResult ?? "–"),14,Paper,true);
                Label(305,95,280,"Gast   ·   "+(state.GuestResult ?? "–"),14,Paper,true);
                Label(600,70,280,$"Reserviert   {board.Sections.Sum(s=>s.Reserved.Stone)} Stein   /   " +
                    $"{board.Sections.Sum(s=>s.Reserved.Wood)} Holz",15,Gold,true);
                Label(600,95,280,coop.Error ?? state.Event ?? "Gemeinsames Dorf",14,coop.Error==null ? Soft : Coral);
            }
            Label(x,15,265,phase,27,m.Phase==MissionPhase.Defeat ? Coral : Gold,true);
            Label(x,50,268,timer,17,Paper);
            Box(x,90,272,2,Slate);
            if (m.Finished)
            {
                Label(x,115,270,m.Cauldron>0 ? "Der Kessel hält!" : "Der Kessel ist zerstört.",21,Paper,true);
                Label(x,159,270,$"Anmarsch gesamt   {walking*.1:0.0} s",16,Soft);
                Label(x,213,270,"ABGESCHLOSSEN",14,Mint,true);
                int y=250;
                if (!jobs.Any(j=>j.Any(s=>s.State==WorkState.Done))) Label(x,y,270,"Keine Arbeiten",16,Paper);
                foreach(var group in jobs.SelectMany(j=>j).Where(s=>s.State==WorkState.Done).GroupBy(s=>s.Order.Kind))
                {
                    Label(x,y,270,$"{Title(group.Key)}   ×  {group.Count()}",18,Paper);
                    y+=32;
                }
                if (!guest) Button(x,height-75,272,52,"Neu starten   R",start,true);
                else Label(x,height-64,268,"Neustart beim Gastgeber",17,Soft,true);
            }
            else
            {
                var free=coop==null ? game.Construction.Free : board.Free;
                Label(x,105,270,$"Frei     {free.Stone} Stein    /    {free.Wood} Holz",17,Mint,true);
                Label(x,147,270,"BAUPLAN",13,Soft,true);
                Button(x,177,128,38,"Mauer",()=>choose(WorkKind.Wall),tool==WorkKind.Wall);
                Button(x+136,177,136,38,"Turmausbau",()=>choose(WorkKind.TowerUpgrade),tool==WorkKind.TowerUpgrade);
                Button(x,223,272,35,"Graben ziehen",()=>choose(WorkKind.Trench),tool==WorkKind.Trench);
                bool trench=tool==WorkKind.Trench;
                Label(x,268,270,trench ? "Kein Material   ·   8 s je Feld" : "6 Stein   ·   2 Holz   ·   60 s",16,Paper,true);
                Label(x,293,270,"Arbeitszeit für einen Goblin",14,Soft);
                if (trench) Label(x,330,270,"Felder auf der Karte ziehen",16,Gold,true);
                else Button(x,325,272,38,tool==WorkKind.Wall ? "Lücke schließen" : "Balliste bauen",confirm);
                Label(x,373,270,notice,14,Gold);
                Box(x,409,272,2,Slate);
                Label(x,423,270,$"AUFTRÄGE   {jobs.Length}",14,Soft,true);
                var owner=coop!=null && selected!=0 ? CoopOrders.Owner(coop.Current.Snapshot,selected) : null;
                if (owner!=null) Label(x+126,423,146,"Von "+owner,14,Gold,true);
                if (jobs.Length==0) Label(x,465,270,"Noch keine Aufträge",16,Paper);
                else
                {
                    int idx=Array.FindIndex(jobs,j=>j.Key==selected);
                    var job=jobs[idx];
                    var active=job.FirstOrDefault(s=>s.State!=WorkState.Done) ?? job.First();
                    int pct=(int)(100L*job.Sum(s=>s.Progress)/job.Sum(s=>s.Order.WorkSteps));
                    bool blocked=active.State is WorkState.NoAccess or WorkState.MissingMaterials or WorkState.Disabled;
                    Button(x,456,38,34,"<",()=>select(jobs[(idx+jobs.Length-1)%jobs.Length].Key));
                    Button(x+234,456,38,34,">",()=>select(jobs[(idx+1)%jobs.Length].Key));
                    Label(x+40,460,192,$"{idx+1}   {Title(active.Order.Kind)}{(active.Order.Urgent ? " !" : "")}",16,Paper,true,true);
                    Box(x,503,272,6,Slate);
                    Box(x,503,2.72f*pct,6,Mint);
                    string status=game.Paused && !blocked && active.State!=WorkState.Paused ? "Geplant" : State(active.State);
                    Label(x,517,272,$"{status}    {pct} %",16,blocked ? Coral : Mint,true);
                    if (active.State!=WorkState.Done && (coop==null || owner==coop.Role))
                    {
                        bool pause=active.State==WorkState.Paused;
                        Button(x,550,93,35,"Vorrang",()=>change(WorkAction.Prioritize));
                        Button(x+99,550,80,35,pause ? "Weiter" : "Pause",()=>change(pause ? WorkAction.Resume : WorkAction.Pause));
                        Button(x+185,550,87,35,"Abbruch",()=>change(WorkAction.Cancel));
                    }
                }
                int Assigned(WorkKind kind) => board.Workers.Count(w=>w.Section>=0 &&
                    board.Sections[w.Section].Order.Kind==kind);
                Label(x,591,270,$"Soll   {board.Shares[0]} % Vorrat  /  {board.Shares[1]} % Erde  /  {board.Shares[2]} % Bau",14,Soft);
                Label(x,614,270,$"Einsatz   0 Vorrat  /  {Assigned(WorkKind.Trench)} Erde  /  " +
                    $"{Assigned(WorkKind.Wall)+Assigned(WorkKind.TowerUpgrade)} Bau",14,Paper);
                if (guest) Label(x,height-64,268,"Spielzeit beim Gastgeber",17,Soft,true);
                else if (game.Paused) Button(x,height-75,272,52,"Start   ·   Leertaste",start,true);
                else Label(x,height-64,268,"R    Neu starten",17,Paper,true);
            }
            Box(0,height-52,left,52,Ink);
            Label(23,height-38,255,"Q / E   Drehen    ·    Rad   Zoom",15,Soft);
            Label(306,height-38,255,"Fußgänger",15,Mint,true);
            Label(441,height-38,200,"Kletterer",15,Gold,true);
            Label(582,height-38,300,game.Construction.IsWall(Gap) ? "Lücke geschlossen" : hasForecast ? "Weiß   ·   geplanter Fußweg" :
                "Lücke offen    ·    Umweg am Turm",15,Paper);
        }

        public void DrawVillage(ConstructionSnapshot board, IGrouping<int,WorkSection>[] jobs,
            int selected, WorkKind tool, bool grid, CoopSession coop, Action<WorkKind> choose,
            Action<int> select, Action<WorkAction> change, Action toggle, Action mission, bool paused, Action begin)
        {
            images=texts=0;
            buttons.Clear();
            header=74;
            float left=width-Side, x=left+20;
            var state=coop.Current;
            Box(0,0,left,header,Ink);
            Box(left,0,Side,height,Ink);
            Box(0,height-52,left,52,Ink);
            Label(24,18,240,"Heimatdorf",26,Paper,true);
            Label(226,23,230,$"SIEGEL    {state.Seals.Length}",16,Gold,true);
            Label(420,23,280,coop.Role+(coop.Connected ? "   ·   verbunden" : "   ·   wartet"),
                16,coop.Connected ? Mint : Soft,true);
            Button(left-172,19,152,36,grid ? "Raster aus   G" : "Raster ein   G",toggle);
            Label(x,21,270,coop.Host ? "Dorf gestalten" : "Zu Besuch",25,Paper,true);
            Label(x,68,270,$"Frei    {board.Free.Stone} Stein   /   {board.Free.Wood} Holz",17,Mint,true);
            Box(x,109,272,2,Slate);
            if (coop.Host)
            {
                Label(x,133,270,"BAUPLAN",14,Soft,true);
                Button(x,168,128,40,"Mauer",()=>choose(WorkKind.Wall),tool==WorkKind.Wall);
                Button(x+136,168,136,40,"Turmausbau",()=>choose(WorkKind.TowerUpgrade),tool==WorkKind.TowerUpgrade);
                Button(x,216,272,40,"Graben ziehen",()=>choose(WorkKind.Trench),tool==WorkKind.Trench);
                Label(x,269,270,tool==WorkKind.Trench ? "Über freie Felder ziehen" :
                    tool==WorkKind.Wall ? "Freies Feld anklicken" : "Wachturm anklicken",16,Soft);
                Label(x,298,270,tool==WorkKind.Trench ? "Nur Arbeitszeit" : "6 Stein   ·   2 Holz",15,Gold);
            }
            else
            {
                Label(x,143,270,"Nur Ansicht",20,Gold,true);
                Label(x,190,270,"Sieh dich im Dorf um.",16,Paper);
                Label(x,221,270,"Der Gastgeber baut weiter.",16,Paper);
                Label(x,270,270,"Q / E    Drehen",16,Soft);
                Label(x,298,270,"Mausrad    Zoom",16,Soft);
            }
            Box(x,344,272,2,Slate);
            Label(x,366,270,$"AUFTRÄGE   {jobs.Length}",14,Soft,true);
            if (jobs.Length>0)
            {
                int i=Array.FindIndex(jobs,j=>j.Key==selected);
                var job=jobs[i];
                var part=job.FirstOrDefault(s=>s.State!=WorkState.Done) ?? job.First();
                int pct=(int)(100L*job.Sum(s=>s.Progress)/job.Sum(s=>s.Order.WorkSteps));
                Button(x,404,38,34,"<",()=>select(jobs[(i+jobs.Length-1)%jobs.Length].Key));
                Button(x+234,404,38,34,">",()=>select(jobs[(i+1)%jobs.Length].Key));
                Label(x+40,409,192,$"{i+1}   {Title(part.Order.Kind)}",16,Paper,true,true);
                Box(x,456,272,6,Slate);
                Box(x,456,2.72f*pct,6,Mint);
                Label(x,474,272,$"{State(part.State)}    {pct} %",16,Mint,true);
                if (coop.Host && part.State!=WorkState.Done)
                {
                    bool pause=part.State==WorkState.Paused;
                    Button(x,512,93,35,"Vorrang",()=>change(WorkAction.Prioritize));
                    Button(x+99,512,80,35,pause ? "Weiter" : "Pause",()=>change(pause ? WorkAction.Resume : WorkAction.Pause));
                    Button(x+185,512,87,35,"Abbruch",()=>change(WorkAction.Cancel));
                }
            }
            if (coop.Host)
            {
                if (paused) Button(x,height-140,272,46,"Bau starten   ·   Leertaste",begin,true);
                Button(x,height-79,272,50,"Zur Mission   H",mission,!paused);
            }
            else Label(x,height-66,270,"F8    Neu verbinden",16,Soft);
            Label(23,height-38,255,"Q / E   Drehen    ·    Rad   Zoom",15,Soft);
            Label(290,height-38,260,coop.Host ? "F5   Speichern     F9   Laden" : "Besuch   ·   Nur Ansicht",15,Mint,true);
            Label(553,height-38,345,coop.Error ?? state.Event ?? state.HostResult ?? "",15,Gold,true);
        }

        internal static IEnumerable<int> WeatherPath(GameSimulation game, int start, int worker)
        {
            int cell = start;
            for (int n = 0; cell >= 0 && n < Count; n++)
            {
                yield return cell;
                cell = worker < 0 ? game.Mission.NextCell(cell, AttackerKind.Walker) :
                    game.Construction.NextWorkCell(worker, cell);
            }
        }

        public void DrawWeather(GameSimulation game, ConstructionSnapshot board, CoopSession coop,
            Action next, long last)
        {
            images = texts = 0;
            buttons.Clear();
            header = 74;
            float left = width - Side, x = left + 20;
            var phase = game.Construction.CrossingState;
            bool ice = phase == Crossing.Ice;
            string title = ice ? "Frost" : phase == Crossing.Water ? "Wasser" : "Tauwetter";
            var unit = game.Mission.Capture().Attackers.FirstOrDefault();
            var job = board.Sections.FirstOrDefault();
            var worker = board.Workers[0];
            Box(0,0,left,header,Ink);
            Box(left,0,Side,height,Ink);
            Box(0,height-52,left,52,Ink);
            Label(24,18,320,"Die letzte Lücke",25,Paper,true);
            Label(295,22,240,"KOOP   /   WETTERTEST",16,Soft,true);
            Label(left-275,22,255,coop.Role + (coop.Connected ? "   ·   verbunden" : "   ·   wartet"),
                16,coop.Connected ? Mint : Coral,true);
            Label(x,21,260,"SCHRITT   " + game.Step,15,Soft,true);
            Label(x,57,270,title,30,Paper,true);
            Label(x,109,270,ice ? "Eis begehbar" : "Graben gesperrt",19,ice ? Mint : Coral,true);
            Box(x,156,272,2,Slate);
            Label(x,180,270,"WETTERFOLGE",14,Soft,true);
            Label(x,214,270,$"{MissionRules.FrostStep}    Frost",18,ice ? Mint : Paper,true);
            Label(x,248,270,$"{coop.ThawStep}    Tauwetter",18,phase==Crossing.Thawed ? Coral : Paper,true);
            Box(x,297,272,2,Slate);
            Label(x,320,270,"ARBEITSAUFTRAG",14,Soft,true);
            Label(x,352,270,"Graben am Westufer",19,Gold,true);
            Label(x,388,270,job == null ? "Start in Schritt 23" :
                $"{State(job.State)}   ·   {job.Progress} / {job.Order.WorkSteps}",16,Paper);
            Box(x,437,272,2,Slate);
            Label(x,462,270,"TESTANNAHME",14,Soft,true);
            Label(x,497,270,"Wer beim Tauen auf dem Eis",16,Paper);
            Label(x,523,270,"steht, geht noch ans Ufer.",16,Paper);
            Label(x,549,270,"Neue Einstiege sind gesperrt.",16,Paper);
            Label(x,height-121,270,coop.Error ?? coop.Current.Event ?? "",15,coop.Error==null ? Mint : Coral,true);
            if (coop.Host)
                Button(x,height-78,272,48,game.Step==last ? "Neustart    R" : "Weiter    Leertaste",next,true);
            else Label(x,height-64,270,"Weiter beim Gastgeber",16,Soft,true);
            Label(24,height-39,190,"Arbeitsgoblins",16,Gold,true);
            Label(230,height-39,180,"Angreifer",16,Mint,true);
            Label(480,height-39,395,coop.Host ? "F5   Speichern      F9   Laden      R   Neustart" :
                "F8   Neu verbinden",15,Paper);
            void Trace(int start, int index, Color color, float offset)
            {
                foreach (int cell in WeatherPath(game, start, index))
                {
                    var p = Project(MissionModels.Point(cell) + Vector3.forward*offset);
                    Box(p.x-4,p.y-4,8,8,Ink).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                    Box(p.x-3,p.y-3,6,6,color).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                }
            }
            if (worker.Section >= 0) Trace(worker.Cell, 0, Gold, .29f);
            Trace(unit.Active ? unit.Cell : Entrance, -1, Mint, -.29f);
            Trim();
        }

        private Vector2 Project(Vector3 point)
        {
            var p=camera.WorldToScreenPoint(point);
            return new Vector2(p.x/scale,height-p.y/scale);
        }

        public void Markers(GameSimulation game, LastGap map, WorkKind tool, List<int> stroke,
            int hover, Func<WorkKind,int,bool> available, MissionModels models, LastGapMission forecast)
        {
            void Dot(Vector3 world,Color color,float radius)
            {
                var p=Project(world);
                if (p.x<width-Side-radius && p.y>header+radius && p.y<height-52-radius)
                    Box(p.x-radius,p.y-radius,radius*2,radius*2,color).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            }
            if (!game.IsHome)
            foreach (var kind in new[]{AttackerKind.Walker,AttackerKind.Climber})
            {
                int cell=Entrance;
                for (int n=0;cell>=0 && n<Count;n++)
                {
                    Dot(MissionModels.Point(cell,map)+Vector3.forward*(kind==AttackerKind.Walker ? -.14f : .14f),
                        kind==AttackerKind.Walker ? Mint : Gold,3);
                    cell=game.Mission.NextCell(cell,kind);
                }
            }
            if (forecast!=null)
            {
                int cell=Entrance;
                for (int n=0;cell>=0 && n<Count;n++)
                {
                    Dot(MissionModels.Point(cell,map),Paper,2);
                    cell=forecast.NextCell(cell,AttackerKind.Walker);
                }
            }
            if (models.ShotTarget>=0)
                for (int n=0;n<12;n++)
                    Dot(Vector3.Lerp(MissionModels.Point(Tower)+Vector3.up*2.7f,
                        models.Target+Vector3.up*.6f,n/12f),Gold,3);
            int target=game.IsHome || tool==WorkKind.Trench ? hover : tool==WorkKind.Wall ? Gap : Tower;
            if (game.Mission?.Finished!=true && target>=0 && (available(tool,target) || hover==target))
            {
                var at=MissionModels.Point(target,map);
                Color color=available(tool,target) ? Paper : Coral;
                for (int n=0;n<16;n++) Dot(at+Quaternion.Euler(0,n*22.5f,0)*Vector3.forward*.68f,color,3);
                foreach (int i in stroke) Dot(MissionModels.Point(i,map),available(tool,i) ? Mint : Coral,7);
            }
            Trim();
        }

        private void Trim()
        {
            for (int i=images;i<panels.Count;i++) panels[i].enabled=false;
            for (int i=texts;i<labels.Count;i++) labels[i].enabled=false;
        }

        public void Dispose()
        {
            if (!canvas) return;
            canvas.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(canvas.gameObject);
            else UnityEngine.Object.DestroyImmediate(canvas.gameObject);
        }
    }
}
