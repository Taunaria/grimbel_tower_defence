using static Grimbel.Map.Words;
using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Motion = Grimbel.Map.GrimbelActor.Action;

namespace Grimbel.Map
{
    // Isolated from the playable map. Coordinates are in Unity metres.
    public sealed class KitView : IDisposable
    {
        private readonly GameObject stage = new("Grimbel");
        private readonly GrimbelActor worker, walker, climber;
        public GameObject Upgrade { get; }
        public bool Digging { get; set; }
        public int Mode { get; set; }
        public int Focus { get; set; }
        public float Angle { get; set; }
        private static string[] Labels => new[] { T("kitView.work"), T("kitView.idle"), T("kitView.walk"), T("kitView.run"), T("kitView.hit"), T("kitView.fall"), T("kitView.climb") };

        public KitView()
        {
            try
            {
                stage.transform.position=new Vector3(100,0,100);
                Object.Instantiate(Resources.Load<GameObject>("Showcase"),stage.transform,false);
                var tower=Place("Watchtower",-2.34f,1.58f,162);
                Upgrade=Place("Ballista",0,0,0);
                Upgrade.transform.SetParent(tower.transform.Find("Upgrade"),false);
                Upgrade.transform.localScale=Vector3.one;
                Place("Workshop",2.16f,1.64f,194);
                Place("Tree",.03f,3.01f,0);
                Place("Wall",-.13f,1.27f,0);
                Place("Boulder",3.41f,-.27f,23);
                Place("Scaffold",-3.14f,-.57f,165);
                Place("Logs",-2.18f,-1.62f,27);
                Place("Barrow",2.61f,-1.66f,-38);
                Place("Stake",-1.56f,-2.61f,180);
                Place("Cauldron",.08f,-.07f,0);
                worker=Place("Worker",0,-2.63f,-58).GetComponent<GrimbelActor>();
                walker=Place("Walker",-1.19f,-1.1f,-109).GetComponent<GrimbelActor>();
                climber=Place("Climber",1.33f,-1.1f,-66).GetComponent<GrimbelActor>();
                Sample(0);
            }
            catch { Dispose(); throw; }
        }

        private GameObject Place(string name,float x,float z,float yaw)
        {
            var model=Object.Instantiate(Resources.Load<GameObject>("Grimbel/"+name),stage.transform,false);
            model.name=name;
            model.transform.localPosition=new Vector3(x,0,z);
            model.transform.localRotation=Quaternion.Euler(0,yaw,0);
            return model;
        }

        public void Sample(float progress)
        {
            var job=Digging ? Motion.Dig : Motion.Hammer;
            var step=Mode switch { 1=>Motion.Idle, 2=>Motion.Walk, 3=>Motion.Run, _=>job };
            var enemy=Mode switch { 1=>Motion.Idle, 4=>Motion.Hurt, 5=>Motion.Fall, _=>Motion.Walk };
            worker.Sample(step,progress);
            walker.Sample(enemy,progress);
            climber.Sample(Mode==6 ? Motion.Climb : enemy,progress);
            climber.transform.localPosition=Mode==6
                ? new Vector3(.35f,.48f*progress,.68f) : new Vector3(1.33f,0,-1.1f);
            climber.transform.localRotation=Quaternion.Euler(0,Mode==6 ? 90 : -66,0);
        }

        private int lastFocus = -1;
        private bool climbing;

        public void Frame(Camera camera)
        {
            if (lastFocus != Focus || climbing != (Mode==6))
            {
                lastFocus=Focus;
                climbing=Mode==6;
                foreach (Transform child in stage.transform)
                {
                    bool show = child.name.StartsWith("Showcase",StringComparison.Ordinal) || Focus switch
                    {
                        1 => child == worker.transform,
                        2 => child == climber.transform || (climbing ? child.name=="Wall" : child==walker.transform),
                        3 => child.name=="Watchtower",
                        _ => true
                    };
                    child.gameObject.SetActive(show);
                }
            }
            Vector3 center=new(0,1.04f,0);
            float pitch=27, half=4.07f, width=5.1f;
            if (Focus==1)
            {
                center=new Vector3(0,.47f,-2.63f);
                pitch=15; half=.71f; width=1.03f;
            }
            else if (Focus==2)
            {
                center=Mode==6 ? new Vector3(.35f,.6f,.68f) : new Vector3(.07f,.47f,-1.1f);
                pitch=14; half=1.12f; width=2.04f;
            }
            else if (Focus==3)
            {
                center=new Vector3(-2.34f,2.02f,1.58f);
                half=2.7f; width=1.98f;
            }
            camera.orthographicSize=Mathf.Max(half,width/camera.aspect);
            camera.transform.rotation=Quaternion.Euler(pitch,Angle,0);
            camera.transform.position=stage.transform.position+center-camera.transform.forward*24;
        }

        public void Update(Camera camera)
        {
            if (Input.GetKeyDown(KeyCode.T)) { Digging=!Digging; Mode=0; }
            if (Input.GetKeyDown(KeyCode.Space)) Upgrade.SetActive(!Upgrade.activeSelf);
            if (Input.GetKeyDown(KeyCode.Tab)) { Focus=(Focus+1)%4; Angle=0; }
            if (Input.GetKeyDown(KeyCode.RightArrow)) Mode=(Mode+1)%Labels.Length;
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Mode=(Mode+Labels.Length-1)%Labels.Length;
            Angle += (Input.GetKey(KeyCode.E) ? 1 : Input.GetKey(KeyCode.Q) ? -1 : 0)*Time.deltaTime*65;
            Sample(Mathf.Repeat(Time.time*(Mode==3 ? 1.65f : .82f),1));
            Frame(camera);
        }

        public void Draw()
        {
            string label=Mode==0 ? (Digging ? T("kitView.dig") : T("kitView.hammer")) : Labels[Mode];
            GUI.Box(new Rect(12,10,Screen.width-24,30),
                T("kitView.grimbel.arrow.keys.t.tool", ("action", label)));
            GUI.Box(new Rect(12,Screen.height-40,Screen.width-24,30),
                T("kitView.tab.details.q.e.rotate"));
        }

        public void Dispose()
        {
            stage.SetActive(false);
            if (Application.isPlaying) Object.Destroy(stage);
            else Object.DestroyImmediate(stage);
        }
    }
}
