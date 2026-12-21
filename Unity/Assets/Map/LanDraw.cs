using System;
using System.Collections.Generic;
using System.Linq;

namespace Grimbel.Map
{
    // Map definitions are local. Peers advertise IDs only, never capabilities.
    internal sealed class LanMap
    {
        public static readonly LanMap LastGap = new(LanOptions.LastGapId, null, seats: 3);
        public static readonly LanMap[] Playable = { LastGap };
        public readonly string Id;
        readonly string name;
        public string Name => this==LastGap ? LanOptions.MapName : name;
        public readonly int Seats, Places;
        public readonly bool Opponent;
        readonly int[] protection;

        public LanMap(string id, string name, int seats = 2, int places = 2, bool opponent = false,
            params int[] protection)
        {
            Id = id;
            this.name = name;
            Seats = seats;
            Places = places;
            Opponent = opponent;
            this.protection = protection;
        }

        public bool Supports(int seconds) => protection.Length == 0 || Array.IndexOf(protection, seconds) >= 0;

        public string Conflict(LanLineup lineup, bool hasGuest) =>
            lineup.Conflict(hasGuest, Seats, Opponent) ??
            lineup.VillageConflict(LanTeam.Blue, Places) ??
            lineup.VillageConflict(LanTeam.Red, Places);
    }

    internal static class LanDraw
    {
        public static List<LanMap> Compatible(IEnumerable<LanMap> catalog, string local, string peer,
            LanOptions rules, LanLineup lineup, bool hasGuest)
        {
            var installed = new HashSet<string>(local.Split(','));
            if (peer != null) installed.IntersectWith(peer.Split(','));
            var result = new List<LanMap>();
            foreach (var map in catalog)
                if (map.Opponent == rules.RequiresOpponent && rules.On(map).Valid &&
                    map.Conflict(lineup, hasGuest) == null && installed.Remove(map.Id))
                    result.Add(map);
            return result;
        }

        public static LanMap Pick(List<LanMap> compatible, string lastPlayed, string preview, Func<int,int> next)
        {
            if (compatible.Count == 0) return null;
            var pool = new List<LanMap>(compatible);
            // Never bring the previous match back just to vary the preview.
            if (pool.Count > 1) pool.RemoveAll(m => m.Id == lastPlayed);
            if (pool.Count > 1) pool.RemoveAll(m => m.Id == preview);
            return pool.Count == 1 ? pool[0] : pool[next(pool.Count)];
        }
    }
}
