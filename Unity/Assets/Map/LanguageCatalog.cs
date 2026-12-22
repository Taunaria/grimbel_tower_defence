using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Grimbel.Map
{
    // One instance per client. No dependency on Unity, process culture or simulation state.
    internal sealed class LanguageCatalog
    {
        static readonly Regex Token = new Regex(@"{([a-zA-Z][a-zA-Z0-9]*)(?::([^{}]+))?}");
        static readonly Regex Key = new Regex(@"^[a-z][a-zA-Z0-9.]+$");
        readonly Dictionary<string,string[]> german, english;
        readonly HashSet<string> reported = new HashSet<string>();
        readonly Action<string> warn;
        public CultureInfo Culture { get; private set; }
        public string Language => Culture.TwoLetterISOLanguageName;
        public bool Expanded { get; set; }
        public string Glyphs() => new string(german.Values.Concat(english.Values)
            .SelectMany(forms=>forms).SelectMany(text=>Token.Replace(text,"")).Distinct().ToArray());
        public bool Contains(string key) => german.ContainsKey(key);

        public LanguageCatalog(string de,string en,Action<string> warning=null,bool strict=false)
        {
            warn=warning;
            german=Read(de,"de");
            english=Read(en,"en");
            foreach (var key in german.Keys.Union(english.Keys))
            {
                if (!german.TryGetValue(key,out var source) || !english.TryGetValue(key,out var target))
                {
                    if (strict) throw new InvalidDataException("Missing translation: "+key);
                    continue;
                }
                if (source.Length!=target.Length || Signature(source[0])!=Signature(target[0]))
                    throw new InvalidDataException("Incompatible translation: "+key);
            }
            Select(null,null);
        }

        static string Signature(string text) => string.Join("/",Token.Matches(text).Cast<Match>()
            .Select(m=>m.Value).Distinct().OrderBy(s=>s,StringComparer.Ordinal));

        // TSV: stable key, translator context, default (other), optional singular (one).
        static Dictionary<string,string[]> Read(string data,string language)
        {
            var entries=new Dictionary<string,string[]>(StringComparer.Ordinal);
            using var reader=new StringReader(data);
            string row;
            int number=0;
            while ((row=reader.ReadLine())!=null)
            {
                number++;
                if (row.Length==0 || row.StartsWith("#",StringComparison.Ordinal)) continue;
                var cells=row.Split('\t');
                string key=cells[0];
                var forms=cells.Skip(2).ToArray();
                if (cells.Length<3 || cells.Length>4 || cells.Any(string.IsNullOrWhiteSpace) ||
                    !Key.IsMatch(key) || entries.ContainsKey(key) ||
                    forms.Any(s=>Token.Replace(s,"").IndexOfAny(new[]{'{','}'})>=0) ||
                    forms.Length==2 && (!forms[0].Contains("{count}") || Signature(forms[0])!=Signature(forms[1])))
                    throw new InvalidDataException($"Invalid or duplicate entry {language}:{number} {key}");
                entries.Add(key,forms);
            }
            return entries;
        }

        static CultureInfo Supported(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            try
            {
                var culture=CultureInfo.GetCultureInfo(name);
                if (culture.TwoLetterISOLanguageName!="de" && culture.TwoLetterISOLanguageName!="en") return null;
                return culture.IsNeutralCulture ? CultureInfo.CreateSpecificCulture(name) : culture;
            }
            catch (CultureNotFoundException) { return null; }
        }

        public void Select(string saved,string system)
        {
            var region=Supported(system);
            var choice=Supported(saved);
            Culture=choice ?? region ?? CultureInfo.GetCultureInfo("de-DE");
            if (region!=null && saved==region.TwoLetterISOLanguageName) Culture=region;
        }

        // Expand literal runs only, retaining the original token spelling and argument values.
        internal static string Expand(string text)
        {
            var result=new StringBuilder();
            int offset=0,letters=0;
            void Append(int end)
            {
                for (;offset<end;offset++)
                {
                    char c=text[offset];
                    result.Append(c);
                    if (letters%5==1 || letters%5==3) result.Append('·');
                    letters++;
                }
            }
            foreach (Match token in Token.Matches(text))
            {
                Append(token.Index);
                result.Append(token.Value);
                offset+=token.Length;
            }
            Append(text.Length);
            return result.ToString();
        }

        public string Text(string key,params (string name,object value)[] args)
        {
            return Localized(Language,key,args);
        }

        public string Localized(string language,string key,params (string name,object value)[] args)
        {
            if (!(language=="en" ? english : german).TryGetValue(key,out var forms))
            {
                if (reported.Add(language+":"+key)) warn?.Invoke("Missing translation "+language+": "+key);
                if (!german.TryGetValue(key,out forms)) return "["+key+"]";
            }
            object Argument(string name)
            {
                foreach (var arg in args) if (arg.name==name) return arg.value;
                throw new ArgumentException("Missing "+name+" for "+key);
            }
            string text=forms.Length==2 && Convert.ToDecimal(Argument("count"),CultureInfo.InvariantCulture)==1
                ? forms[1] : forms[0];
            if (Expanded) text=Expand(text);
            if (text.IndexOf('{')<0) return text;
            return Token.Replace(text,m=>{
                var value=Argument(m.Groups[1].Value);
                string format=m.Groups[2].Success ? m.Groups[2].Value : null;
                return value is IFormattable f ? f.ToString(format,Culture) : value?.ToString() ?? "";
            });
        }
    }

    internal static partial class Words
    {
#if UNITY_5_3_OR_NEWER
        static LanguageCatalog current;
        internal static LanguageCatalog Current => current ??= LoadCatalog();
#else
        internal static LanguageCatalog Current { get; }
        static Words()
        {
            string Read(string code)
            {
                using var reader=new StreamReader(typeof(Words).Assembly.GetManifestResourceStream(code+".txt"));
                return reader.ReadToEnd();
            }
            Current=new LanguageCatalog(Read("de"),Read("en"),strict:true);
        }
#endif
        internal static string Role(string role) => role switch
        {
            Grimbel.Simulation.CoopOrders.Host => T("networkHud.host"),
            Grimbel.Simulation.CoopOrders.Guest => T("networkHud.guest"),
            Grimbel.Simulation.CoopOrders.Partner => T("role.ai"),
            _ => role
        };

        // Older co-op snapshots contain the original German status instead of an event ID.
        internal static string FeedbackKey(string code)
        {
            string key=code switch
            {
                "angenommen" => "coop.accepted",
                "Automatisch gesichert" => "coop.autosaved",
                "Gastgeber auf Mission" => "coop.away",
                "Dorf geladen" => "coop.homeLoaded",
                "Dorf gespeichert" => "coop.homeSaved",
                "abgelehnt · ungültig" => "coop.invalid",
                "Geladen" => "coop.loaded",
                "abgelehnt · Feld belegt" => "coop.occupied",
                "abgelehnt · fremder Auftrag" => "coop.owner",
                "Nur Ansicht" => "coop.read",
                "Gespeichert" => "coop.saved",
                "Neues Siegel erhalten" => "coop.seal",
                "abgelehnt · Material fehlt" => "coop.shortage",
                "abgelehnt · alter Spielstand" => "coop.stale",
                "Unbekannte Meldung" => "coop.unknown",
                _ => code
            };
            if (string.IsNullOrEmpty(key)) return key;
            return key.StartsWith("coop.",StringComparison.Ordinal) && Current.Contains(key)
                ? key : "coop.unknown";
        }

        internal static string Feedback(string code) => T(FeedbackKey(code) ?? "coop.unknown");
        internal static string T(string key,params (string name,object value)[] args) => Current.Text(key,args);
    }
}
