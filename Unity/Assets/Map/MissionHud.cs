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
        readonly Texture2D sheet=Resources.Load<Texture2D>("Workshop");
        readonly Dictionary<Rect,Sprite> sprites=new();
        readonly List<Rect> shields=new();
        readonly WorkshopKeys keys=new();
        public bool Diagnostic { get; private set; }
        bool paths, book;
        Action accepted;
        string question;
        float left, dock;
        public bool Modal => accepted!=null || book;
        public WorkshopKeys Keys => keys;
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
        private static readonly Color Ink=new Color32(47,24,16,255), Slate=new Color32(103,54,24,255),
            Mint=new Color32(117,235,191,255), Gold=new Color32(255,195,94,255),
            Paper=new Color32(254,245,219,255), Soft=new Color32(234,205,158,255),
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

        public void FrameCamera(float angle,float zoom)
        {
            float factor=Layout()/camera.pixelHeight;
            float sin=Mathf.Abs(Mathf.Sin(angle*Mathf.Deg2Rad)),cos=Mathf.Abs(Mathf.Cos(angle*Mathf.Deg2Rad));
            camera.orthographicSize=zoom*.515f*Mathf.Max((Width*cos+Depth*sin+1)/camera.aspect,
                ((Width*sin+Depth*cos)*.74f+3)/(1-188*factor));
            camera.transform.rotation=Quaternion.Euler(47,angle,0);
            camera.transform.position=new Vector3(Width/2,1.8f,Depth/2)-camera.transform.forward*40
                -camera.transform.up*(camera.orthographicSize*68*factor);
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
            if (item is Image image) image.sprite=null;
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
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=12;
            label.resizeTextMaxSize=size;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;
            label.verticalOverflow=VerticalWrapMode.Overflow;
            label.text=value;
        }

        // A2 is the source atlas. Slice illustrations and blank lengths of wood,
        // never the example counters, map or tool captions.
        void Art(float x,float y,float w,float h,int u,int v,int sw,int sh)
        {
            var source=new Rect(u,sheet.height-v-sh,sw,sh);
            if (!sprites.TryGetValue(source,out var sprite))
                sprites[source]=sprite=Sprite.Create(sheet,source,Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            Box(x,y,w,h,Color.white).sprite=sprite;
        }

        void Panel(float x,float y,float w,float h)
        {
            shields.Add(new Rect(x,y,w,h));
            Box(x,y+3,w,h,Ink);
            Box(x,y,w,h,new Color32(187,116,46,255));
            Box(x+2,y+2,w-4,h-4,Ink);
        }

        void Sign(float x,float y,float w,float h)
        {
            shields.Add(new Rect(x,y,w,h));
            Art(x,y,28,h,475,14,34,67);
            Art(x+28,y,w-47,h,507,14,8,67);
            Art(x+w-19,y,19,h,830,14,23,67);
        }

        void Button(float x,float y,float w,float h,string title,Action click,bool highlight=false)
        {
            var area=new Rect(x,y,w,h);
            buttons.Add((area,click));
            bool light=area.Contains(cursor) || highlight;
            Box(x,y,w,h,light ? Paper : new Color32(184,115,53,255));
            Box(x+1,y+1,w-2,h-2,light ? Gold : Slate);
            Label(x+3,y+(h-23)/2,w-6,title,15,light ? Ink : Paper,true,true);
        }

        public bool Input(Vector3 mouse, bool pressed)
        {
            cursor=new Vector2(mouse.x/scale,height-mouse.y/scale);
            for (int i=buttons.Count-1;i>=0;i--)
                if (buttons[i].area.Contains(cursor))
                {
                    if (pressed) buttons[i].click();
                    return true;
                }
            return Modal || shields.Exists(r=>r.Contains(cursor));
        }

        public void Ask(string title,Action action) { question=title; accepted=action; book=false; }
        public void Dismiss() { accepted=null; book=false; }
        public void Reset()
        {
            Dismiss();
            paths=false;
            keys.Clear();
        }

        public void ToggleDiagnostic()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || GRIMBEL_PLAYTEST
            Diagnostic=!Diagnostic;
#endif
        }

        public bool ReadOverlay()
        {
            if (UnityEngine.Input.GetKeyDown(KeyCode.F3)) ToggleDiagnostic();
            if (!Modal) return false;
            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape)) Dismiss();
            return true;
        }

        void BeginFrame()
        {
            images=texts=0;
            buttons.Clear();
            shields.Clear();
            header=60;
            left=(width-1220)/2;
            shields.Add(new Rect(left,0,1220,56));
            dock=height-128;
        }

        void Overlay(GameSimulation game,bool visitor=false)
        {
            if (Diagnostic)
            {
                Panel(left+12,115,286,86);
                Label(left+24,121,262,$"Diagnose   ·   Schritt {game.Step}",17,Gold,true);
                Label(left+24,148,262,game.RuleVersion,15,Paper);
                Label(left+24,171,262,$"Aufträge   {game.Construction.Capture().Sections.Length}    ·    F3 schließen",14,Soft);
            }
            if (keys.Cell>=0 && !visitor && !Modal && game.Mission?.Finished!=true)
            {
                var point=Project(MissionModels.Point(keys.Cell));
                Box(point.x-7,point.y-7,14,14,Gold).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                Panel(left+325,112,564,45);
                Label(left+336,121,492,keys.Name+"   ·   Strg + 1–9 belegen/lösen    ·    Alt + "+(keys.Binding=="" ? "–" : keys.Binding),16,Paper,true);
                Button(left+842,118,40,32,"×",keys.Clear);
            }
            if (!Modal) return;
            buttons.Clear();
            // Hide underlying type as the canvas pools all text above the pictures.
            for (int i=0;i<texts;i++) labels[i].enabled=false;
            Box(0,0,width,height,new Color(0,0,0,.62f));
            float x=width/2-270,y=height/2-120;
            Panel(x,y,540,240);
            if (book)
            {
                Label(x+24,y+12,490,"Feldbuch   ·   Die letzte Lücke",23,Gold,true);
                Label(x+24,y+56,490,"Den Kessel zwei Wellen lang schützen.",18,Paper,true);
                Label(x+24,y+90,490,"Q/E drehen   ·   Mausrad zoomen   ·   G Raster",16,Soft);
                if (!visitor)
                {
                    Label(x+24,y+120,490,"Werkzeug wählen, Ziel prüfen und Bau bestätigen.",16,Soft);
                    Label(x+24,y+148,490,"Tab blättert · Strg + Ziffer belegt · Alt + Ziffer wählt",16,Soft);
                }
                Button(x+155,y+190,230,36,"Zurück   Esc",Dismiss);
            }
            else
            {
                Label(x+20,y+48,500,question,22,Paper,true,true);
                Label(x+20,y+88,500,"Diese Änderung wird sofort wirksam.",16,Soft,false,true);
                Button(x+45,y+152,210,48,"Abbrechen   Esc",Dismiss);
                Button(x+285,y+152,210,48,"Bestätigen",()=>{ var action=accepted; Dismiss(); action(); },true);
            }
        }

        private static string Title(WorkKind kind) => kind switch
        {
            WorkKind.Wall=>"Mauer", WorkKind.Trench=>"Graben", WorkKind.Repair=>"Reparatur", WorkKind.Terrain=>"Gelände", _=>"Balliste"
        };

        private static string State(WorkState state) => state switch
        {
            WorkState.MissingMaterials=>"Material fehlt", WorkState.NoAccess=>"Kein Zugang",
            WorkState.Paused=>"Pausiert", WorkState.Disabled=>"Anteil 0 %", WorkState.Done=>"Fertig",
            WorkState.Walking=>"Anmarsch", WorkState.Working=>"In Arbeit", _=>"Wartet"
        };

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
                if (p.y>header+radius && p.y<dock-radius && !shields.Exists(r=>r.Contains(p)))
                    Box(p.x-radius,p.y-radius,radius*2,radius*2,color).rectTransform.localRotation=Quaternion.Euler(0,0,45);
            }
            if (!game.IsHome && (paths || Diagnostic))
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
            if (forecast!=null && (paths || Diagnostic))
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
            if (stroke.Count>0) target=stroke[0];
            if (game.Mission?.Finished!=true && target>=0 && (stroke.Count>0 || available(tool,target) || hover==target))
            {
                var at=MissionModels.Point(target,map);
                Color color=available(tool,target) ? Paper : Coral;
                for (int n=0;n<16;n++) Dot(at+Quaternion.Euler(0,n*22.5f,0)*Vector3.forward*.68f,color,3);
                foreach (int i in stroke) Dot(MissionModels.Point(i,map),available(tool,i) ? Mint : Coral,7);
            }
            Overlay(game);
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
            foreach (var sprite in sprites.Values) GapView.Release(sprite);
            if (Application.isPlaying) UnityEngine.Object.Destroy(canvas.gameObject);
            else UnityEngine.Object.DestroyImmediate(canvas.gameObject);
        }
    }
}
