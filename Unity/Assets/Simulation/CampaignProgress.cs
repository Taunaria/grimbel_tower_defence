using System;
using System.IO;
using System.Linq;

namespace Grimbel.Simulation
{
    public sealed class CampaignProgress
    {
        public const string Chapter = "miefburg-drought";
        public const string Blubbern = "last-bubble";
        public const string Mill = "old-mill";
        public const string Finale = "fill-the-cauldron";
        public const string Sluice = "sluice-blueprint";
        const string Visit = "miller-market-visited";

        public static string MissionAt(int index) => index switch
        {
            0 => Blubbern,
            1 => Mill,
            2 => Finale,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        static int Index(string mission) => mission switch
        {
            Blubbern => 0,
            Mill => 1,
            Finale => 2,
            _ => throw new ArgumentException("Unknown campaign mission.", nameof(mission))
        };

        public int Completed { get; }
        public bool MillerPresent => IsCompleted(Mill);
        public bool MarketVisited { get; }
        public bool MarketHint => MillerPresent && !MarketVisited;

        public CampaignProgress() { }

        CampaignProgress(int completed, bool marketVisited)
        {
            Completed = completed;
            MarketVisited = marketVisited;
        }

        public bool IsCompleted(string mission) => Index(mission) < Completed;
        public bool IsUnlocked(string mission) => Index(mission) <= Completed;
        // The reward belongs to the completed mission, so replay can never stack it.
        public bool HasReward(string reward) => reward == Sluice && MillerPresent;

        public CampaignProgress ApplyResult(string mission, MissionPhase phase)
        {
            if (phase != MissionPhase.Victory || IsCompleted(mission)) return this;
            if (!IsUnlocked(mission)) throw new InvalidOperationException("Mission prerequisites are incomplete.");
            return new CampaignProgress(Completed + 1, MarketVisited);
        }

        public CampaignProgress VisitMarket()
        {
            if (!MillerPresent) throw new InvalidOperationException("The miller has not returned.");
            return MarketVisited ? this : new CampaignProgress(Completed, true);
        }

        public string[] Save() => new[] { Chapter }.Concat(Enumerable.Range(0, Completed).Select(MissionAt))
            .Concat(MarketVisited ? new[] { Visit } : Array.Empty<string>()).ToArray();

        public static CampaignProgress Load(string[] rows)
        {
            if (rows.Length == 0 || rows[0] != Chapter) throw new InvalidDataException("Unknown campaign.");
            bool visited = rows[rows.Length - 1] == Visit;
            int count = rows.Length - 1 - (visited ? 1 : 0);
            if (count > 3 || (visited && count < 2)) throw new InvalidDataException("Invalid campaign progress.");
            for (int i = 0; i < count; i++)
                if (rows[i + 1] != MissionAt(i)) throw new InvalidDataException("Invalid campaign mission order.");
            return new CampaignProgress(count, visited);
        }
    }
}
