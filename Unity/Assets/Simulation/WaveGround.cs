using System;
using System.Collections.Generic;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    // Small independent training ground for KAM-C. Full maps supply their own IWaveMap.
    public sealed class WaveGround : IWaveMap
    {
        public string Version => "wave-ground-1";
        public int Goal => LastGap.Goal;
        public LastGap Terrain { get; }
        readonly HashSet<int> sealedCells = new();
        readonly Dictionary<(Raider,int), (WorkRoutes tree, Func<int,int,int> cost)> cache = new();
        int revision;

        public WaveGround(LastGap terrain) => Terrain = terrain;

        public int Entrance(Approach side) => side switch
        {
            Approach.West => LastGap.Entrance,
            Approach.South => Cell(4, 2),
            Approach.North => Cell(15, 14),
            Approach.East => Cell(20, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(side))
        };

        public bool Closed(int cell) => sealedCells.Contains(cell);

        public void Close(int cell, bool value)
        {
            if ((uint)cell >= Count || cell == Goal) throw new ArgumentOutOfRangeException(nameof(cell));
            if (value ? sealedCells.Add(cell) : sealedCells.Remove(cell)) cache.Clear();
        }

        int Cost(Raider role, int from, int to)
        {
            if ((uint)from >= Count || (uint)to >= Count || Closed(from) || Closed(to) ||
                Math.Abs(from % Width - to % Width) + Math.Abs(from / Width - to / Width) != 1)
                return -1;
            if (Pond(from) || Pond(to))
            {
                if (role != Raider.Newt || Wall(from) || Wall(to)) return -1;
                // The pond surface is at bank height minus roughly half a metre.
                int bank = Pond(from) ? to : from;
                return !Pond(bank) && Terrain.Height(bank) > 6 ? -1 : 5;
            }
            int cost = Terrain.TravelCost(from, to, role == Raider.Climber);
            if (cost < 0) return -1;
            return (cost + 1) / 2 + (Wall(to) ? 5 : 0);
        }

        public (int cell, int ticks) Next(Raider role, int from, int destination, int previous)
        {
            if ((uint)from >= Count || (uint)destination >= Count || from == destination) return (-1, 0);
            if (revision != Terrain.Revision)
            {
                cache.Clear();
                revision = Terrain.Revision;
            }
            if (!cache.TryGetValue((role, destination), out var routes))
            {
                int Price(int a, int b) => Cost(role, a, b);
                routes = (new WorkRoutes(destination, Price), Price);
                cache.Add((role, destination), routes);
            }
            if (routes.tree.Distance(from) == int.MaxValue) return (-1, 0);
            int next = routes.tree.Next(from, previous, routes.cost);
            return (next, routes.cost(from, next));
        }
    }
}
