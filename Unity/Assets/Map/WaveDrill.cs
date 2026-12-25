using System;
using System.Collections.Generic;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    // A playable rehearsal, independent of the tutorial, LAN session and profile rewards.
    public sealed partial class WaveDrill : MonoBehaviour
    {
        static LanguageCatalog catalog;
        static string Text(object key, params (string, object)[] args)
        {
            catalog ??= new LanguageCatalog(Resources.Load<TextAsset>("Language/waves.de").text,
                Resources.Load<TextAsset>("Language/waves.en").text, strict:true);
            return catalog.Localized(Words.Current.Language, "wave." + key, args);
        }
        internal static string Title => Text("title");

        GapView owner, board;
        Canvas menu;
        Camera eye;
        Vector3 position;
        Quaternion rotation;
        float size;
        Color background;
        CameraClearFlags clear;
        Renderer[] parked;
        GameObject props, gate;
        readonly Dictionary<int,GrimbelActor> actors = new();
        WaveGround ground;
        CampaignWaves waves;
        string mission;
        WaveLevel level = WaveLevel.Baumeister;
        int players = 1, workers = 2, flow;
        bool filled, fled;
        double elapsed;
        int speed = 1;
        bool checking;

        internal void Open(GapView land, Canvas hud, string selected)
        {
            owner = land;
            menu = hud;
            eye = GetComponent<Camera>();
            position = transform.position;
            rotation = transform.rotation;
            size = eye.orthographicSize;
            background = eye.backgroundColor;
            clear = eye.clearFlags;
            owner.enabled = menu.enabled = false;
            parked = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => !r.forceRenderingOff).ToArray();
            foreach (var r in parked) r.forceRenderingOff = true;
            board = owner.TrainingBoard();
            board.SetAngle(0);
            // Reserve the left edge for the group list, including on 16:10 displays.
            eye.orthographicSize = Mathf.Max(eye.orthographicSize, 13.9f / eye.aspect);
            transform.position -= Vector3.right * 2.45f;
            props = new GameObject("Wave exercise");
            Place("Cauldron", Goal, 150, 1.15f);
            Place("Workshop", Construction.Home, 205, .74f);
            Place("Watchtower", Tower, 175, .82f);
            Place("Tree", Cell(19,13), 32);
            Place("Tree", Cell(2,12), 117);
            Place("Boulder", Cell(3,3), 75);
            gate = Place("Wall", Gap, 90);
            var scale = gate.transform.localScale;
            scale.x *= .5f;
            gate.transform.localScale = scale;
            Restart(selected);
#if GRIMBEL_PLAYTEST
            checking = Environment.GetCommandLineArgs().Contains("-checkWaves");
            if (checking) StartCoroutine(CheckWaves());
#endif
        }

        GameObject Place(string model, int cell, float yaw = 0, float scale = 1)
        {
            var obj = Instantiate(Resources.Load<GameObject>("Grimbel/" + model), props.transform, false);
            obj.transform.localScale *= scale;
            obj.transform.SetPositionAndRotation(Point(cell), Quaternion.Euler(0,yaw,0));
            return obj;
        }

        Vector3 Point(int cell)
        {
            var point = MissionModels.Point(cell, board.Map);
            if (Pond(cell)) point.y = PondLevelCm * .01f - .22f;
            if (Wall(cell)) point.y += 1;
            return point;
        }

        void Restart(string selected)
        {
            mission = selected;
            ground = new WaveGround(board.Map);
            waves = new CampaignWaves(new WavePlan(mission, level, 1222, players), ground, workers, 24);
            filled = fled = false;
            flow = 0;
            elapsed = 0;
            speed = 1;
            RenderUnits();
        }

        void Advance()
        {
            waves.Step(workers, flow, filled, fled);
        }

        void Skip()
        {
            if (waves.Finished || waves.Start <= waves.Tick) return;
            waves.Paused = false;
            while (!waves.Finished && waves.Tick < waves.Start) Advance();
            RenderUnits();
        }

        void Update()
        {
            if (checking) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.Space)) waves.Paused = !waves.Paused;
            if (!waves.Paused && !waves.Finished)
            {
                elapsed += Time.unscaledDeltaTime * speed * SimulationTime.StepsPerSecond;
                while (elapsed >= 1) { Advance(); elapsed--; }
                RenderUnits();
            }
        }

        void RenderUnits()
        {
            gate.SetActive(ground.Closed(Gap));
            foreach (var id in actors.Keys.Where(id => !waves.Units.Any(u => u.Id == id)).ToArray())
            {
                Destroy(actors[id].gameObject);
                actors.Remove(id);
            }
            foreach (var u in waves.Units)
            {
                if (!actors.TryGetValue(u.Id, out var actor))
                {
                    var model = u.Role == Raider.Climber ? "Climber" : "Walker";
                    float scale = u.Role == Raider.Captain ? 1.68f : u.Role == Raider.Newt ? 1f : 1.25f;
                    actor = Place(model, u.Cell, 0, scale).GetComponent<GrimbelActor>();
                    actors.Add(u.Id, actor);
                }
                var from = Point(u.Cell);
                var to = u.Next < 0 ? from : Point(u.Next);
                var direction = Vector3.ProjectOnPlane(to - from, Vector3.up);
                if (direction.sqrMagnitude > .001f) actor.transform.rotation = Quaternion.LookRotation(direction);
                actor.transform.position = u.Next < 0 ? from : Vector3.Lerp(from,to,(float)u.Travel/u.Duration);
                if (u.Role == Raider.Captain)
                    actor.transform.position += Vector3.forward * .42f;
                var action = u.Next < 0 ? GrimbelActor.Action.Idle :
                    Wall(u.Next) ? GrimbelActor.Action.Climb : GrimbelActor.Action.Walk;
                actor.Sample(action, ((waves.Tick + u.Id) % 8) / 8f);
            }
        }

        void Close()
        {
            foreach (var r in parked) if (r) r.forceRenderingOff = false;
            Destroy(props);
            Destroy(board);
            transform.SetPositionAndRotation(position, rotation);
            eye.orthographicSize = size;
            eye.backgroundColor = background;
            eye.clearFlags = clear;
            menu.enabled = owner.enabled = true;
            enabled = false;
            Destroy(this);
        }

        static readonly Color Ink = new Color32(20,37,35,244), Gold = new Color32(255,215,132,255),
            Cream = new Color32(255,245,219,255), Mint = new Color32(140,238,200,255);
        static Color Tone(Raider role) => role switch
        {
            Raider.Newt => Color.cyan, Raider.Captain => Gold, Raider.Climber => Mint, _ => Cream
        };

        static void Panel(Rect r, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Label(Rect r, string text, Color color, int font = 16, bool center = false)
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = font, fontStyle = FontStyle.Bold,
                alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft };
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }

        bool Button(float x, float y, float width, string text, bool active = false)
        {
            var r = new Rect(x,y,width,34);
            Panel(r, r.Contains(Event.current.mousePosition) ? Cream : active ? Gold : new Color32(55,88,77,255));
            Label(r,text, active || r.Contains(Event.current.mousePosition) ? Ink : Cream, 15, true);
            return !checking && GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        void OnGUI()
        {
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)/2,(Screen.height-720*scale)/2,0),
                Quaternion.identity, Vector3.one * scale);
            Panel(new Rect(0,0,1280,98),Ink);
            Label(new Rect(20,3,400,40),Title + "  ·  " + Text("sample"),Gold,14);
            if (Button(20,51,400,Words.T("campaign."+mission.Replace('-','.')+".name")+"  ›"))
                Restart(mission == CampaignProgress.Blubbern ? CampaignProgress.Mill :
                    mission == CampaignProgress.Mill ? CampaignProgress.Finale : CampaignProgress.Blubbern);
            Label(new Rect(432,3,200,40),Text("restartHint"),Mint,14);
            if (Button(432,51,195,Text(level)))
            {
                level = (WaveLevel)(((int)level + 1) % 3);
                Restart(mission);
            }
            if (Button(635,51,174,Text("team",("players",players),("workers",workers))))
            {
                (players,workers) = players == 1 ? (2,2) : workers == 2 ? (2,4) : (1,2);
                Restart(mission);
            }
            Label(new Rect(635,3,200,40),Text("stock",("stock",waves.Plan.SupplyPercent)),Cream);
            if (Button(817,51,140,Text("reset"))) Restart(mission);
            if (Button(965,51,132,Text("exit"))) { Close(); GUIUtility.ExitGUI(); }
            if (Button(1105,51,151,Text(waves.Paused ? "play" : "pause"),true)) waves.Paused = !waves.Paused;
            Label(new Rect(817,3,440,40), Text("wave",("wave",waves.Wave),("life",waves.Life),("count",waves.Repelled)), Gold);

            Panel(new Rect(14,112,278,66+waves.Groups.Count*54),Ink);
            string state = waves.Finished ? Text(waves.State) : waves.Tick < waves.Start ?
                Text("ready",("time",(waves.Start-waves.Tick+9)/10)) :
                Text(waves.State == MissionPhase.Attack ? "active" : "clear");
            Label(new Rect(26,118,255,37),state,Gold,19);
            for (int i=0; i<waves.Groups.Count; i++)
            {
                var group = waves.Groups[i];
                var q = waves.Queue(i);
                float y = 160+i*54;
                Label(new Rect(26,y,255,26),$"{Text(group.Side)}  ·  {group.Count} × {Text(group.Role)}",Tone(group.Role));
                string info = q.Blocked == CampaignWaves.WaitLimit ? Text("repelled") :
                    waves.Finished ? Text("ended") :
                    q.Blocked > 0 && q.Remaining > 0 ? Text("waiting",("time",(CampaignWaves.WaitLimit-q.Blocked+9)/10)) :
                    q.Remaining > 0 && q.Due > waves.Tick ? Text("ready",("time",(q.Due-waves.Tick+9)/10)) :
                    Text("left",("count",q.Remaining));
                Label(new Rect(26,y+24,255,25),info,Cream,14);
            }

            foreach (var u in waves.Units)
            {
                var screen = eye.WorldToScreenPoint(actors[u.Id].transform.position);
                var pos = new Vector2((screen.x-Screen.width/2)/scale+640,(Screen.height/2-screen.y)/scale+360);
                if (!u.Returning)
                {
                    if (u.Role == Raider.Captain || u.Role == Raider.Newt)
                    {
                        Panel(new Rect(pos.x-11,pos.y-51,22,6),Tone(u.Role));
                    }
                    Panel(new Rect(pos.x-13,pos.y-44,26,5),Ink);
                    Panel(new Rect(pos.x-13,pos.y-44,26f*u.Health/(u.Role==Raider.Captain ? 12 : 4),4),Tone(u.Role));
                    if (!checking && GUI.Button(new Rect(pos.x-17,pos.y-48,34,58),GUIContent.none,GUIStyle.none))
                    {
                        waves.Hit(u.Id,4);
                        RenderUnits();
                        break;
                    }
                }
            }

            Panel(new Rect(0,610,1280,110),Ink);
            for (int i=0; i<4; i++)
            {
                var side = (Approach)i;
                int cell = ground.Entrance(side);
                bool closed = ground.Closed(cell);
                if (Button(14+i*181,620,174,Text(side)+" · "+Text(closed ? "blocked" : "open"),closed))
                    ground.Close(cell,!closed);
            }
            if (Button(738,620,150,Text("wall"),gate.activeSelf))
            {
                ground.Close(Gap,!gate.activeSelf);
                RenderUnits();
            }
            if (Button(896,620,95,speed+"×")) speed = speed == 1 ? 4 : 1;
            if (Button(999,620,256,Text("next"))) Skip();
            Label(new Rect(14,665,718,40),Text("hint"),Cream,15);
            if (mission == CampaignProgress.Mill)
            {
                if (Button(740,665,515,Text("flow",("flow",flow),("min",waves.Plan.MinFlow),
                    ("time",waves.FlowTicks/10),("hold",waves.Plan.HoldTicks/10)),flow>0))
                    flow = flow == 0 ? waves.Plan.MinFlow : 0;
            }
            if (mission == CampaignProgress.Finale)
            {
                if (Button(740,665,215,Text("filled"),filled)) filled = !filled;
                if (Button(963,665,292,Text("fled"),fled)) fled = !fled;
                if (waves.Phase != BossPhase.None)
                {
                    Panel(new Rect(845,112,420,38),Ink);
                    Label(new Rect(850,112,410,38),Text("boss",("phase",Text(waves.Phase)),
                        ("targets",waves.Plan.BossTargets),("time",waves.Plan.BossWarning/10)),Gold,16,true);
                }
            }
        }
    }
}
