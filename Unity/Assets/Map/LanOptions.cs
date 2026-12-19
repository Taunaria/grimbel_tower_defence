using System.Globalization;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    // One playable map and lineup so far. Persist the same allow-listed payload we
    // send to peers, independent of the room title, participants and session.
    internal readonly struct LanOptions
    {
        public const string LastGapId = "last-gap";
        public const string MapName = "Die letzte Lücke";
        public string Mode => "Koop · Gemeinsames Dorf";
        public string Map => MapName;
        public string Goal => "Verteidigt den Kessel über zwei Wellen.";
        public string Team => "Team Blau";
        public int Seats => 2;
        public string Opposition => "KI · Fußgänger und Kletterer";
        const string Scenario = LastGapId + ":cauldron:shared-2:";
        public static readonly LanOptions Default = new(new MissionRules().BuildSeconds);
        static readonly int[] Times = { Default.BuildSeconds, 60, 180, 300, 600 };
        public readonly int BuildSeconds;

        public LanOptions(int buildSeconds) => BuildSeconds = buildSeconds;

        // Only timed presets supported by the mission, plus its original default.
        public bool Valid => System.Array.IndexOf(Times, BuildSeconds) >= 0;
        public LanOptions NextTime(int direction) =>
            new(Times[(System.Array.IndexOf(Times, BuildSeconds) + direction + Times.Length) % Times.Length]);

        public string Conflict(string hostMap, string guestMap)
        {
            if (hostMap == "") return "Karte fehlt beim Gastgeber. Gleiche Spielversion installieren.";
            if (guestMap == "") return "Karte fehlt beim Gast. Gleiche Spielversion installieren.";
            if (hostMap != LastGapId || (guestMap != null && guestMap != LastGapId))
                return "Karten passen nicht zusammen. Beide brauchen „" + MapName + "“.";
            return Valid ? null : "Ungültige Aufbauzeit. Wähle eine andere Vorgabe.";
        }
        public string Encode() => Scenario + BuildSeconds.ToString(CultureInfo.InvariantCulture);

        public static bool TryRead(string data, out LanOptions options)
        {
            options = Default;
            if (data == null || !data.StartsWith(Scenario, System.StringComparison.Ordinal) ||
                !int.TryParse(data.Substring(Scenario.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds))
                return false;
            var parsed = new LanOptions(seconds);
            if (!parsed.Valid || parsed.Encode() != data) return false;
            options = parsed;
            return true;
        }

        public MissionRules Rules() => new() { BuildSeconds = BuildSeconds };
    }
}
