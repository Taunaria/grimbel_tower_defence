using System;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    // One mission field spans 1 m horizontally. Bit n describes the layer
    // between n and n+1 quarter metres. Mixed layers count as loose soil.
    public readonly struct SoilProfile
    {
        public readonly int Height, FillLayers;
        public SoilProfile(int height, int fillLayers = 0)
        {
            Height = height;
            FillLayers = fillLayers;
        }

        public int LimitAbove(int foot)
        {
            if (foot >= Height) return Slopes.Soil;
            int exposed = (1 << Height) - (1 << foot);
            return (FillLayers & exposed) == exposed ? Slopes.Fill : Slopes.Soil;
        }
    }

    // Only the regular mission can re-plan individual sections independently.
    public interface ISlopeOrders : ITerrainOrders
    {
        SoilProfile Current(int cell);
        SoilProfile Target(int id, int cell);
    }

    public static class Slopes
    {
        // Tunable playtest values. Rise per four horizontal units.
        public const int Soil = 3, Fill = 6, Extra = 3, Stone = 2, Ticks = 30;
        public static bool Fits(int rise, int run, int limit) =>
            rise >= 0 && run > 0 && 4L * rise <= (long)run * limit;

        public static bool Neighbours(int a, int b) =>
            (uint)a < Count && (uint)b < Count &&
            Math.Abs(a % Width - b % Width) + Math.Abs(a / Width - b / Width) == 1;

        public static bool Editable(int cell)
        {
            if ((uint)cell >= Count || Site(cell) != Plot.None || Pond(cell) || Wall(cell) ||
                cell == Gap || cell == Cell(20,12) || cell == Cell(19,13) ||
                cell == Cell(2,12) || cell == Cell(3,3)) return false;
            int x = cell % Width, z = cell / Width;
            return x > 1 && x < Width - 2 && z > 1 && z < Depth - 2 &&
                (!Road(cell) || (z == 7 && x > 4 && x < 17));
        }

        public static WorkCommand Support(int id, int high, int foot) => new()
        {
            Action = WorkAction.Add, Kind = WorkKind.Support, OrderId = id,
            Cell = high, Foot = foot, Priority = 1, WorkSteps = Ticks, Cost = new Materials(Stone)
        };
    }
}
