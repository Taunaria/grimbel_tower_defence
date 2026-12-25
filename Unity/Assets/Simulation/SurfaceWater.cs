using System;
using System.IO;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    // Depths in micrometres, surcharges in the same units as LastGap.TravelCost.
    [Serializable]
    public struct WadingRules
    {
        public int Shallow, Limit, ShallowCost, DeepCost, RetreatTicks;
        public static WadingRules Standard => new()
        {
            Shallow = 150000, Limit = 300000, ShallowCost = 10, DeepCost = 30, RetreatTicks = 100
        };

        internal bool Valid => Shallow >= 500 && Limit >= Shallow && ShallowCost >= 0 &&
            DeepCost >= ShallowCost && DeepCost <= 10000 && RetreatTicks > 0;
        public int Surcharge(int depth) => depth < 500 ? 0 : depth <= Shallow ? ShallowCost :
            depth <= Limit ? DeepCost : -1;
    }

    // Only the regular earthworks mission supplies confirmed sub-cell heights.
    public interface IWaterGround : ITerrainOrders
    {
        int HeightAt(int x, int z);
    }

    // One micrometre of depth over 1/9 m² per unit. The lake is outside
    // the finite volume budget. Positive edge flux points east or north.
    public sealed class SurfaceWater
    {
        public const int Columns = Width * 3, Rows = Depth * 3, Size = Columns * Rows;
        public const int Lake = PondLevelCm * 10000, Layer = 250000, Rate = 10000, Substeps = 4;
        public const int Outlet = 6 * Width + 14;
        private static readonly int Drain = First(Outlet) + Columns + 1;
        private readonly int[] bed = new int[Size], depth = new int[Size], delta = new int[Size];
        private readonly int[] east = new int[Size], north = new int[Size];
        private readonly bool[] lake = new bool[Size];
        private bool moving = true;

        public long Inflow { get; private set; }
        public long Return { get; private set; }
        public long Outflow { get; private set; }
        public long Volume => Inflow - Return - Outflow;
        public bool Changed { get; private set; }
        public int Bed(int i) => bed[i];
        public int Level(int i) => lake[i] ? Lake : bed[i] + depth[i];
        public int East(int i) => east[i];
        public int North(int i) => north[i];
        public static int First(int cell) => cell / Width * 3 * Columns + cell % Width * 3;

        // A sub-millimetre film stays in the ledger and can flow, but would
        // flicker against the ground if drawn as a standing water surface.
        public bool Visible(int i) => Level(i) - bed[i] >= 500;

        public bool Wet(int cell)
        {
            if (Pond(cell)) return true;
            int start = First(cell);
            for (int z = 0; z < 3; z++)
            for (int x = 0; x < 3; x++)
                if (Visible(start + z * Columns + x)) return true;
            return false;
        }

        internal WadingRules Rules = WadingRules.Standard;
        internal bool RoutesChanged { get; private set; }
        private int DepthAt(int i) => Level(i) - bed[i];
        private static int Centre(int cell) => First(cell) + Columns + 1;
        internal bool Submerged(int cell) => DepthAt(Centre(cell)) > Rules.Limit;

        // Only called for valid orthogonal land edges. A stranded occupant may
        // leave its own half of the edge, never enter a submerged neighbour.
        internal int Travel(int from, int to, int cost, bool exit)
        {
            if (cost < 0) return -1;
            int a = Centre(from), b = Centre(to), d = (b - a) / 3;
            int depth = Math.Max(DepthAt(b), DepthAt(b - d));
            if (!exit || !Submerged(from))
                depth = Math.Max(depth, Math.Max(DepthAt(a), DepthAt(a + d)));
            int extra = Rules.Surcharge(depth);
            return extra < 0 ? -1 : cost + extra;
        }

        internal SurfaceWater(LastGap map)
        {
            for (int cell = 0; cell < Count; cell++)
                SetBed(cell, map.Height(cell), null);
        }

        internal void SetBed(int cell, int height, IWaterGround ground)
        {
            int start = First(cell);
            for (int z = 0; z < 3; z++)
            for (int x = 0; x < 3; x++)
            {
                int i = start + z * Columns + x;
                lake[i] = Pond(cell);
                // Raising a bed lifts its entire water column until it spills.
                bed[i] = (ground?.HeightAt(i % Columns, i / Columns) ?? height) * Layer;
            }
            moving = true;
        }

        private int Transfer(int a, int b)
        {
            int difference = Level(a) - Level(b);
            if (difference == 0) return 0;
            int source = difference > 0 ? a : b;
            int target = source == a ? b : a;
            // Each of four faces can take at most 1/4 of the column, even
            // over a cliff. Only the head above the receiving bed can spill.
            int available = Level(source) - Math.Max(bed[source], Level(target));
            int amount = Math.Min(Rate, available / 4);
            // Empty the last few micrometres on a raised crest into the first
            // lower neighbour in stable edge order, never across level ground.
            if (depth[source] is > 0 and < 4 && Level(target) < bed[source] && delta[source] == 0)
                amount = depth[source];
            if (amount == 0) return 0;
            if (lake[source]) Inflow += amount;
            else delta[source] -= amount;
            if (lake[target]) Return += amount;
            else delta[target] += amount;
            return source == a ? amount : -amount;
        }

        internal void Tick()
        {
            Changed = RoutesChanged = false;
            if (!moving) return;
            Array.Clear(east, 0, Size);
            Array.Clear(north, 0, Size);
            for (int step = 0; step < Substeps; step++) Flow();
            // Going to sleep clears the previous fluxes and changes the v3 snapshot
            // even at constant levels. Publish that final tick to the terrain view.
            Changed |= !moving;
        }

        private void Flow()
        {
            long supplied = Inflow;
            for (int i = 0; i < Size; i++)
            {
                if (i % Columns != Columns - 1) east[i] += Transfer(i, i + 1);
                if (i + Columns < Size) north[i] += Transfer(i, i + Columns);
            }
            // Excavation exposes the buried outlet. All other boundaries seal.
            if (bed[Drain] <= 3 * Layer)
            {
                int drained = Math.Min(Rate, depth[Drain] + delta[Drain]);
                Outflow += drained;
                delta[Drain] -= drained;
            }
            for (int i = 0; i < Size; i++)
            {
                if (delta[i] == 0) continue;
                RoutesChanged |= Rules.Surcharge(depth[i]) != Rules.Surcharge(depth[i] + delta[i]);
                depth[i] += delta[i];
                delta[i] = 0;
                Changed = true;
            }
            // A steady through-flow can change the ledger at constant levels.
            Changed |= Inflow != supplied;
            moving = Changed;
        }

        // Sparse differences from the stored cell heights, including ramps.
        private void WriteFlow(BinaryWriter writer)
        {
            // v3 preserves the last completed tick's face fluxes and sleep state.
            writer.Write(moving);
            for (int i = 0; i < Size; i++)
            {
                if (east[i] == 0 && north[i] == 0) continue;
                writer.Write((ushort)i);
                writer.Write(east[i]);
                writer.Write(north[i]);
            }
            writer.Write(ushort.MaxValue);
        }

        internal void Write(BinaryWriter writer, LastGap map, bool legacy)
        {
            if (!legacy) WriteFlow(writer);
            writer.Write(Inflow);
            writer.Write(Return);
            writer.Write(Outflow);
            for (int i = 0; i < Size; i++)
            {
                int cell = Cell(i % Columns / 3, i / Columns / 3);
                if (depth[i] == 0 && bed[i] == map.Height(cell) * Layer) continue;
                writer.Write((ushort)i);
                writer.Write((byte)(bed[i] / Layer));
                writer.Write(depth[i]);
            }
            writer.Write(ushort.MaxValue);
        }

        internal void Read(BinaryReader reader, int format = 2)
        {
            if (format >= 3)
            {
                moving = reader.ReadByte() switch { 0 => false, 1 => true, _ => throw new InvalidDataException() };
                int last = -1;
                while (true)
                {
                    int i = reader.ReadUInt16();
                    if (i == ushort.MaxValue) break;
                    if (i <= last || i >= Size) throw new InvalidDataException("Invalid flow index.");
                    east[i] = reader.ReadInt32();
                    north[i] = reader.ReadInt32();
                    if (Math.Abs((long)east[i]) > Rate * Substeps || Math.Abs((long)north[i]) > Rate * Substeps ||
                        i % Columns == Columns - 1 && east[i] != 0 || i + Columns >= Size && north[i] != 0)
                        throw new InvalidDataException("Invalid flow.");
                    last = i;
                }
            }
            Inflow = reader.ReadInt64();
            Return = reader.ReadInt64();
            Outflow = reader.ReadInt64();
            long sum = 0;
            int previous = -1;
            while (true)
            {
                int i = reader.ReadUInt16();
                if (i == ushort.MaxValue) break;
                int height = reader.ReadByte(), amount = reader.ReadInt32();
                if (i <= previous || i >= Size || lake[i] || height < 2 || height > 20 ||
                    amount < 0 || amount > 100 * Layer)
                    throw new InvalidDataException("Invalid water column.");
                bed[i] = height * Layer;
                depth[i] = amount;
                sum += amount;
                previous = i;
            }
            if (Inflow < 0 || Return < 0 || Return > Inflow || Outflow < 0 || Volume != sum)
                throw new InvalidDataException("Unbalanced water snapshot.");
        }
    }
}
