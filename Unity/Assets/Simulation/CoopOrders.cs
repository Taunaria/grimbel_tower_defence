using System;
using System.Linq;

namespace Grimbel.Simulation
{
    // Only intentions cross from the guest. The host supplies identity, costs, IDs and step.
    [Serializable]
    public sealed class CoopRequest
    {
        public string Epoch;
        public string Tool;
        public int Measure, TerrainRevision;
        public WorkAction Action;
        public WorkKind Kind;
        public int[] Cells;
        public int OrderId;
    }

    // A projection may cancel a reservation. It must never mutate the live terrain.
    public interface ICoopTerrain : ISlopeOrders
    {
        ITerrainOrders Prediction();
        OrderResult Reserve(CoopRequest request, int id, int village, out WorkCommand[] orders, out string focus);
    }

    public enum OrderResult { Accepted, Occupied, Insufficient, NotOwner, Invalid, Stale, ReadOnly, Changed }

    [Flags]
    public enum CoopSeat { None = 0, Host = 1, Guest = 2, Partner = 4 }

    public static class CoopOrders
    {
        public const string Host = "Gastgeber", Guest = "Gast", Partner = "KI";

        // The host binds the authenticated seat to its stock and worker. No village ID comes from a request.
        public const CoopSeat DefaultAllies = CoopSeat.Guest | CoopSeat.Partner;
        public static int Village(CoopSeat allies, string author)
        {
            var seat = author switch
            {
                Host => CoopSeat.Host, Guest => CoopSeat.Guest, Partner => CoopSeat.Partner, _ => CoopSeat.None
            };
            return (allies & seat) != 0 ? 1 : 0;
        }

        // Include all previously committed inputs for the next step without moving a worker.
        public static ConstructionSnapshot Project(SimulationSnapshot state, ICoopTerrain terrain = null)
        {
            if (state.Pending.Length == 0 || state.Mission?.Rules?.ThawStep is > 0) return state.Construction;
            var board = Construction.Restore(state.Construction, earth: terrain?.Prediction());
            foreach (var command in state.Pending) board.Apply(command.Work);
            return board.Capture();
        }

        public static string Owner(SimulationSnapshot state, int id) =>
            state.RuleVersion == HomeVillage.Rules ? Host :
            state.Mission.Commands.Concat(state.Pending).FirstOrDefault(c =>
                c.Work.Action == WorkAction.Add && c.Work.OrderId == id).Author;

        public static OrderResult Submit(GameSimulation game, string epoch, string author, CoopRequest request)
        {
            if (game.IsHome && author != Host) return OrderResult.ReadOnly;
            if (request == null || (author != Host && author != Guest && author != Partner) ||
                (!game.IsHome && (game.Mission == null || game.Mission.Rules.ThawStep != 0 || game.Mission.Finished)))
                return OrderResult.Invalid;
            if (request.Epoch != epoch) return OrderResult.Stale;
            var state = game.Capture();
            var terrain = game.Construction.Earth as ICoopTerrain;
            var board = Project(state, terrain);
            int sequence = state.Pending.Length;
            int village = Village(game.Allies, author);
            void Schedule(WorkCommand work, string focus = null)
            {
                work.Village = village;
                game.Schedule(new PlanCommand
                {
                    Step = state.Step + 1, Order = sequence++, Author = author, Focus = focus,
                    Settlement = board.Separate ? "Dorf " + (village + 1) : "Dorf", Work = work
                });
            }

            // Existing orders remain author-controlled even when the economy is shared.
            if (request.Action != WorkAction.Add)
            {
                if (request.Action == WorkAction.Dismantle && terrain != null)
                {
                    var support = board.Sections.FirstOrDefault(s => s.Order.OrderId == request.OrderId &&
                        s.Order.Kind == WorkKind.Support && !s.Removed && s.State == WorkState.Done);
                    if (support == null || game.Construction.Loaded(support)) return OrderResult.Invalid;
                    if (Owner(state,request.OrderId) != author) return OrderResult.NotOwner;
                    Schedule(new WorkCommand { OrderId=request.OrderId, Action=request.Action });
                    return OrderResult.Accepted;
                }
                if (request.Action is not (WorkAction.Cancel or WorkAction.Pause or WorkAction.Resume or WorkAction.Prioritize)
                    || !board.Sections.Any(s => s.Order.OrderId == request.OrderId && !s.Closed))
                    return OrderResult.Invalid;
                if (Owner(state, request.OrderId) != author) return OrderResult.NotOwner;
                Schedule(new WorkCommand { OrderId = request.OrderId, Action = request.Action,
                    Priority = 2 + (state.Mission?.Commands.Length ?? board.Sections.Max(s => s.Order.Priority)) + sequence,
                    Urgent = request.Action == WorkAction.Prioritize });
                if (request.Action == WorkAction.Cancel) terrain?.Cancel(request.OrderId);
                return OrderResult.Accepted;
            }

            var cells = request.Cells;
            if (cells == null || cells.Length == 0 || cells.Length > LastGap.Count ||
                cells.Any(c => (uint)c >= LastGap.Count) || cells.Distinct().Count() != cells.Length) return OrderResult.Invalid;

            // Check the whole stroke before scheduling any section. Cancelled IDs stay retired.
            int id = 1 + board.Sections.Select(s => s.Order.OrderId).DefaultIfEmpty().Max();
            if (terrain != null && request.Kind is WorkKind.Terrain or WorkKind.Trench or WorkKind.Support)
            {
                if (request.Kind == WorkKind.Support)
                {
                    if (cells.Length != 2) return OrderResult.Invalid;
                    var support = Slopes.Support(id,cells[0],cells[1]);
                    if (!support.IsValid(true)) return OrderResult.Invalid;
                    if (board.Sections.Any(s => s.Order.Kind == WorkKind.Support && !s.Removed && !s.Remnant &&
                        s.State != WorkState.Cancelled && cells.Contains(s.Order.Cell) && cells.Contains(s.Order.Foot)))
                        return OrderResult.Occupied;
                    if (board.Stock(village).Stone < Slopes.Stone) return OrderResult.Insufficient;
                    support.ReserveOnAdd = true;
                    Schedule(support);
                    return OrderResult.Accepted;
                }

                if (cells.Any(cell => !WorkCommand.Build(id,WorkKind.Trench,cell).IsValid()))
                    return OrderResult.Invalid;
                var result = terrain.Reserve(request,id,village,out var sections,out var focus);
                if (result != OrderResult.Accepted) return result;
                foreach (var section in sections) Schedule(section,focus);
                return result;
            }
            if (request.Kind is not (WorkKind.Wall or WorkKind.TowerUpgrade or WorkKind.Trench))
                return OrderResult.Invalid;
            var orders = cells.Select(cell => WorkCommand.Build(id, request.Kind, cell)).ToArray();
            var free = board.Stock(village);
            for (int i = 0; i < orders.Length; i++)
            {
                var order = orders[i];
                if (!order.IsValid() || !(game.IsHome ? HomeVillage.Allows(order) : LastGapMission.Allows(order))) return OrderResult.Invalid;
                if (board.Sections.Any(s => s.State != WorkState.Cancelled && s.Order.Cell == order.Cell))
                    return OrderResult.Occupied;
                free -= order.Cost;
                if (!free.Valid) return OrderResult.Insufficient;
                orders[i].ReserveOnAdd = true;
            }
            foreach (var order in orders) Schedule(order);
            return OrderResult.Accepted;
        }
    }
}
