using System;
using System.Linq;

namespace Grimbel.Simulation
{
    // Only intentions cross from the guest. The host supplies identity, costs, IDs and step.
    [Serializable]
    public sealed class CoopRequest
    {
        public string Epoch;
        public WorkAction Action;
        public WorkKind Kind;
        public int[] Cells;
        public int OrderId;
    }

    public enum OrderResult { Accepted, Occupied, Insufficient, NotOwner, Invalid, Stale, ReadOnly }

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
        public static ConstructionSnapshot Project(SimulationSnapshot state)
        {
            if (state.Pending.Length == 0 || state.Mission?.Rules?.ThawStep is > 0) return state.Construction;
            var board = Construction.Restore(state.Construction);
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
            var board = Project(state);
            int sequence = state.Pending.Length;
            int village = Village(game.Allies, author);
            void Schedule(WorkCommand work)
            {
                work.Village = village;
                game.Schedule(new PlanCommand
                {
                    Step = state.Step + 1, Order = sequence++, Author = author,
                    Settlement = board.Separate ? "Dorf " + (village + 1) : "Dorf", Work = work
                });
            }

            // Existing orders remain author-controlled even when the economy is shared.
            if (request.Action != WorkAction.Add)
            {
                if (request.Action is not (WorkAction.Cancel or WorkAction.Pause or WorkAction.Resume or WorkAction.Prioritize)
                    || !board.Sections.Any(s => s.Order.OrderId == request.OrderId && !s.Closed))
                    return OrderResult.Invalid;
                if (Owner(state, request.OrderId) != author) return OrderResult.NotOwner;
                Schedule(new WorkCommand { OrderId = request.OrderId, Action = request.Action,
                    Priority = 2 + (state.Mission?.Commands.Length ?? board.Sections.Max(s => s.Order.Priority)) + sequence,
                    Urgent = request.Action == WorkAction.Prioritize });
                return OrderResult.Accepted;
            }

            var cells = request.Cells;
            if (request.Kind is not (WorkKind.Wall or WorkKind.TowerUpgrade or WorkKind.Trench) ||
                cells == null || cells.Length == 0 || cells.Length > LastGap.Count ||
                cells.Distinct().Count() != cells.Length) return OrderResult.Invalid;

            // Check the whole stroke before scheduling any section. Cancelled IDs stay retired.
            int id = 1 + board.Sections.Select(s => s.Order.OrderId).DefaultIfEmpty().Max();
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
