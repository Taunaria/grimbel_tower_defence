using System;
using System.IO;
using System.Linq;
using UnityEngine;
using static Grimbel.Map.Words;

namespace Grimbel.Map
{
    // Local presentation only. Never include these values in a simulation snapshot.
    [Serializable]
    internal sealed class WorkshopSettings
    {
        public int master=100, effects=80, music=70, voice=100, ambience=70;
        public bool speech=true, reduced, contrast, captions, symbols=true;
        public bool hints=true, warnings=true, edge, resources=true, progress=true;
        public int speed=100, size=100, hud=100, map, bars, saveMinutes;
        public string language="de", subtitle="de", track="";
        public int width, height, fps=-1, sync, quality;
        public bool full, shadows=true, aa, bloom;
        // Order matches the three build tiles, followed by direct focus and cycling.
        public KeyCode[] bindings={KeyCode.Alpha1,KeyCode.Alpha2,KeyCode.Alpha3,KeyCode.W,KeyCode.Tab};

        internal WorkshopSettings Copy()
        {
            var copy=(WorkshopSettings)MemberwiseClone();
            copy.bindings=(KeyCode[])bindings.Clone();
            return copy;
        }

        internal void ResetCategory(int page,WorkshopSettings defaults)
        {
            var d=defaults;
            switch(page)
            {
                case 0: CopyDisplay(d); fps=d.fps; sync=d.sync; quality=d.quality;
                    shadows=d.shadows; aa=d.aa; bloom=d.bloom; break;
                case 1: master=d.master; effects=d.effects; music=d.music; voice=d.voice; ambience=d.ambience; break;
                case 2: bindings=(KeyCode[])d.bindings.Clone(); break;
                case 3: speed=d.speed; hints=d.hints; edge=d.edge; speech=d.speech;
                    warnings=d.warnings; saveMinutes=d.saveMinutes; break;
                case 4: hud=d.hud; resources=d.resources; progress=d.progress; map=d.map; bars=d.bars; break;
                case 5: contrast=d.contrast; reduced=d.reduced; captions=d.captions; size=d.size; symbols=d.symbols; break;
                case 6: language=d.language; subtitle=d.subtitle; captions=d.captions; track=d.track; break;
            }
        }

        internal void CopyDisplay(WorkshopSettings d) { width=d.width; height=d.height; full=d.full; }
        internal bool SameDisplay(WorkshopSettings d) => width==d.width && height==d.height && full==d.full;
        internal float Gain => master*effects*.0001f;
        internal static WorkshopSettings Defaults() => new()
        {
            width=Screen.width,height=Screen.height,full=Screen.fullScreen,
            quality=QualitySettings.GetQualityLevel(),sync=QualitySettings.vSyncCount,
            fps=Application.targetFrameRate
        };

        internal static readonly KeyCode[] Bindable=Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>()
            .Where(k=>(k>=KeyCode.Alpha0 && k<=KeyCode.Alpha9 && k!=KeyCode.Alpha4 && k!=KeyCode.Alpha5 || k>=KeyCode.A && k<=KeyCode.Z ||
                k>=KeyCode.Keypad0 && k<=KeyCode.Keypad9 || k==KeyCode.Tab || k>=KeyCode.UpArrow && k<=KeyCode.LeftArrow)
                && k is not (KeyCode.Q or KeyCode.E or KeyCode.G or KeyCode.R or KeyCode.N or KeyCode.H or KeyCode.P or KeyCode.O))
            .Distinct().ToArray();

        internal static string KeyName(KeyCode key)
        {
            if (key>=KeyCode.Alpha0 && key<=KeyCode.Alpha9) return (key-KeyCode.Alpha0).ToString();
            if (key>=KeyCode.Keypad0 && key<=KeyCode.Keypad9) return T("settings.num",("n",key-KeyCode.Keypad0));
            if (key==KeyCode.Tab) return T("settings.tab");
            if (key>=KeyCode.UpArrow && key<=KeyCode.LeftArrow) return T("settings."+key);
            return key.ToString().ToUpperInvariant();
        }

        const string Pref="Grimbel.Workshop.v1";
        static string TestPath
        {
            get
            {
#if GRIMBEL_PLAYTEST
                if (Environment.GetCommandLineArgs().Contains("-settingsOnly"))
                    return Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"settings.json");
#endif
                return null;
            }
        }

        internal static WorkshopSettings Load(WorkshopSettings defaults)
        {
            var s=defaults.Copy();
            string path=TestPath;
            try
            {
                string json=path!=null ? (File.Exists(path) ? File.ReadAllText(path) : "") :
                    Isolated ? "" : PlayerPrefs.GetString(Pref);
                if (json.Length>0) JsonUtility.FromJsonOverwrite(json,s);
                if (s.bindings==null || s.bindings.Distinct().Count()!=5 || s.bindings.Length!=5 ||
                    !s.bindings.All(Bindable.Contains)) s.bindings=defaults.Copy().bindings;
                if (path==null)
                {
                    s.language=Current.Language;
                    if (!Isolated)
                    {
                        s.effects=Mathf.Clamp(PlayerPrefs.GetInt("LastGap.Workshop.EffectLevel",s.effects),0,100);
                        s.speech=PlayerPrefs.GetInt("LastGap.Workshop.Speech",s.speech?1:0)!=0;
                        s.reduced=PlayerPrefs.GetInt("LastGap.Workshop.ReduceMotion",s.reduced?1:0)!=0;
                    }
                }
                s.quality=Mathf.Clamp(s.quality,0,QualitySettings.names.Length-1);
                s.track=""; // No voice recordings in version one.
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Debug.LogWarning(e.Message);
                return defaults.Copy();
            }
            return s;
        }

        internal void Save()
        {
            var json=JsonUtility.ToJson(this);
            if (TestPath is string path) { File.WriteAllText(path,json); return; }
            if (Isolated) return;
            PlayerPrefs.SetString(Pref,json);
            PlayerPrefs.SetString("Grimbel.TextLanguage",language);
            PlayerPrefs.SetInt("LastGap.Workshop.EffectLevel",effects);
            PlayerPrefs.SetInt("LastGap.Workshop.Speech",speech?1:0);
            PlayerPrefs.SetInt("LastGap.Workshop.ReduceMotion",reduced?1:0);
            PlayerPrefs.Save();
        }
    }
}
