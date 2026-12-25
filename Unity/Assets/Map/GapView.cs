using static Grimbel.Map.Words;
using System;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Map
{
    [RequireComponent(typeof(Camera))]
    public sealed class GapView : MonoBehaviour
    {
        [SerializeField] private Shader highland;
        public LastGap Map { get; private set; }
        private Camera eye;
        private MeshFilter land, scenery, waterLayer;
        private readonly WaterSurface waterSurface = new();
        private MeshCollider surface;
        private Material terrain, paint;
        private Texture2D cells;
        private Earthwork tool;
        private float angle = -23;
        private bool grid;
        public PilotView Pilot { get; private set; }
        private KitView kit;
        private LastGap previousMap;
        private float previousAngle;
        private int hover = -1;
        private string notice = "";
        private string SavePath => Path.Combine(Application.persistentDataPath, Id + ".map");

        public MissionView Mission { get; private set; }

#if GTD_G7
        internal GroundSurface OpenGround() => new(this,terrain);
#endif
#if GTD_V5
        internal bool GroundRequested;
        internal GroundView Ground { get; private set; }

#endif
#if GTD_V5 || GTD_G7
        readonly ushort[] waterIndices = new ushort[6];
        internal Mesh WaterMesh => waterLayer.sharedMesh;

        internal void Present(LastGap map)
        {
            // A single breach can fill or drain a distant branch. Compare the
            // confirmed masks, including on rollback, without remeshing trees.
            bool changed=false;
            for (int i=0; i<Count; i++)
            {
                bool wet=map.HasPondWater(i), wasWet=Map.HasPondWater(i);
                if (map.Water == null && wet!=wasWet)
                {
                    for (int k=0; k<6; k++) waterIndices[k]=(ushort)(6*i+(wet ? k : 0));
                    scenery.sharedMesh.SetIndexBufferData(waterIndices,0,6*i,6);
                }
                if (wet==wasWet && map.IsTrench(i)==Map.IsTrench(i)) continue;
                SetCell(map,i);
                changed=true;
            }
            if (map.Water != null) waterSurface.Update(WaterMesh,map.Water);
            Map=map;
            land.gameObject.SetActive(false);
            if (changed) cells.Apply(false);
        }

#endif
#if GTD_V5
        internal void StartGround()
        {
            var cells=GroundVolume.Read(Path.Combine(Application.streamingAssetsPath,"L5"));
            Mission?.Dispose();
            Mission=null;
            Ground?.Dispose();
            terrain.SetFloat("_Pilot",1);
            paint.SetFloat("_Pilot",1);
            var prior=scenery.sharedMesh;
            Map=new LastGap();
            scenery.sharedMesh=new GapSurface(Map,false).Landscape(true,true);
            UpdateOverlay();
            Release(prior);
            Ground=new GroundView(this,eye,terrain,cells);
        }
#endif

        private void Start()
        {
            Open();
            if (!GetComponent<AudioListener>()) gameObject.AddComponent<AudioListener>();
            StartMission();
            if (Environment.GetCommandLineArgs().Contains("-campaignWaves")
#if GRIMBEL_PLAYTEST
                || Environment.GetCommandLineArgs().Contains("-checkWaves")
#endif
                )
            {
                Mission.Hud.OpenWaves(CampaignProgress.Blubbern);
                return;
            }
            if (!comparison && Mission.CanUseSolo && (!Isolated || Environment.GetCommandLineArgs().Any(arg=>arg is "-miefburgOnly" or "-modesOnly" or "-campaignOnly")))
                Mission.OpenMainMenu();
        }

        // Isolated rehearsal. Never replace the player's map or advance its clock.
        internal GapView TrainingBoard()
        {
            var board = gameObject.AddComponent<GapView>();
            board.enabled = false;
            board.highland = highland;
            board.Open();
            return board;
        }

        public void StartMission()
        {
            Mission?.Dispose();
#if GTD_V5
            Ground?.Dispose();
            Ground=null;
            land.gameObject.SetActive(true);
#endif
            Mission = new MissionView(this, eye);
            Mission.Restart();
        }

        internal void ShowVillage(float seconds, Crossing phase, bool warning)
        {
            paint.SetFloat("_VillageTime",seconds);
            paint.SetFloat("_Frozen",phase == Crossing.Ice ? (warning ? 2 : 1) : 0);
        }

        public void Aim(int cell) => Highlight(cell);

        public void Open()
        {
            eye = GetComponent<Camera>();
            eye.orthographic = true;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = new Color32(0,27,32,255);
            terrain = new Material(highland);
            terrain.SetFloat("_PondLevel",PondLevelCm*.01f);
            if (Environment.GetCommandLineArgs().Contains("-terrainLite"))
            {
                terrain.EnableKeyword("GTD_TERRAIN_LITE");
                Debug.Log("Highland: terrain lite");
            }
            paint = new Material(highland);
            if (Environment.GetCommandLineArgs().Contains("-waterLite"))
            {
                paint.EnableKeyword("GTD_WATER_LITE");
                Debug.Log("Highland: water lite");
            }
            paint.SetFloat("_Scenery", 1);
            cells = new Texture2D(Width, Depth, TextureFormat.RGBA32, false, true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            terrain.SetTexture("_Cells", cells);
            paint.SetTexture("_Cells", cells);
            land = MakeLayer("Hochland", terrain);
            scenery = MakeLayer("Fichten und Tümpel", paint);
            surface = land.gameObject.AddComponent<MeshCollider>();
            SetAngle(angle);
            Display(new LastGap());
        }

        private static MeshFilter MakeLayer(string title, Material material)
        {
            var layer = new GameObject(title);
            layer.AddComponent<MeshRenderer>().sharedMaterial = material;
            return layer.AddComponent<MeshFilter>();
        }

        // The orthographic size also changes on rotation and with the HUD layout.
        // Use the player's zoom factor so turning never switches the detail layer.
        internal void SetTerrainZoom(float zoom) => terrain.SetFloat("_TerrainZoom", zoom);

        public void SetAngle(float degrees)
        {
            SetTerrainZoom(1);
            angle = degrees;
            float sin = Mathf.Abs(Mathf.Sin(angle*Mathf.Deg2Rad));
            float cos = Mathf.Abs(Mathf.Cos(angle*Mathf.Deg2Rad));
            // Look down more steeply than the initial hill's steepest climb so
            // the crest cannot hide the selected slope when orbiting.
            const float pitch = 62;
            eye.orthographicSize = Mathf.Max((Width*cos+Depth*sin+2)/eye.aspect,
                (Width*sin+Depth*cos)*Mathf.Sin(pitch*Mathf.Deg2Rad)+3)*.57f;
            transform.rotation = Quaternion.Euler(pitch, angle, 0);
            transform.position = new Vector3(Width/2,1.8f,Depth/2) - transform.forward * 36;
        }

        internal Understory CreateUnderstory() => new(paint);

        public void Display(LastGap map,bool newWorld=false)
        {
            land.gameObject.SetActive(true);
            var field = new GapSurface(map, Pilot == null && Mission == null);
            var mesh = field.Build();
            bool dynamicGround=false;
#if GTD_G7
            dynamicGround=Mission?.Earth!=null;
#endif
            var plants = field.Landscape(Mission != null, dynamicGround, Mission?.Coop is { ThawStep: > 0 });
            if (dynamicGround && map.Water != null)
            {
                if (!waterLayer)
                {
                    waterLayer = MakeLayer("Wasserstand",paint);
                    waterLayer.sharedMesh = new Mesh { name="See und Gräben" };
                    waterLayer.sharedMesh.MarkDynamic();
                }
                waterSurface.Update(waterLayer.sharedMesh,map.Water);
            }
            if (waterLayer) waterLayer.gameObject.SetActive(dynamicGround && map.Water != null);
            var previous=Map;
            var old = land.sharedMesh;
            var oldPlants = scenery.sharedMesh;
            land.sharedMesh = surface.sharedMesh = mesh;
            scenery.sharedMesh = plants;
            Map = map;
            float lighting = Pilot == null && Mission == null ? 0 : 1;
            terrain.SetFloat("_Pilot", lighting);
            paint.SetFloat("_Pilot", lighting);
            Physics.SyncTransforms();
            Release(old);
            Release(oldPlants);
#if GTD_G7
            if (Mission?.Earth==null)
#endif
                Mission?.Plants.Classic(map,newWorld ? null : previous,surface);
            UpdateOverlay();
        }

        internal SummerLook CreateLook() => new(eye,land,terrain,scenery,paint);

        public void ShowGrid(bool value)
        {
            grid = value;
            terrain.SetFloat("_Grid", value ? 1 : 0);
            paint.SetFloat("_Grid", value ? 1 : 0);
        }

        public int Pick(Ray ray)
        {
#if GTD_G7
            if (Mission?.Earth?.Surface is { } ground) return ground.Pick(ray);
#endif
            if (!surface.Raycast(ray, out var hit, 100)) return -1;
            return Cell(Mathf.FloorToInt(hit.point.x), Mathf.FloorToInt(hit.point.z));
        }

        void SetCell(LastGap map,int i)
        {
            var job = map.Planned(i);
            float ground = i==Gap && Mission?.Coop is { ThawStep: > 0 } ? .5f :
                Pond(i) ? .25f : map.HasPondWater(i) ? .75f : map.IsTrench(i) ? 1 : 0;
            cells.SetPixel(i % Width, i / Width, new Color(Road(i) ? 1 : 0,
                ground, Wall(i) ? 1 : Site(i) != Plot.None ? .5f : 0,
                job.HasValue ? (1+(int)job.Value)*.25f : 0));
        }

        public void UpdateOverlay()
        {
            for (int i = 0; i < Count; i++) SetCell(Map,i);
            cells.Apply(false);
            Highlight(-1);
        }

        private void Highlight(int i)
        {
            hover = i;
            terrain.SetVector("_Hover", new Vector4(i % Width, i / Width, 0, 0));
            paint.SetVector("_Hover", new Vector4(i % Width, i / Width, 0, 0));
        }

        public void FinishSection()
        {
            if (Map.Complete(Map.Next)) Display(Map);
        }

        public void TogglePilot()
        {
            if (Pilot == null)
            {
                previousMap = Map;
                previousAngle = angle;
                Pilot = new PilotView();
                Display(new LastGap());
                Pilot.FitTower(surface);
                angle = 37;
                Pilot.Frame(eye, angle);
            }
            else
            {
                Pilot.Dispose();
                Pilot = null;
                Display(previousMap);
                previousMap = null;
                SetAngle(previousAngle);
            }
        }

        readonly bool comparison=Environment.GetCommandLineArgs().Contains("-compareLastGap") &&
            !Environment.GetCommandLineArgs().Any(a=>a=="-coopHost" || a=="-coopGuest");

        private void Update()
        {
#if GTD_V5
            if (GroundRequested && (Ground!=null || Mission!=null))
            {
                GroundRequested=false;
                if(Ground!=null) StartMission();
                else StartGround();
                return;
            }
            if (Ground!=null) { Ground.Update(); return; }
#endif
            if (comparison && Mission?.Hud.Modal!=true && Input.GetKeyDown(KeyCode.F2) && Pilot == null && kit == null)
            {
                if (Mission == null) StartMission();
                else
                {
                    Mission.Dispose();
                    Mission = null;
                    Display(new LastGap());
                    ShowGrid(false);
                }
                return;
            }
            if (Mission != null)
            {
                Mission.Update();
                return;
            }
            if (Pilot == null && Input.GetKeyDown(KeyCode.M))
            {
                if (kit == null) kit = new KitView();
                else { kit.Dispose(); kit = null; SetAngle(angle); }
            }
            if (kit != null) { kit.Update(eye); return; }
            if (Input.GetKeyDown(KeyCode.P)) TogglePilot();
            angle += (Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0)
                * Time.deltaTime * 75;
            if (Pilot != null)
            {
                Pilot.Frame(eye, angle);
                Pilot.Sample(Time.time);
                if (Input.GetKeyDown(KeyCode.Space)) Pilot.ToggleGap();
                return;
            }
            SetAngle(angle);
            var cursor = Input.mousePosition;
            Highlight(cursor.y > 68 && cursor.y < Screen.height-50 ? Pick(eye.ScreenPointToRay(cursor)) : -1);
            if (Input.GetMouseButton(0) && hover >= 0 && !Map.Planned(hover).HasValue)
            {
                if (Map.Plan(hover,tool))
                {
                    notice = "";
                    UpdateOverlay();
                }
                else notice = T("gapView.blocked.by.site.route.or");
            }
            if (Input.GetKeyDown(KeyCode.G)) ShowGrid(!grid);
            if (Input.GetKeyDown(KeyCode.Return)) FinishSection();
        }

        private void FileAction(bool save)
        {
            try
            {
                if (save)
                {
                    File.WriteAllBytes(SavePath + ".tmp", Map.Save());
                    if (File.Exists(SavePath)) File.Replace(SavePath + ".tmp", SavePath, null);
                    else File.Move(SavePath + ".tmp", SavePath);
                }
                else Display(LastGap.Load(File.ReadAllBytes(SavePath)));
                notice = save ? T("gapView.saved") : T("gapView.loaded");
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException ||
                                       ex is UnauthorizedAccessException || ex is FormatException)
            {
                notice = T("gapView.file.error");
            }
        }

        private void OnGUI()
        {
#if GTD_V5
            if (Ground!=null) return;
#endif
            if (Map == null || Mission != null) return;
            if (kit != null) { kit.Draw(); return; }
            if (Pilot != null)
            {
                GUI.Box(new Rect(12,10,520,28), T("gapView.model.comparison.q.e.rotate"));
                return;
            }
            foreach (int i in Sites)
            {
                Vector3 p = eye.WorldToScreenPoint(new Vector3(i%Width+.5f, 1.5f, i/Width+.5f));
                GUI.Box(new Rect(p.x-40,Screen.height-p.y-35,80,22),
                    Site(i) == Plot.Tower ? T("gapView.tower") : Site(i) == Plot.Workshop ? T("gapView.workshop") : T("gapView.cauldron"));
            }
            GUILayout.BeginArea(new Rect(12,10,Screen.width-24,36));
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("gapView.b.the.last.gap.b"));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(T("gapView.model.comparison.p"))) TogglePilot();
            if (GUILayout.Button(grid ? T("gapView.grid.off.g") : T("gapView.grid.on.g"))) ShowGrid(!grid);
            if (GUILayout.Button(T("gapView.save"))) FileAction(true);
            if (GUILayout.Button(T("gapView.load"))) FileAction(false);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            GUILayout.BeginArea(new Rect(12,Screen.height-61,Screen.width-24,60));
            string info = hover < 0 ? "" : T("gapView.tile.height.m", ("x", hover%Width), ("y", hover/Width), ("height", Map.Height(hover)*.25f));
            GUILayout.Label(T("gapView.planned.revision", ("planned", Map.Remaining), ("revision", Map.Revision), ("info", info), ("notice", notice)));
            GUILayout.BeginHorizontal();
            tool = (Earthwork)GUILayout.Toolbar((int)tool, Tools);
            GUI.enabled = Map.Remaining > 0;
            if (GUILayout.Button(T("gapView.finish.section.enter"))) FinishSection();
            if (GUILayout.Button(T("gapView.discard.plan"))) { Map.Cancel(); UpdateOverlay(); }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private static string[] Tools => new[] { T("gapView.lower"), T("gapView.raise"), T("gapView.trench") };
        private static readonly int[] Sites = Enumerable.Range(0,Count).Where(i => Site(i) != Plot.None).ToArray();

        internal static void Release(UnityEngine.Object item)
        {
            if (!item) return;
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        private void OnDestroy()
        {
#if GTD_V5
            Ground?.Dispose();
#endif
            Mission?.Dispose();
            kit?.Dispose();
            Pilot?.Dispose();
            foreach (var layer in new[] { land, scenery, waterLayer })
            {
                if (!layer) continue;
                Release(layer.sharedMesh);
                Release(layer.gameObject);
            }
            Release(terrain);
            Release(paint);
            Release(cells);
        }
    }
}
