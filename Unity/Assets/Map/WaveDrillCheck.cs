#if GRIMBEL_PLAYTEST
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using UnityEngine;

namespace Grimbel.Map
{
    public sealed partial class WaveDrill
    {
        static void RequireWave(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Wave drill: " + detail);
        }

        IEnumerator CheckWaves()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += (_, _, type) =>
            {
                if (type is LogType.Exception or LogType.Error or LogType.Assert) Application.Quit(1);
            };
            var rendered = new WaitForEndOfFrame();
            yield return rendered;
            long parkedStep = owner.Mission.Game.Step;
            string language = Words.Current.Language;
            for (int l = 0; l < 3; l++)
            for (int p = 1; p <= 2; p++)
            {
                players = p;
                workers = 2 * p;
                level = (WaveLevel)l;
                Words.PreviewLanguage(p == 1 ? "de" : "en");
                Restart(CampaignProgress.Blubbern);
                ground.Close(LastGap.Entrance,true);
                Skip();
                for (int i=1;i<99;i++) Advance();
                RequireWave(waves.Queue(0).Blocked == 99 && waves.Units.Count == 0,"side switch");
                waves.Paused = true;
                Advance();
                RequireWave(waves.Queue(0).Blocked == 99,"pause");
                waves = CampaignWaves.Restore(JsonUtility.FromJson<WaveSave>(JsonUtility.ToJson(waves.Capture())),ground);
                waves.Paused = false;
                Advance();
                RequireWave(waves.Repelled==1 && waves.Wave==2 && waves.Units.Count==0,"wait limit");
                for (int m=0;m<3;m++)
                {
                    Restart(CampaignProgress.MissionAt(m));
                    int target = m == 0 ? 6 : m == 1 ? 3 : 10;
                    while (waves.Wave < target)
                    {
                        Skip();
                        for (int i=0; i<1000 && waves.State == MissionPhase.Attack; i++)
                        {
                            foreach (var u in waves.Units.ToArray()) waves.Hit(u.Id,30);
                            Advance();
                        }
                        RequireWave(!waves.Finished && waves.State==MissionPhase.Recovery,"wave progression");
                    }
                    Skip();
                    for (int tick=0;tick<36;tick++) Advance();
                    RenderUnits();
                    yield return rendered;
                    RequireWave(actors.Count >= 2 && actors.Values.All(a =>
                        a.GetComponentsInChildren<Renderer>().Any(r => r.isVisible)), "actors off screen");
                    if (m == 2) RequireWave(waves.Phase == BossPhase.Charge,"boss phase");
                    if (l==1 && (p==1 || m==0))
                    {
                        var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                        picture.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);
                        RequireWave(picture.GetPixels32().Distinct().Take(500).Count()==500,"empty picture");
                        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),
                            $"Waves-{m+1}-{p}.jpg"), picture.EncodeToJPG(90));
                        Destroy(picture);
                    }
                    if (m == 1)
                    {
                        flow = waves.Plan.MinFlow;
                        for (int i=0;i<waves.Plan.HoldTicks;i++) Advance();
                        RequireWave(waves.State==MissionPhase.Victory,"mill");
                    }
                }
                Debug.Log($"Waves passed {level} players={p} workers={workers}");
            }
            Words.PreviewLanguage(language);
            RequireWave(owner.Mission.Game.Step==parkedStep,"tutorial advanced");
            Debug.Log("WaveDrillCheck passed");
            Application.Quit(0);
        }
    }
}
#endif
