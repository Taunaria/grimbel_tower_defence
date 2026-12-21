using System;

namespace Grimbel.Simulation
{
    [Serializable]
    public struct Materials
    {
        public int Stone, Wood;

        public Materials(int stone, int wood = 0) { Stone = stone; Wood = wood; }
        internal bool Valid => Stone >= 0 && Wood >= 0;
        internal bool Empty => Stone == 0 && Wood == 0;
        internal Materials Take(Materials limit) =>
            new(Math.Min(Stone, limit.Stone), Math.Min(Wood, limit.Wood));
        internal Materials Fraction(int work, int total) =>
            new((int)((long)Stone * work / total), (int)((long)Wood * work / total));
        public static Materials operator +(Materials a, Materials b) =>
            new(checked(a.Stone + b.Stone), checked(a.Wood + b.Wood));
        public static Materials operator -(Materials a, Materials b) =>
            new(checked(a.Stone - b.Stone), checked(a.Wood - b.Wood));
    }

    public enum WorkAction { None, Add, Prioritize, Pause, Resume, Cancel, Shares, Block, Open, Dismantle }
    public enum WorkKind { Delivery, Trench, Wall, TowerUpgrade, Terrain, Repair, Support }
    public enum WorkState { Waiting, Walking, Working, Paused, Disabled, NoAccess, MissingMaterials, Cancelled, Done, NeedsSupport, TooSteep }

    // The host owns the V5 grid. Only a completed section may consume its reservation.
    public interface ITerrainOrders
    {
        bool TryConfirm(int orderId, int cell, out int height, out bool trench);
        void Cancel(int orderId);
    }

    // One Add per section. The same positive OrderId groups sections for later commands.
    [Serializable]
    public struct WorkCommand
    {
        public WorkAction Action;
        public int OrderId, Priority, Village;
        public bool Urgent;
        public bool ReserveOnAdd;
        public WorkKind Kind;
        public int Cell, WorkSteps, Foot;
        public Materials Cost;
        public int Resources, Terrain, Buildings;

        public static WorkCommand Build(int id, WorkKind kind, int cell) => new()
        {
            Action = WorkAction.Add, OrderId = id, Priority = 1, Cell = cell, Kind = kind,
            WorkSteps = kind == WorkKind.Trench ? 80 : 600,
            Cost = kind == WorkKind.Trench ? default : new Materials(6, 2)
        };

        internal int Area => Kind == WorkKind.Delivery ? 0 : Kind is WorkKind.Trench or WorkKind.Terrain ? 1 : 2;

        internal bool IsValid(bool terrainBoard = false) => Action switch
        {
            WorkAction.Add => OrderId > 0 && (uint)Cell < LastGap.Count && WorkSteps > 0 &&
                Cost.Valid && Kind switch
                {
                    WorkKind.TowerUpgrade => LastGap.Site(Cell) == Plot.Tower,
                    WorkKind.Trench or WorkKind.Wall => LastGap.Site(Cell) == Plot.None &&
                        !LastGap.Wall(Cell) && !LastGap.Pond(Cell) && Cell != LastGap.Entrance,
                    WorkKind.Delivery => Cost.Empty,
                    WorkKind.Support => terrainBoard && Slopes.Neighbours(Cell, Foot) &&
                        Slopes.Editable(Cell) && Slopes.Editable(Foot) && WorkSteps == Slopes.Ticks &&
                        Cost.Stone == Slopes.Stone && Cost.Wood == 0,
                    WorkKind.Repair => terrainBoard && Cost.Empty && Cell == LastGap.Tower,
                    WorkKind.Terrain => terrainBoard && Cost.Empty && LastGap.Site(Cell) == Plot.None &&
                        !LastGap.Wall(Cell) && !LastGap.Pond(Cell) && Cell != LastGap.Entrance,
                    _ => false
                },
            WorkAction.Dismantle => terrainBoard && OrderId > 0,
            WorkAction.Shares => Resources >= 0 && Terrain >= 0 && Buildings >= 0 &&
                (long)Resources + Terrain + Buildings == 100,
            WorkAction.Block or WorkAction.Open => (uint)Cell < LastGap.Count && Cell != Construction.Home,
            WorkAction.Prioritize or WorkAction.Pause or WorkAction.Resume or WorkAction.Cancel => OrderId > 0,
            _ => false
        };
    }

    [Serializable]
    public sealed class WorkSection
    {
        public WorkCommand Order;
        public WorkState State;
        public int Progress;
        public long WaitSteps;
        public bool Removed, Remnant;
        public Materials Reserved;
        public Materials Used => Order.Cost.Fraction(Progress, Order.WorkSteps);
        internal Materials Missing => Order.Cost - Used - Reserved;
        internal bool Closed => State == WorkState.Cancelled || State == WorkState.Done;
        internal WorkSection Copy() => (WorkSection)MemberwiseClone();
    }

    [Serializable]
    public struct Goblin
    {
        public int Cell, Section, NextCell, TravelLeft, EdgeCost;
    }

    [Serializable]
    public sealed class ConstructionSnapshot
    {
        public int Version;
        public Materials Initial, Free, AllyFree;
        public bool Separate => Version == 2;
        public Materials Stock(int village) => village == 0 ? Free : AllyFree;
        public WorkSection[] Sections;
        public Goblin[] Workers;
        public int[] Shares;
        public long[] Balance;
        public bool[] Blocked;
        public byte[] Map;
    }
}
