#if GTD_SQUARE_PERF
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace Grimbel.Map
{
    // Development player only. It samples the same mission with and without the foundation.
    public sealed class SquarePerformance : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => new GameObject("SquarePerformance").AddComponent<SquarePerformance>();

        IEnumerator Start()
        {
            Application.runInBackground=true;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=120;
            var camera=Camera.main;
            var land=camera.GetComponent<GapView>();
            land.Open();
            land.StartMission();
            var view=land.Mission;
            var foundation=GameObject.Find("Kesselsteine");
            if (!foundation) { Debug.LogError("SquarePerformance foundation missing"); Application.Quit(1); yield break; }
            using var draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
            using var triangles=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count");
            foreach (int height in new[] { 720,1080 })
            {
                Screen.SetResolution(height*16/9,height,false);
                for (int i=0;i<120;i++) yield return null;
                foreach (bool visible in new[] { false,true })
                {
                    MissionModels.DisableFoundationForProfile=!visible;
                    foundation.SetActive(visible);
                    for (int i=0;i<120;i++) { FrameTimingManager.CaptureFrameTimings(); yield return null; }
                    var gpu=new List<double>();
                    var cpu=new List<double>();
                    var callCounts=new List<long>();
                    var triangleCounts=new List<long>();
                    var timing=new FrameTiming[1];
                    for (int i=0;i<300;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return null;
                        if (FrameTimingManager.GetLatestTimings(1,timing)>0)
                        {
                            if (timing[0].gpuFrameTime>0) gpu.Add(timing[0].gpuFrameTime);
                            if (timing[0].cpuFrameTime>0) cpu.Add(timing[0].cpuFrameTime);
                        }
                        if (draws.Valid) callCounts.Add(draws.LastValue);
                        if (triangles.Valid) triangleCounts.Add(triangles.LastValue);
                    }
                    string Summary(List<double> values)
                    {
                        if (values.Count==0) return "unavailable";
                        values.Sort();
                        return $"n={values.Count},median={values[values.Count/2]:F3},p95={values[(int)((values.Count-1)*.95)]:F3}";
                    }
                    long Median(List<long> values)
                    {
                        if (values.Count==0) return -1;
                        values.Sort();
                        return values[values.Count/2];
                    }
                    Debug.Log($"SquarePerformance requested={height*16/9}x{height} actual={Screen.width}x{Screen.height} foundation={visible} tick={view.Game.Step} cpu_ms={Summary(cpu)} gpu_ms={Summary(gpu)} draw_median={Median(callCounts)} triangles_median={Median(triangleCounts)}");
                }
            }
            Debug.Log("SquarePerformance finished");
            Application.Quit();
        }
    }
}
#endif
