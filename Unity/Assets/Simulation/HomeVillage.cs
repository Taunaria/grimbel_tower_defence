using System;
using System.IO;
using System.Linq;

namespace Grimbel.Simulation
{
    // One file per campaign. Each earned seal is identified by its mission, not by a run.
    [Serializable]
    public sealed class HomeVillage
    {
        public const string Rules = "home-1";
        public SimulationSnapshot Village;
        public string[] Seals;

        public static GameSimulation Create() =>
            GameSimulation.CreateLastGap(Rules, 763, new Materials(60, 20));

        public static bool Allows(WorkCommand order)
        {
            if (!order.IsValid()) return false;
            if (order.Action != WorkAction.Add) return true;
            int cell = order.Cell;
            return cell != LastGap.Cell(20,12) && cell != LastGap.Cell(19,13) &&
                cell != LastGap.Cell(2,12) && cell != LastGap.Cell(3,3) &&
                cell != Construction.Home + LastGap.Width;
        }

        // JsonUtility can expand a null inline class into an empty object. Only
        // strip that placeholder in the village format, never a playable mission.
        public static GameSimulation RestoreSerialized(HomeVillage save)
        {
            if (save == null) throw new InvalidDataException("Leerer Spielstand");
            var snapshot = save.Village;
            if (snapshot?.RuleVersion == HomeVillage.Rules && snapshot.Mission is { Cauldron: 0, Wave: 0 } m
                && m.Phase == MissionPhase.Planning && !(m.Commands?.Length > 0) && !(m.Attackers?.Length > 0))
                snapshot.Mission = null;
            return save.Restore();
        }

        public GameSimulation Restore()
        {
            if (Village?.Construction == null || Village.Mission != null || Seals == null ||
                Seals.Any(string.IsNullOrWhiteSpace) || Seals.Distinct().Count() != Seals.Length)
                throw new InvalidDataException("Invalid home village.");
            return GameSimulation.Restore(Village, Rules);
        }

        // Prepare the next save without granting anything in memory before the write succeeds.
        public static HomeVillage Capture(GameSimulation home, string[] seals, GameSimulation mission = null)
        {
            if (!home.IsHome) throw new ArgumentException("Expected a home village.");
            if (mission?.Mission?.Phase == MissionPhase.Victory && !seals.Contains(mission.MapId))
                seals = seals.Append(mission.MapId).ToArray();
            return new HomeVillage { Village = home.Capture(), Seals = (string[])seals.Clone() };
        }
    }
}
