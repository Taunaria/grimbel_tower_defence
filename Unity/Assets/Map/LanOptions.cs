using System.Globalization;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    // One playable map and lineup so far. Persist the same allow-listed payload we
    // send to peers, independent of the room title, participants and session.
    internal readonly struct LanOptions
    {
        public const string MapName = "Die letzte Lücke";
        public string Map => MapName;
        public string Goal => "Verteidigt den Kessel über zwei Wellen.";
        public string Team => "Team Blau";
        public int Seats => 2;
        public string Opposition => "KI · Fußgänger und Kletterer";
        const string Scenario = "last-gap:cauldron:shared-2:";
        public static readonly LanOptions Default = new(new MissionRules().BuildSeconds);
        public readonly int BuildSeconds;

        public LanOptions(int buildSeconds) => BuildSeconds = buildSeconds;

        // Only timed presets supported by the mission, plus its original default.
        public bool Valid => BuildSeconds == Default.BuildSeconds || BuildSeconds is 60 or 180 or 300 or 600;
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
