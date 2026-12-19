using System.Globalization;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    // One playable co-op map so far. Persist the same allow-listed payload we
    // send to peers, independent of the room title, participants and session.
    internal readonly struct LanOptions
    {
        public const string LastGapId = "last-gap";
        public const string MapName = "Die letzte Lücke";
        public int VillagePlaces => 2;
        public VillageMode Recommended => VillageMode.Shared;
        public string Map => MapName;
        public string Goal => "Verteidigt den Kessel über zwei Wellen.";
        public string Weather => "Trocken";
        public string Protection => BuildSeconds % 60 != 0 ? BuildSeconds + " Sekunden" :
            BuildSeconds == 60 ? "1 Minute" : BuildSeconds / 60 + " Minuten";
        public bool RequiresOpponent => false;
        public int Seats => 2;
        public string Opposition => "KI · Fußgänger und Kletterer";
        // Keep the original preference key. Village choices belong to the live lineup.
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

        // Both layouts defend the same cauldron.
        // The isolated frost trial replaces the build phase and disables orders.
        public MissionRules Rules()
        {
            if (!Valid) throw new System.InvalidOperationException("Ungültige Aufbauzeit.");
            return new MissionRules { BuildSeconds = BuildSeconds, ThawStep = 0 };
        }
    }
}
