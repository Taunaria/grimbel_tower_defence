using System;
using System.Globalization;
using UnityEngine;

namespace Grimbel.Map
{
    internal static partial class Words
    {
        const string Preference="Grimbel.TextLanguage";
        static string system;
        static bool isolated;
#if GRIMBEL_PLAYTEST
        static bool checkLanguagePersistence;
#endif
        static string LanguagePreference
        {
            get
            {
#if GRIMBEL_PLAYTEST
                if (checkLanguagePersistence) return Preference+".Playtest";
#endif
                return Preference;
            }
        }
        internal static bool Isolated => isolated;
        internal static void PreviewLanguage(string code) => Current.Select(code,system);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load() => current=LoadCatalog();

        static LanguageCatalog LoadCatalog()
        {
            var catalog=new LanguageCatalog(Resources.Load<TextAsset>("Language/de").text,
                Resources.Load<TextAsset>("Language/en").text,Debug.LogWarning);
            system=CultureInfo.CurrentCulture.Name;
            if (system.Length==0)
                system=Application.systemLanguage==SystemLanguage.English ? "en" : "de";
#if GRIMBEL_PLAYTEST
            var args=Environment.GetCommandLineArgs();
            isolated=Array.Exists(args,s=>s.StartsWith("-check",StringComparison.Ordinal));
            checkLanguagePersistence=isolated && Array.IndexOf(args,"-miefburgLanguagePersistence")>=0;
#endif
            string saved=PlayerPrefs.GetString(LanguagePreference);
#if GRIMBEL_PLAYTEST
            if (isolated && !checkLanguagePersistence)
                saved=Array.IndexOf(args,"-english")>=0 ? "en" : "de";
#endif
            catalog.Select(saved,system);
            return catalog;
        }

#if GTD_G7 || GTD_V5
        internal static string BrushName(Brush tool) => T(tool switch
        {
            Brush.Graben => "brush.trench",
            Brush.Erdwall => "brush.earthbank",
            Brush.Rampe => "brush.ramp",
            Brush.Planieren => "brush.level",
            Brush.Glätten => "brush.smooth",
            Brush.Tausch => "brush.swap",
            Brush.Bauplatz => "brush.site",
            Brush.Abtragen => "brush.lower",
            Brush.Aufschütten => "brush.raise",
            Brush.Füllung => "brush.fill",
            Brush.Stützmauer => "brush.retainingwall",
            _ => "missionEarth.unknown.tool"
        });
#endif

        // Keep the original argument values when an error remains on screen across a switch.
        internal static System.IO.InvalidDataException Problem(string key,params (string name,object value)[] args)
        {
            var error=new System.IO.InvalidDataException(T(key,args));
            error.Data[typeof(Words)]=(Func<string>)(()=>T(key,args));
            return error;
        }

        internal static Func<string> Reason(System.IO.InvalidDataException error) =>
            error.Data[typeof(Words)] as Func<string> ?? (()=>T("terrain.invalid"));

        internal static void Switch()
        {
            string next=Current.Language=="de" ? "en" : "de";
            Current.Select(next,system);
#if GRIMBEL_PLAYTEST
            if (isolated && !checkLanguagePersistence) return;
#endif
            PlayerPrefs.SetString(LanguagePreference,next);
            PlayerPrefs.Save();
        }
    }
}
