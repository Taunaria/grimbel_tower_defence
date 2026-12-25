using static Grimbel.Map.Words;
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
        readonly Font titleFont=Resources.Load<Font>("A2/GrimbelSerifBold");
        readonly Font font=Resources.Load<Font>("A2/NunitoBold");
        const string EffectPref="LastGap.Workshop.EffectLevel";
        internal int EffectLevel=Mathf.Clamp(PlayerPrefs.GetInt(EffectPref,80),0,100);

        void ChangeLevel(int delta)
        {
            EffectLevel=Mathf.Clamp(EffectLevel+delta,0,100);
#if GRIMBEL_PLAYTEST
            if (TestTime.HasValue) return;
#endif
            PlayerPrefs.SetInt(EffectPref,EffectLevel);
            PlayerPrefs.Save();
        }

        bool more;
        Action menuItems,extraTools;
        readonly Action[] shortcuts=new Action[5];
        int keyboardSlot;

        public void ReadKeys(Func<KeyCode,bool> down=null,Func<KeyCode,bool> heldKey=null)
        {
            if (Modal) return;
            keys.Read(n=>{
                if (n>shortcuts.Length || shortcuts[n-1]==null) return;
                keyboardSlot=n;
                shortcuts[n-1]();
            },Ask,down,heldKey,Settings.bindings);
        }

        bool held;
        readonly List<Rect> shields=new();
        readonly WorkshopKeys keys=new();
        public bool Diagnostic { get; private set; }
        bool paths, book;
        Action accepted;
        string question;
        float left, dock;
        public bool Modal => saveSession!=null || flow.Open || book || more;
        public WorkshopKeys Keys => keys;
        private readonly Camera camera;
        private readonly Canvas canvas;
        private readonly RectTransform background;
        private readonly List<WorkshopImage> panels=new();
        private readonly List<Text> labels=new();
        private readonly List<(Rect area,Action click)> buttons=new();
        private int images, texts;
        private int header;
        private float width,height,scale;
        private Vector2 cursor;
        static readonly Color Ink=new Color32(53,29,19,255), Mint=new Color32(148,225,183,255),
            Gold=new Color32(255,210,114,255), Paper=new Color32(255,240,206,255),
            Soft=new Color32(255,232,189,255), Coral=new Color32(255,173,133,255);

        public MissionHud(Camera camera)
        {
            this.camera=camera;
            LoadArt();
            LoadPoses();
            Application.focusChanged+=FocusChanged;
            canvas=new GameObject("Dorfwacht",typeof(Canvas)).GetComponent<Canvas>();
            LoadSettings();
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

        internal void SeparateUI(bool separate)
        {
            canvas.renderMode=separate ? RenderMode.ScreenSpaceOverlay : RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=separate ? null : camera;
            canvas.planeDistance=1;
        }

        public float Layout()
        {
            scale=Mathf.Min(camera.pixelWidth/1220f,camera.pixelHeight/720f)*(Modal ? 1 : Settings.hud*.01f);
            canvas.scaleFactor=scale;
            width=camera.pixelWidth/scale;
            height=camera.pixelHeight/scale;
            return scale;
        }

        public void FrameCamera(float angle,float zoom,bool terrain=false)
        {
            float bottom=terrain ? 184 : 128;
            float factor=Layout()/camera.pixelHeight;
            float sin=Mathf.Abs(Mathf.Sin(angle*Mathf.Deg2Rad)),cos=Mathf.Abs(Mathf.Cos(angle*Mathf.Deg2Rad));
            camera.orthographicSize=zoom*.515f*Mathf.Max((Width*cos+Depth*sin+1)/camera.aspect,
                ((Width*sin+Depth*cos)*.74f+3)/(1-(104+bottom)*factor));
            camera.transform.rotation=Quaternion.Euler(47,angle,0);
            camera.transform.position=pan+new Vector3(Width/2,1.8f,Depth/2)-camera.transform.forward*40
                -camera.transform.up*(camera.orthographicSize*(bottom-104)*factor);
        }

        private T Element<T>(List<T> pool,int index,Rect rect,Color color) where T:Graphic
        {
            if (index==pool.Count)
            {
                var obj=new GameObject(typeof(T).Name,typeof(RectTransform),typeof(T));
                obj.transform.SetParent(typeof(T)==typeof(WorkshopImage) ? background : canvas.transform,false);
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
            if (item is WorkshopImage image)
            {
                image.Pose(WorkshopImage.Layer.Still);
                image.sprite=null;
                image.type=Image.Type.Simple;
                image.preserveAspect=false;
                image.pixelsPerUnitMultiplier=1;
            }
            return item;
        }

        private WorkshopImage Box(float x,float y,float w,float h,Color color) =>
            Element(panels,images++,new Rect(x,y,w,h),color);

        private void Label(float x,float y,float w,string value,int size,Color color,bool bold=false,bool center=false)
        {
            if (Settings.contrast && !Modal) color=color==Ink ? Color.black : Color.white;
            if (!Modal) size=Mathf.RoundToInt(size*Settings.size*.01f);
            var label=Element(labels,texts++,new Rect(x,y,w,size+8),color);
            label.font=size>=22 && bold ? titleFont : font;
            label.fontSize=size;
            label.fontStyle=FontStyle.Normal;
            label.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=14;
            label.resizeTextMaxSize=size;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;
            label.verticalOverflow=VerticalWrapMode.Truncate;
            label.text=value;
        }

        void Panel(float x,float y,float w,float h)
        {
            shields.Add(new Rect(x,y,w,h));
            Paint(Art.Tafel,x,y,w,h);
        }

        void Sign(float x,float y,float w,float h)
        {
            shields.Add(new Rect(x,y,w,h));
            Paint(Art.Schild,x,y,w,h);
        }

        void Button(float x,float y,float w,float h,string title,Action click,bool highlight=false)
        {
            var area=new Rect(x,y,w,h);
            buttons.Add((area,click));
            bool hover=area.Contains(cursor);
            Paint(hover || highlight ? Art.Aktion : Art.Schild,x,y,w,h,
                hover && held ? Color.gray : Color.white);
            Label(x+7,y+(h-24)/2+(hover && held ? 2 : 0),w-14,title,16,hover || highlight ? Ink : Paper,true,true);
        }

#if GRIMBEL_PLAYTEST
        internal (Vector2 at,bool held)? TestPointer;
        internal bool ShowingSpeech => Builder.Line!=null &&
            labels.Any(label=>label.enabled && label.text==Builder.Line && !label.raycastTarget);
        internal void CheckTypography()
        {
            const string sample="Öl, Äste, Füße · 12,5 s · 3/3";
            string glyphs=sample+Words.Current.Glyphs();
            foreach (Font face in new[]{font,titleFont})
            {
                face.RequestCharactersInTexture(glyphs,18);
                foreach (char c in glyphs)
                    if (!face.HasCharacter(c)) throw new InvalidOperationException($"Missing U+{(int)c:X4} in {face.name}");
            }
            Panel(left+322,110,576,54);
            Label(left+335,122,550,sample+"    ·    123456 Stein / 987654 Holz",18,Paper,true,true);
        }
#endif
        public bool Input(Vector3 mouse, bool pressed)
        {
            held=UnityEngine.Input.GetMouseButton(0);
            if (pressed) { keyboardSlot=0; gearFocus=bookFocus=false; }
            var previous=cursor;
            cursor=new Vector2(mouse.x/scale,height-mouse.y/scale);
#if GRIMBEL_PLAYTEST
            if (TestPointer is { } test)
            {
                cursor=new Vector2(left+test.at.x,height-test.at.y);
                held=test.held;
            }
#endif
            if (pressed || held || cursor!=previous || UnityEngine.Input.anyKey ||
                UnityEngine.Input.mouseScrollDelta!=Vector2.zero) Builder.Wake(Now);
            if (flow.Open && !book)
            {
                if (pressedSign!=null && !held)
                {
                    var id=pressedSign;
                    pressedSign=null;
                    if (flow.Top==MenuFlow.Page.Main && menuTargets.Exists(t=>t.id==id && t.area.Contains(cursor)))
                        flow.Activate(id);
                    return true;
                }
                if (pressed)
                    foreach (var target in menuTargets)
                        if (target.area.Contains(cursor))
                        {
                            if (held && flow.Top==MenuFlow.Page.Main) pressedSign=target.id;
                            else flow.Activate(target.id);
                            break;
                        }
                return true;
            }
            for (int i=buttons.Count-1;i>=0;i--)
                if (buttons[i].area.Contains(cursor))
                {
                    if (pressed) buttons[i].click();
                    return true;
                }
            return Modal || shields.Exists(r=>r.Contains(cursor));
        }

        public void Ask(string title,Action action)
        {
            question=title;
            accepted=action;
            book=more=false;
            PushMenu(MenuFlow.Page.Dialog,"cancel");
        }

        public void Dismiss()
        {
            pressedSign=null;
            if (restoreCamera) SeparateUI(false);
            restoreCamera=false;
            CancelSettings();
            CloseSolo();
            saveSession=null;
            loadEntry=null;
            accepted=null;
            book=more=false;
            flow.Clear();
            menuTargets.Clear();
            buttons.Clear();
        }
        public void Reset()
        {
            Dismiss();
            gearFocus=bookFocus=false;
            ResetMotion();
            ForgetReactions();
            keyboardSlot=0;
            paths=false;
            keys.Clear();
        }

        public void ToggleDiagnostic()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || GRIMBEL_PLAYTEST
            Diagnostic=!Diagnostic;
#endif
        }

        public bool ReadOverlay(Func<KeyCode,bool> down=null,Func<KeyCode,bool> modifier=null)
        {
            CheckDisplayRestore();
            down ??= UnityEngine.Input.GetKeyDown;
            if (saveSession!=null) { SaveInput(down,UnityEngine.Input.inputString); return true; }
            if (flow.Open && !book)
            {
                ReadMenu(down,modifier ?? UnityEngine.Input.GetKey);
                return true;
            }
            if (!Modal && leaveVillage!=null && down(KeyCode.Escape))
            {
                leaveVillage();
                return true;
            }
            if (!Modal && (down(KeyCode.O) || gearFocus && down(KeyCode.Return)))
            {
                OpenWorkshop();
                return true;
            }
            if ((!Modal || book) && down(KeyCode.F3)) ToggleDiagnostic();
            if (book)
            {
                ReadBook(down);
                return true;
            }
            if (!Modal && (down(KeyCode.F1) || bookFocus && down(KeyCode.Return)))
            {
                OpenBook();
                return true;
            }
            if (!Modal)
            {
                if (UnityEngine.Input.anyKeyDown) gearFocus=bookFocus=false;
                return false;
            }
            if (down(KeyCode.Escape)) Dismiss();
            return true;
        }

        void BeginFrame()
        {
            if (signCount>0 && (!AtMain || book || flow.Top!=MenuFlow.Page.Main))
            {
                SignShadows(0);
                signCount=0;
            }
            images=texts=0;
            buttons.Clear();
            shields.Clear();
            menuItems=extraTools=null;
            Array.Clear(shortcuts,0,shortcuts.Length);
            header=60;
            left=(width-1220)/2;
            shields.Add(new Rect(left,0,1220,59));
            dock=height-128;
        }

        void Overlay(GameSimulation game,bool visitor=false)
        {
#if GRIMBEL_PLAYTEST
            if (TestPointer?.held==true) CheckTypography();
#endif
            if (Diagnostic)
            {
                Panel(left+12,115,286,86);
                Label(left+24,121,262,T("missionHud.diagnostics.step", ("step", game.Step)),17,Gold,true);
                Label(left+24,148,262,game.RuleVersion,15,Paper);
                Label(left+24,171,262,T("missionHud.orders.f.close", ("count", game.Construction.Capture().Sections.Length)),14,Soft);
            }
            if (keys.Cell>=0 && !visitor && !Modal && game.Mission?.Finished!=true)
            {
                var point=Project(MissionModels.Point(keys.Cell));
                Box(point.x-7,point.y-7,14,14,Gold).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                Panel(left+5,60,469,45);
                Label(left+18,70,402,T("missionHud.ctrl.bind.clear.alt", ("site", keys.Name), ("binding", keys.Binding=="" ? "–" : keys.Binding)),16,Paper,true);
                Button(left+421,66,40,32,"×",keys.Clear);
            }
            if (!Modal) return;
            buttons.Clear();
            // Hide underlying type as the canvas pools all text above the pictures.
            for (int i=0;i<texts;i++) labels[i].enabled=false;
            // The workshop replaces the HUD. Do not leave empty signs around its edges.
            if (flow.Open && !book) images=0;
            Box(0,0,width,height,new Color(0,0,0,.62f));
            if (saveSession!=null) { DrawSaves(); return; }
            if (book)
            {
                DrawBook();
                return;
            }
            if (flow.Open) { DrawMenu(); return; }
            float x=width/2-270,y=height/2-120;
            Panel(x,y,540,285);
            Label(x+24,y+12,490,T("missionHud.more.earthworks"),23,Gold,true,true);
            extraTools?.Invoke();
            Button(x+155,y+230,230,41,T("missionHud.back.esc"),Dismiss);
        }

        private static string Title(WorkKind kind) => kind switch
        {
            WorkKind.Support=>T("missionHud.support"), WorkKind.Wall=>T("missionHud.wall"), WorkKind.Trench=>T("missionHud.trench"), WorkKind.Repair=>T("missionHud.repair"), WorkKind.Terrain=>T("missionHud.terrain"), _=>T("missionHud.ballista")
        };

        private static string State(WorkState state) => state switch
        {
            WorkState.NeedsSupport=>T("missionHud.no.support"), WorkState.TooSteep=>T("missionHud.too.steep"),
            WorkState.MissingMaterials=>T("missionHud.need.supplies"), WorkState.NoAccess=>T("missionHud.no.access"),
            WorkState.Paused=>T("missionHud.paused"), WorkState.Disabled=>T("missionHud.share"), WorkState.Done=>T("missionHud.done"),
            WorkState.Walking=>T("missionHud.walking"), WorkState.Working=>T("missionHud.working"), _=>T("missionHud.waiting")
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
            int hover, Func<WorkKind,int,bool> available, MissionModels models, LastGapMission forecast, Understory plants)
        {
            void Dot(Vector3 world,Color color,float radius,bool outline=false)
            {
                var p=Project(world);
                float outer=outline ? radius+1 : radius;
                if (p.y<=header+outer || p.y>=dock-outer || shields.Exists(r=>r.Contains(p))) return;
                void Diamond(float size,Color tint)
                {
                    var rect=Box(p.x-size,p.y-size,size*2,size*2,tint).rectTransform;
                    if (outline)
                    {
                        // Pooled panels normally rotate about the top left.
                        rect.pivot=new Vector2(.5f,.5f);
                        rect.anchoredPosition=new Vector2(p.x,-p.y);
                    }
                    rect.localRotation=Quaternion.Euler(0,0,45);
                }
                if (outline) Diamond(outer,Ink);
                Diamond(radius,color);
            }
#if GTD_G7
            if (Survey!=null)
            {
                SurveyMap(map,plants);
                Overlay(game);
                Trim();
                return;
            }
#endif
            if (!game.IsHome && (paths || Diagnostic))
            foreach (var kind in new[]{AttackerKind.Walker,AttackerKind.Climber})
            {
                int cell=Entrance;
                for (int n=0;cell>=0 && n<Count;n++)
                {
                    plants?.Reserve(cell);
                    Dot(MissionModels.Point(cell,map)+Vector3.forward*(kind==AttackerKind.Walker ? -.14f : .14f),
                        kind==AttackerKind.Walker ? Mint : Gold,3,outline:true);
                    cell=game.Mission.NextCell(cell,kind);
                }
            }
            if (forecast!=null && (paths || Diagnostic))
            {
                int cell=Entrance;
                for (int n=0;cell>=0 && n<Count;n++)
                {
                    plants?.Reserve(cell);
                    Dot(MissionModels.Point(cell,map),Paper,2,outline:true);
                    cell=forecast.NextCell(cell,AttackerKind.Walker);
                }
            }
            int target=game.IsHome || tool==WorkKind.Trench ? hover : tool==WorkKind.Wall ? Gap : Tower;
            if (stroke.Count>0) target=stroke[0];
            if (game.Mission?.Finished!=true && target>=0 && (stroke.Count>0 || available(tool,target) || hover==target))
            {
                plants?.Reserve(target);
                foreach(int i in stroke) plants?.Reserve(i);
                var at=MissionModels.Point(target,map);
                Color color=available(tool,target) ? Paper : Coral;
                for (int n=0;n<16;n++) Dot(at+Quaternion.Euler(0,n*22.5f,0)*Vector3.forward*.68f,color,3);
                foreach (int i in stroke) Dot(MissionModels.Point(i,map),available(tool,i) ? Mint : Coral,7);
            }
            SpeechBubble(map);
            Overlay(game);
            Trim();
        }

        private void Trim()
        {
            for (int i=images;i<panels.Count;i++) panels[i].enabled=false;
            for (int i=texts;i<labels.Count;i++) labels[i].enabled=false;
        }

        void FocusChanged(bool focused)
        {
            pressedSign=null;
            ForgetReactions();
        }

        public void Dispose()
        {
            CancelSettings();
            CloseSolo();
            ReleaseLoadArt();
            if (miefburg) GapView.Release(miefburg);
            if (logo) GapView.Release(logo);
            foreach (var sign in mainSigns) if (sign) GapView.Release(sign);
            if (sampleClip) GapView.Release(sampleClip);
            if (glowProfile) GapView.Release(glowProfile);
            if (!canvas) return;
            canvas.gameObject.SetActive(false);
            Application.focusChanged-=FocusChanged;
            foreach (var picture in networkArt.Values) if (picture) GapView.Release(picture);
            foreach (var picture in pictures.Values) if (picture) GapView.Release(picture);
            foreach (var pose in poses) if (pose) GapView.Release(pose);
            if (restingBuilder) GapView.Release(restingBuilder);
            foreach (var sprite in sprites) GapView.Release(sprite);
            if (Application.isPlaying) UnityEngine.Object.Destroy(canvas.gameObject);
            else UnityEngine.Object.DestroyImmediate(canvas.gameObject);
        }
    }
}
