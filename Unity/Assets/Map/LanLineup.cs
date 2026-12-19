using Grimbel.Simulation;

namespace Grimbel.Map
{
    internal enum LanTeam { None, Blue, Red }

    internal enum VillageMode { Shared, Separate, Custom }

    internal readonly struct VillageAssignment
    {
        public readonly CoopSeat Miefburg, Pilzdorf;

        public VillageAssignment(CoopSeat miefburg, CoopSeat pilzdorf)
        {
            Miefburg = miefburg;
            Pilzdorf = pilzdorf;
        }

        public VillageAssignment Move(CoopSeat seat, bool toPilzdorf) => toPilzdorf
            ? new(Miefburg & ~seat, Pilzdorf | seat)
            : new(Miefburg | seat, Pilzdorf & ~seat);

        public string Conflict(CoopSeat team)
        {
            if (((Miefburg | Pilzdorf) & ~team) != 0) return "Wähle nur Mitglieder dieses Teams.";
            if ((Miefburg & Pilzdorf) != 0) return "Wähle je Mitglied nur ein Dorf.";
            if ((Miefburg | Pilzdorf) != team) return "Ordne jedem Teammitglied ein Dorf zu.";
            if (Miefburg == 0) return "Miefburg ist leer. Weise ihr ein Mitglied zu.";
            if (Pilzdorf == 0) return "Pilzdorf ist leer. Weise ihm ein Mitglied zu.";
            return null;
        }
    }

    // Identities come from admission, never from a display name or a saved setting.
    internal readonly struct LanLineup
    {
        public readonly LanTeam Host, Guest, Computer;
        public readonly CoopPartner Partner;
        public readonly VillageMode Blue, Red;
        public VillageMode Village(LanTeam team) => team == LanTeam.Blue ? Blue : Red;
        readonly VillageAssignment custom;
        public bool Custom => Village(Host) == VillageMode.Custom;
        public bool Separate => Village(Host) != VillageMode.Shared;
        public string Mode => Custom ? "Koop · Dorfzuordnung" :
            Separate ? "Koop · Eigene Dörfer" : "Koop · Gemeinsames Dorf";
        public CoopSeat Allies => Custom ? custom.Pilzdorf : Separate ? CoopOrders.DefaultAllies : default;
        public CoopSeat Members => CoopSeat.Host | (Guest == Host ? CoopSeat.Guest : 0) |
            (Computer == Host ? CoopSeat.Partner : 0);

        // Start with the existing split or suggest keeping both people together.
        public VillageAssignment Assignment
        {
            get
            {
                if (Custom) return custom;
                var second = Separate ? Members & CoopOrders.DefaultAllies :
                    Computer == Host ? CoopSeat.Partner : Members & CoopSeat.Guest;
                return new VillageAssignment(Members & ~second, second);
            }
        }

        public LanLineup WithVillage(LanTeam team, VillageMode mode) =>
            new(Host, Guest, Computer, Partner, team == LanTeam.Blue ? mode : Blue, team == LanTeam.Red ? mode : Red,
                team != Host || mode == VillageMode.Custom ? custom : default);

        public LanLineup WithAssignment(VillageAssignment assignment)
        {
            // The ordinary two-seat split has just one representation, even after manual editing.
            if (Count(Host) == 2 && assignment.Miefburg == CoopSeat.Host &&
                assignment.Pilzdorf == (Members & ~CoopSeat.Host))
                return WithVillage(Host, VillageMode.Separate);
            return new LanLineup(Host, Guest, Computer, Partner,
                Host == LanTeam.Blue ? VillageMode.Custom : Blue,
                Host == LanTeam.Red ? VillageMode.Custom : Red, assignment);
        }

        public LanLineup MoveTeam(CoopSeat seat, LanTeam target)
        {
            var next = new LanLineup(seat == CoopSeat.Host ? target : Host,
                seat == CoopSeat.Guest ? target : Guest,
                seat == CoopSeat.Partner ? target : Computer, Partner);
            return Custom ? next.WithAssignment(custom) : next.WithVillage(next.Host, Village(Host));
        }

        public LanLineup WithRoster(LanTeam guest, LanTeam computer, CoopPartner partner)
        {
            var next = new LanLineup(Host, guest, computer, partner);
            if (!Separate) return next;
            if (!Custom && next.Count(Host) <= 2) return next.WithVillage(Host, VillageMode.Separate);
            var villages = Assignment;
            var added = next.Members & ~Members;
            var first = villages.Miefburg & next.Members;
            var second = villages.Pilzdorf & next.Members;
            // Keep the existing members in place. A new member joins the host.
            if ((first & CoopSeat.Host) != 0) first |= added;
            else second |= added;
            if (first == 0 || second == 0) return next;
            return next.WithAssignment(new VillageAssignment(first, second));
        }

        public string VillageConflict(LanTeam team, int places)
        {
            int members = Count(team);
            var mode = Village(team);
            if (mode == VillageMode.Custom)
            {
                if (team != Host) return "Wähle nur Dörfer deines Teams.";
                return custom.Conflict(Members) ?? (places < 2 ? "Die Karte braucht zwei Dorfplätze." : null);
            }
            if (mode is not (VillageMode.Shared or VillageMode.Separate) || members == 0 && mode != VillageMode.Shared)
                return "Ungültige Dorfwahl. Öffne die Teams erneut.";
            if (members == 0) return null;
            int needed = mode == VillageMode.Shared ? 1 : members;
            return needed <= places ? null : $"Zu wenige Dorfplätze für {Name(team)} ({places}/{needed}).";
        }

        public LanLineup(LanTeam host, LanTeam guest = LanTeam.None, LanTeam computer = LanTeam.None,
            CoopPartner partner = default, VillageMode blue = default, VillageMode red = default,
            VillageAssignment assignment = default)
        {
            custom = assignment;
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
