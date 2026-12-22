using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using static Grimbel.Simulation.LastGap;

namespace Grimbel.Simulation
{
    // Advance only a detached board. Time is relative to the first cut admitting
    // lake water, or the last completed section for work without an inlet.
    public sealed class EarthForecast
    {
        public const int FollowTicks = 21 * SimulationTime.StepsPerSecond;
        const int WorkLimit = 60 * SimulationTime.StepsPerSecond;
        public long Start, Opening = -1, End, ReturnLost = -1;
        public bool Inlet, Incomplete, Cancelled, LongerReturn;
        public readonly HashSet<int> Sites = new(), NoAccess = new(), Wet = new();
        public readonly List<int>[] Approach = { new(), new() };
        public int[][] Returns, Before, After;
        public ConstructionSnapshot AtOpening, Result;

        static int[] Path(WorkRoutes tree, int start)
        {
            if (tree.Distance(start) == int.MaxValue) return Array.Empty<int>();
            var path = new List<int> { start };
            while (tree.Distance(start) > 0) path.Add(start = tree.Next(start));
            return path.ToArray();
        }

        static int[][] Attacks(Construction board) => new[] {
            Path(new WorkRoutes(board, false), Entrance), Path(new WorkRoutes(board, true), Entrance)
        };

        // Include cost changes even when the path still crosses the same cells.
        public static EarthForecast Run(GameSimulation copy, int id, CancellationToken stop = default)
        {
            var board = copy.Construction;
            var water = board.Water;
            var result = new EarthForecast { Start = copy.Step, Before = Attacks(board) };
            var costs = new Dictionary<int, int>();
            var home = new WorkRoutes(board, false, Construction.Home);
            var initialHome = home;
            for (int i = 0; i < board.Workers.Count; i++)
                result.Approach[i].Add(board.Workers[i].Cell);
            copy.Paused = false;
            long last = -1;
            while (!copy.Mission.Finished && copy.Step - result.Start < WorkLimit + FollowTicks)
            {
                stop.ThrowIfCancellationRequested();
                long inflow = water.Inflow;
                var step = copy.Advance(SimulationTime.StepDuration)[0];
                bool first = copy.Step == result.Start + 1;
                bool reroute = step.CompletedSections.Count > 0 || water.RoutesChanged;
                if (reroute) home = new WorkRoutes(board, false, Construction.Home);
                for (int i = 0; i < board.Workers.Count; i++)
                {
                    int cell = board.Workers[i].Cell;
                    var trail = result.Approach[i];
                    if (trail[trail.Count-1] != cell) trail.Add(cell);
                    if (home.Distance(cell) == int.MaxValue && result.ReturnLost < 0)
                        result.ReturnLost = copy.Step;
                    else if (home.Distance(cell) > initialHome.Distance(cell))
                        result.LongerReturn = true;
                }

                bool pending = false, blocked = true, built = false, opened = false;
                for (int i = 0; i < board.Sections.Count; i++)
                {
                    var part = board.Sections[i];
                    int cell = part.Order.Cell;
                    bool planned = part.Order.OrderId == id;
                    if (planned && part.State == WorkState.Cancelled) result.Cancelled = true;
                    if (part.Closed)
                    {
                        if (planned && step.CompletedSections.Contains(i))
                        {
                            built = true;
                            // Existing flow elsewhere does not mean this cut opened the lake.
                            if (water.Inflow > inflow && water.Wet(cell) &&
                                (Pond(cell-1) || Pond(cell+1) || Pond(cell-Width) || Pond(cell+Width)))
                                opened = true;
                        }
                        continue;
                    }
                    if (planned) pending = true;
                    if (part.State is WorkState.Walking or WorkState.Working or WorkState.Waiting) blocked = false;
                    if (!first && !reroute) continue;
                    var route = board.Access(i);
                    int cost = route.Distance(Construction.Home);
                    if (costs.TryGetValue(i,out int old) && old != cost) result.Sites.Add(cell);
                    costs[i] = cost;
                    if (board.Workers.All(w => route.Distance(w.Cell) == int.MaxValue))
                    {
                        result.NoAccess.Add(cell);
                        result.Sites.Add(cell);
                    }
                }
                if (built)
                {
                    last = copy.Step;
                    if (!result.Inlet)
                    {
                        result.Inlet = opened;
                        result.Opening = last;
                        result.AtOpening = board.Capture();
                    }
                }
                result.Incomplete = pending || result.Cancelled;
                if ((result.Inlet && copy.Step >= result.Opening + FollowTicks) ||
                    (!pending && (last < 0 || copy.Step >= last + FollowTicks)) ||
                    (pending && (copy.Step-result.Start >= WorkLimit || (blocked && !water.Changed && !reroute))))
                    break;
            }
            result.End = copy.Step;
            result.Result = board.Capture();
            result.After = Attacks(board);
            result.Returns = board.Workers.Select(w => Path(home,w.Cell)).ToArray();
            for (int cell = 0; cell < Count; cell++)
                if (!Pond(cell) && water.Wet(cell)) result.Wet.Add(cell);
            return result;
        }
    }
}
