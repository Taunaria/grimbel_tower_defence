using UnityEngine;
using Grimbel.Map;
using Grimbel.Simulation;
using static UnityEngine.Mathf;

namespace ShoreProbe
{
    public sealed class ShorePlayback : MonoBehaviour
    {
        public Camera Eye { get; private set; }
        public Courier[] Actors { get; private set; }
        public bool Paused, Ice, Close;
        public bool DefaultZoom;
        public bool Effects=true;
        public bool Reduced { get; set; }
        readonly GestureDirector<Courier> gestures=new();
        public Courier Shaking => gestures.Owner;
#if UNITY_EDITOR
        public void SelectForCheck(System.Func<bool> select) =>
            gestures.Select=select==null ? null : _=>select();
        public float ReverseAt { get; set; }=float.PositiveInfinity;
#endif
        public float Seconds { get; private set; }
        ShoreStage stage;
        const float Travel=10, Turn=.8f;

        void Start() => Open();

        public void Open()
        {
            Eye=gameObject.AddComponent<Camera>();
            Eye.orthographic=true;
            Eye.clearFlags=CameraClearFlags.SolidColor;
            var sun=new GameObject("Sonne").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.shadows=LightShadows.Soft;
            sun.intensity=1.36f;
            sun.transform.rotation=Quaternion.Euler(53,-37,0);
            stage=new ShoreStage(new GameObject("Uferprobe · Testfiguren").transform);
            Actors=new[]{new Courier(stage,0,false),new Courier(stage,1,false),new Courier(stage,2,true)};
            Reduced=PlayerPrefs.GetInt("LastGap.Workshop.ReduceMotion",0)!=0;
            Restart();
        }

        public void Restart()
        {
            Seconds=0;
            gestures.Reset();
            Pose(true);
        }

        public void Advance(float dt)
        {
            if (Paused) return;
            // Keep pad/plane crossings observable even on slow frames.
            while (dt>0)
            {
                float slice=Min(dt,1f/60);
                Seconds+=slice;
                Pose(false);
                dt-=slice;
            }
        }

        void Pose(bool reset)
        {
            stage.Surface(Seconds,Ice);
            long step=FloorToInt(Seconds*SimulationTime.StepsPerSecond);
            gestures.Tick(step,reset || Ice || Reduced);
            for (int i=0;i<Actors.Length;i++)
            {
                float t=Max(0,Seconds-(i==1 ? .62f : 0));
#if UNITY_EDITOR
                // Mirror the first route at the same position, without changing speed.
                if (i==0 && t>=ReverseAt) t+=2*(Travel-ReverseAt)+Turn;
#endif
                int leg=FloorToInt(t/(Travel+Turn));
                t-=leg*(Travel+Turn);
                float forward=leg%2==0 ? 1 : -1;
                float distance=Min(Travel,t)*1.8f;
                float yaw=(leg%2)*180+SmoothStep(0,180,(t-Travel)/Turn);
                Actors[i].Pose(forward*(distance-9),yaw,i==2 ? 4 : -2+2*i,
                    distance,Seconds,Ice,Effects,reset,gestures,step,Reduced);
            }
            Frame();
        }

        public void Frame()
        {
            // MissionHud.FrameCamera, initial zoom for #960, closest regular for #948.
            const float angle=-12;
            float sin=Abs(Sin(angle*Deg2Rad)),cos=Abs(Cos(angle*Deg2Rad));
            float ui=Min(Eye.pixelWidth/1220f,Eye.pixelHeight/720f)/Eye.pixelHeight;
            float size=(DefaultZoom ? 1 : .65f)*.515f*Max((22*cos+16*sin+1)/Eye.aspect,
                ((22*sin+16*cos)*.74f+3)/(1-232*ui));
            Eye.orthographicSize=Close ? 1.32f : size;
            var cameraTransform=Eye.transform;
            cameraTransform.rotation=Quaternion.Euler(Close ? 24 : 47,Close ? -16 : angle,0);
            var focus=Close ? new Vector3(Actors[0].Hip.x,.39f,-2) : new Vector3(0,.35f,.7f);
            cameraTransform.position=focus-cameraTransform.forward*40;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space)) Paused=!Paused;
            if (Input.GetKeyDown(KeyCode.C)) Close=!Close;
            if (Input.GetKeyDown(KeyCode.I)) { Ice=!Ice; Pose(true); }
            if (Input.GetKeyDown(KeyCode.F)) { Effects=!Effects; Pose(true); }
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (Paused) Frame();
            else Advance(Time.deltaTime);
        }

        void OnGUI()
        {
            GUI.Box(new Rect(12,12,565,56),"Uferläufer  ·  Testfigur  |  feste Wege ohne KI  |  Brief durchs Wasser, Karren über Brücke");
            GUI.Label(new Rect(24,40,550,24),
                $"Leertaste {(Paused ? "Weiter" : "Pause")}    R Neustart    C Nähe    I {(Ice ? "Wasser" : "Eis")}    F Effekte {(Effects ? "aus" : "an")}");
        }

        void OnDestroy() => stage?.Dispose();
    }
}
