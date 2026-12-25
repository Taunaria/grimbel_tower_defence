using System;
using System.Collections.Generic;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    // Reverse shortest-path tree shared by units with the same goal and movement rules.
    internal sealed class WorkRoutes
    {
        private static readonly int[] Directions = { -Width, -1, 1, Width };
        private readonly int[] distance = new int[Count];
        private readonly int[] next = new int[Count];
        public int Distance(int cell) => distance[cell];
        public int Next(int cell) => next[cell];

        public int Next(int cell, int prior, Func<int,int,int> price)
        {
            if (prior >= 0 && prior < Count && distance[prior] != int.MaxValue)
            {
                int cost = price(cell, prior);
                if (cost >= 0 && distance[prior] + cost == distance[cell]) return prior;
            }
            return next[cell];
        }

        public WorkRoutes(Construction board, bool climbing, int destination = Goal)
        {
            Build(new SortedSet<(int, int)> { (0, destination) }, climbing ? board.ClimbCost : board.ExitCost);
        }

        internal WorkRoutes(int destination, Func<int,int,int> price)
        {
            Build(new SortedSet<(int, int)> { (0, destination) }, price);
        }

        public WorkRoutes(Construction board, WorkCommand order)
        {
            int site = order.Cell;
            if (board.Closed(site) || order.Kind == WorkKind.Delivery && board.Flooded(site))
            {
                Array.Fill(distance, int.MaxValue);
                return;
            }

            // Stand on the workshop side. Finishing the section must not cut off the return.
            var queue = new SortedSet<(int cost, int cell)>();
            if (order.Kind == WorkKind.Delivery)
                queue.Add((0, site));
            else
            {
                var safe = ReachableFromHome(board, site, board.AtRisk(order));
                foreach (int d in Directions)
                {
                    int spot = site + d;
                    if (board.CanWorkFrom(spot, site) && safe[spot])
                        queue.Add((0, spot));
                }
            }

            Build(queue, board.ExitCost);
        }

        private void Build(SortedSet<(int cost, int cell)> queue, Func<int, int, int> travelCost)
        {
            Array.Fill(distance, int.MaxValue);
            foreach (var start in queue) distance[start.cell] = 0;
            while (queue.Count > 0)
            {
                var entry = queue.Min;
                queue.Remove(entry);
                var (cost, cell) = entry;
                foreach (int d in Directions)
                {
                    int from = cell + d;
                    int edge = travelCost(from, cell);
                    if (edge < 0 || distance[from] <= cost + edge) continue;
                    queue.Remove((distance[from], from));
                    distance[from] = cost + edge;
                    next[from] = cell;
                    queue.Add((distance[from], from));
                }
            }
        }

        private static bool[] ReachableFromHome(Construction board, int site, bool[] basin)
        {
            var reached = new bool[Count];
            var queue = new Queue<int>();
            reached[Construction.Home] = true;
            queue.Enqueue(Construction.Home);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                foreach (int d in Directions)
                {
                    int to = cell + d;
                    if (to == site || board.TravelCost(cell, to) < 0 || reached[to] || basin?[to] == true) continue;
                    reached[to] = true;
                    queue.Enqueue(to);
                }
            }
            return reached;
        }
    }
}
