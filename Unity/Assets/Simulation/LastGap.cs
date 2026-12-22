using System;
using System.Collections.Generic;
using System.IO;

namespace Grimbel.Simulation
{
    public enum Earthwork { Cut, Fill, Trench }
    public enum Plot { None, Cauldron, Workshop, Tower }

    // One metre per cell. Heights and work amounts are integer quarter metres.
    public sealed class LastGap
    {
        public const int Width = 22, Depth = 16, Count = Width * Depth;
        public const int Entrance = 7 * Width + 1, Goal = 7 * Width + 20, Gap = 7 * Width + 11;
        public const int Tower = 4 * Width + 12;
        public const string Id = "die-letzte-luecke";
        public const int PondLevelCm = 104;
        private const int MinHeight = 2, MaxHeight = 20;
        private readonly int[] heights = new int[Count];
        private bool[] pondWater;
        public SurfaceWater Water { get; internal set; }
        private readonly bool[] trenches = new bool[Count];
        private readonly List<(int cell, Earthwork work)> pending = new();

        public int Revision { get; private set; }
        public int Remaining => pending.Count;
        public int Next => Remaining > 0 ? pending[0].cell : -1;
        public int Height(int cell) => heights[cell];
        public bool IsTrench(int cell) => trenches[cell];
        public static int Cell(int x, int z) =>
            (uint)x < Width && (uint)z < Depth ? z * Width + x : -1;

        public static Plot Site(int cell) => cell switch
        {
            Goal => Plot.Cauldron,
            10 * Width + 19 => Plot.Workshop,
            Tower => Plot.Tower,
            _ => Plot.None
        };

        public static bool Wall(int cell) => cell % Width == 11 &&
            cell / Width >= 5 && cell / Width <= 10 && cell != Gap;

        public static bool Road(int cell)
        {
            int x = cell % Width, z = cell / Width;
            return (z == 7 && x >= 1 && x <= 20) ||
                   (z == 2 && x >= 4 && x <= 17) ||
                   ((x == 4 || x == 17) && z >= 2 && z <= 7);
        }

        public static bool Pond(int cell)
        {
            int dx = cell % Width - 15, dz = cell / Width - 11;
            return 4 * dx * dx + 7 * dz * dz <= 28;
        }

        // Legacy pond connectivity is visual only. Live water costs belong to Construction.
        // Classic maps derive connectivity. The solo mission retains water between ticks.
        public bool HasPondWater(int cell)
        {
            if (Water != null) return Water.Wet(cell);
            pondWater ??= TracePondWater();
            return pondWater[cell];
        }

        private bool[] TracePondWater()
        {
            var wet = new bool[Count];
            var queue = new Queue<int>();
            for (int i = 0; i < Count; i++)
            {
                if (!Pond(i)) continue;
                wet[i] = true;
                queue.Enqueue(i);
            }

            void Spread(int next)
            {
                if (next < 0 || wet[next] || !trenches[next] || heights[next] * 25 >= PondLevelCm) return;
                wet[next] = true;
                queue.Enqueue(next);
            }

            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int x = i % Width, z = i / Width;
                Spread(Cell(x - 1, z));
                Spread(Cell(x + 1, z));
                Spread(Cell(x, z - 1));
                Spread(Cell(x, z + 1));
            }
            return wet;
        }

        public LastGap()
        {
            for (int i = 0; i < Count; i++)
            {
                int dx = i % Width - 6, dz = i / Width - 11;
                heights[i] = Pond(i) ? 2 : 6 + Math.Max(0, 12 - dx * dx - dz * dz);
            }
        }

        // Orthogonal surface graph. A finished ditch is slower, but still crossable.
        public int TravelCost(int from, int to) => TravelCost(from, to, false);

        internal int TravelCost(int from, int to, bool climbing, bool filled = false)
        {
            if ((uint)from >= Count || (uint)to >= Count ||
                Math.Abs(from % Width - to % Width) + Math.Abs(from / Width - to / Width) != 1 ||
                (!climbing && (Wall(from) || Wall(to))) || Pond(from) || Pond(to)) return -1;
            // Water and ice lie at bank height in the one-cell weather trial.
            int Surface(int cell) => filled && cell == Gap ? heights[cell] + 3 : heights[cell];
            int rise = Math.Abs(Surface(from) - Surface(to));
            return rise > 4 && !climbing ? -1 : (Road(to) ? 10 : 24) + rise + (trenches[to] && !(filled && to == Gap) ? 18 : 0);
        }

        private int Target(int cell, Earthwork work) => heights[cell] + (work switch
        {
            Earthwork.Fill => 2,
            Earthwork.Cut => -2,
            Earthwork.Trench => -3,
            _ => throw new ArgumentOutOfRangeException(nameof(work))
        });

        public bool Plan(int cell, Earthwork work)
        {
            if ((uint)cell >= Count || Pond(cell) || Wall(cell) || Site(cell) != Plot.None ||
                cell == Entrance || pending.Exists(p => p.cell == cell)) return false;
            int target = Target(cell, work);
            // Guarantee the bypass even if neighbouring sections finish in a different
            // order. The shared approach and exit belong to both routes.
            if (Road(cell) && (cell / Width != 7 || cell % Width <= 4 || cell % Width >= 17)
                && (target < 3 || target > 7)) return false;
            if (target < MinHeight || target > MaxHeight || (work == Earthwork.Trench && trenches[cell]))
                return false;
            pending.Add((cell, work));
            return true;
        }

        internal void Publish(int cell, int height, bool trench, IWaterGround ground = null)
        {
            heights[cell] = height;
            trenches[cell] = trench;
            pondWater = null;
            Water?.SetBed(cell, height, ground);
            Revision++;
        }

        public void Cancel() => pending.Clear();

        // The map tool supplies a completion explicitly. Later the worker simulation can
        // supply the same signal. Hovering, rendering and elapsed frame time never do.
        public bool Complete(int cell)
        {
            if (Remaining == 0 || Next != cell) return false;
            var work = pending[0].work;
            Publish(cell, Target(cell, work), work == Earthwork.Trench);
            pending.RemoveAt(0);
            return true;
        }

        public Earthwork? Planned(int cell)
        {
            foreach (var item in pending)
                if (item.cell == cell) return item.work;
            return null;
        }

        public byte[] Save(bool legacyWater = false)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Id);
            writer.Write(Water == null ? 1 : legacyWater ? 2 : 3);
            writer.Write(Revision);
            for (int i = 0; i < Count; i++)
            {
                writer.Write((byte)heights[i]);
                writer.Write(trenches[i]);
            }
            writer.Write(Remaining);
            foreach (var item in pending)
            {
                writer.Write(item.cell);
                writer.Write((byte)item.work);
            }
            Water?.Write(writer, this, legacyWater);
            return stream.ToArray();
        }

        public static LastGap Load(byte[] data)
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            string id = reader.ReadString();
            int format = reader.ReadInt32();
            if (id != Id || (format < 1 || format > 3))
                throw new InvalidDataException("Unknown map or terrain format.");
            var map = new LastGap { Revision = reader.ReadInt32() };
            for (int i = 0; i < Count; i++)
            {
                int height = reader.ReadByte(), ditch = reader.ReadByte();
                if (height < MinHeight || height > MaxHeight || ditch > 1 ||
                    ((Pond(i) || Wall(i) || Site(i) != Plot.None || i == Entrance) &&
                     (height != map.Height(i) || ditch != 0)))
                    throw new InvalidDataException("Invalid terrain cell.");
                map.heights[i] = height;
                map.trenches[i] = ditch == 1;
            }
            int count = reader.ReadInt32();
            if (map.Revision < 0 || count < 0 || count > Count)
                throw new InvalidDataException("Invalid terrain state.");
            for (int i = 0; i < count; i++)
            {
                int cell = reader.ReadInt32(), work = reader.ReadByte();
                if (work > (int)Earthwork.Trench || !map.Plan(cell, (Earthwork)work))
                    throw new InvalidDataException("Invalid earthwork.");
            }
            if (format >= 2)
            {
                map.Water = new SurfaceWater(map);
                map.Water.Read(reader, format);
            }
            if (reader.BaseStream.Position != data.Length) throw new InvalidDataException("Trailing data.");
            return map;
        }
    }
}
