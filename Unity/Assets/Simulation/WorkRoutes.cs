using System;
using System.Collections.Generic;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    // One reverse shortest-path tree per section, shared by both workers until access changes.
    internal sealed class WorkRoutes
    {
        private static readonly int[] Directions = { -Width, -1, 1, Width };
        private readonly int[] distance = new int[Count];
        private readonly int[] next = new int[Count];
        public int Distance(int cell) => distance[cell];
        public int Next(int cell) => next[cell];

        public WorkRoutes(Construction board, WorkCommand order)
        {
            Array.Fill(distance, int.MaxValue);
            int site = order.Cell;
            if (board.Closed(site)) return;

            // Stand on the workshop side. Finishing the section must not cut off the return.
            var queue = new SortedSet<(int cost, int cell)>();
            if (order.Kind == WorkKind.Delivery)
                queue.Add((0, site));
            else
            {
                var safe = ReachableFromHome(board, site);
                foreach (int d in Directions)
                {
                    int spot = site + d;
                    if (board.TravelCost(spot, site) >= 0 && safe[spot])
                        queue.Add((0, spot));
                }
            }

            foreach (var start in queue) distance[start.cell] = 0;
            while (queue.Count > 0)
            {
                var entry = queue.Min;
                queue.Remove(entry);
                var (cost, cell) = entry;
                foreach (int d in Directions)
                {
                    int from = cell + d;
                    int edge = board.ExitCost(from, cell);
                    if (edge < 0 || distance[from] <= cost + edge) continue;
                    queue.Remove((distance[from], from));
                    distance[from] = cost + edge;
                    next[from] = cell;
                    queue.Add((distance[from], from));
                }
            }
        }

        private static bool[] ReachableFromHome(Construction board, int site)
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
                    if (to == site || board.TravelCost(cell, to) < 0 || reached[to]) continue;
                    reached[to] = true;
                    queue.Enqueue(to);
                }
            }
            return reached;
        }
    }
}
