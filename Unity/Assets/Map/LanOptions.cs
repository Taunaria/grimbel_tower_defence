using static Grimbel.Map.Words;
using System.Globalization;
using System.Linq;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    // One playable co-op map so far. Persist the same allow-listed payload we
    // send to peers, independent of the room title, participants and session.
    internal readonly struct LanOptions
    {
        public const string LastGapId = "last-gap";
        public static string MapName => T("lanOptions.the.last.gap");
        public readonly LanMap Definition;
        public int VillagePlaces => Definition.Places;
        public VillageMode Recommended => VillageMode.Shared;
        public string Map => Definition.Name;
        public string Goal => T("lanOptions.protect.the.cauldron.for.two");
        public string Weather => T("lanOptions.dry");
        public string Protection => BuildSeconds % 60 != 0 ? T("lanOptions.seconds.second", ("count", BuildSeconds)) :
            T("lanOptions.minutes.minute", ("count", BuildSeconds / 60));
        public bool RequiresOpponent => Definition.Opponent;
        public int Seats => Definition.Seats;
        public string Opposition => T("lanOptions.ai.walkers.and.climbers");
        // Keep the original preference key. Village choices belong to the live lineup.
        const string Scenario = ":cauldron:shared-2:";
        public static readonly LanOptions Default = new(new MissionRules().BuildSeconds);
        static readonly int[] Times = { Default.BuildSeconds, 60, 180, 300, 600 };
        public readonly int BuildSeconds;

        public LanOptions(int buildSeconds, LanMap map = null)
        {
            BuildSeconds = buildSeconds;
            Definition = map ?? LanMap.LastGap;
        }

        public LanOptions On(LanMap map) => new(BuildSeconds, map);

        // Only timed presets supported by the mission, plus its original default.
        public bool Valid => System.Array.IndexOf(Times, BuildSeconds) >= 0 && Definition.Supports(BuildSeconds);
        public LanOptions NextTime(int direction)
        {
            int index = System.Array.IndexOf(Times, BuildSeconds);
            for (int i = 0; i < Times.Length; i++)
            {
                index = (index + direction + Times.Length) % Times.Length;
                if (Definition.Supports(Times[index])) return new LanOptions(Times[index], Definition);
            }
            return this;
        }

        public string Conflict(string hostMap, string guestMap)
        {
            if (hostMap == "") return T("lanOptions.host.lacks.the.map.install");
            if (guestMap == "") return T("lanOptions.guest.lacks.the.map.install");
            if (!hostMap.Split(',').Contains(Definition.Id) || (guestMap != null && !guestMap.Split(',').Contains(Definition.Id)))
                return T("lanOptions.map.mismatch.both.players.need", ("map", Map));
            return Valid ? null : T("lanOptions.invalid.build.time.choose.another");
        }
        public string Encode() => Definition.Id + Scenario + BuildSeconds.ToString(CultureInfo.InvariantCulture);

        public static bool TryRead(string data, out LanOptions options, LanMap[] catalog = null)
        {
            options = Default;
            var map = (catalog ?? LanMap.Playable).FirstOrDefault(m =>
                data != null && data.StartsWith(m.Id + Scenario, System.StringComparison.Ordinal));
            if (map == null ||
                !int.TryParse(data.Substring(map.Id.Length + Scenario.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds))
                return false;
            var parsed = new LanOptions(seconds, map);
            if (!parsed.Valid || parsed.Encode() != data) return false;
            options = parsed;
            return true;
        }

        // Both layouts defend the same cauldron.
        // The isolated frost trial replaces the build phase and disables orders.
        public MissionRules Rules()
        {
            if (!Valid) throw new System.InvalidOperationException(T("lanOptions.invalid.build.time"));
            return new MissionRules { BuildSeconds = BuildSeconds, ThawStep = 0 };
        }
    }
}
