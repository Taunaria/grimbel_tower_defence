using Grimbel.Simulation;

namespace Grimbel.Map
{
    internal enum LanTeam { None, Blue, Red }

    internal enum VillageMode { Shared, Separate }

    // Identities come from admission, never from a display name or a saved setting.
    // The second seat may hold a guest or a computer, not a mission attacker.
    internal readonly struct LanLineup
    {
        public readonly LanTeam Host, Guest, Computer;
        public readonly CoopPartner Partner;
        public readonly VillageMode Blue, Red;
        public VillageMode Village(LanTeam team) => team == LanTeam.Blue ? Blue : Red;
        public bool Separate => Village(Host) == VillageMode.Separate;
        public string Mode => Separate ? "Koop · Eigene Dörfer" : "Koop · Gemeinsames Dorf";

        public LanLineup WithVillage(LanTeam team, VillageMode mode) =>
            new(Host, Guest, Computer, Partner, team == LanTeam.Blue ? mode : Blue, team == LanTeam.Red ? mode : Red);

        public string VillageConflict(LanTeam team, int places)
        {
            int members = Count(team);
            var mode = Village(team);
            if (mode is not (VillageMode.Shared or VillageMode.Separate) || members == 0 && mode != VillageMode.Shared)
                return "Ungültige Dorfwahl. Öffne die Teams erneut.";
            if (members == 0) return null;
            int needed = mode == VillageMode.Shared ? 1 : members;
            return needed <= places ? null : $"Zu wenige Dorfplätze für {Name(team)} ({places}/{needed}).";
        }

        public LanLineup(LanTeam host, LanTeam guest = LanTeam.None, LanTeam computer = LanTeam.None,
            CoopPartner partner = default, VillageMode blue = default, VillageMode red = default)
        {
            Blue = blue;
            Red = red;
            Host = host;
            Guest = guest;
            Computer = computer;
            Partner = computer == LanTeam.None ? default : partner;
        }

        public int Count(LanTeam team) =>
            (Host == team ? 1 : 0) + (Guest == team ? 1 : 0) + (Computer == team ? 1 : 0);
        public bool Free => Guest == LanTeam.None && Computer == LanTeam.None;
        public static string Name(LanTeam team) => team == LanTeam.Blue ? "Team Blau" : "Team Rot";

        public string Conflict(bool guestPresent, int capacity, bool requiresOpponent)
        {
            if (Host is not (LanTeam.Blue or LanTeam.Red) ||
                Guest is not (LanTeam.None or LanTeam.Blue or LanTeam.Red) ||
                Computer is not (LanTeam.None or LanTeam.Blue or LanTeam.Red) ||
                !Partner.Valid || guestPresent != (Guest != LanTeam.None))
                return "Belegung geändert. Öffne die Teams erneut.";
            int blue = Count(LanTeam.Blue), red = Count(LanTeam.Red);
            if (blue > capacity || red > capacity) return "Team voll. Gib zuerst einen Platz frei.";
            if (requiresOpponent)
                return blue == 0 || red == 0 ? "Die Gegenseite fehlt. Besetze beide Teams." : null;
            return blue != 0 && red != 0 ? "Koop braucht ein gemeinsames Team. Verschiebe alle auf eine Seite." : null;
        }
    }
}
