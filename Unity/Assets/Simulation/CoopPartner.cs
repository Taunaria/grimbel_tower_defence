namespace Grimbel.Simulation
{
    // Zero values are the defaults for a newly occupied seat.
    public enum PartnerStrength { Normal, Easy, Strong }
    public enum PartnerStyle { Balanced, Build, Defend }

    public readonly struct CoopPartner
    {
        public string Name => "Pip";
        public readonly PartnerStrength Strength;
        public readonly PartnerStyle Style;

        public CoopPartner(PartnerStrength strength, PartnerStyle style)
        {
            Strength = strength;
            Style = style;
        }

        public bool Valid => (uint)Strength <= (uint)PartnerStrength.Strong &&
                             (uint)Style <= (uint)PartnerStyle.Defend;
        public int Seconds => Strength == PartnerStrength.Easy ? 15 : Strength == PartnerStrength.Normal ? 7 : 3;

        // Host only, immediately before a logical step. Derive timing from the
        // simulation clock so pauses, frame rate and loading cannot grant extra turns.
        public void Plan(GameSimulation game, string epoch)
        {
            if (!Valid || game.Paused || game.Mission == null || game.Mission.Finished ||
                game.Mission.Rules.ThawStep != 0 || (game.Step + 1) % (Seconds * SimulationTime.StepsPerSecond) != 0)
                return;

            bool Build(WorkKind kind, int cell) =>
                CoopOrders.Submit(game, epoch, CoopOrders.Partner, new CoopRequest
                {
                    Epoch = epoch, Action = WorkAction.Add, Kind = kind, Cells = new[] { cell }
                }) == OrderResult.Accepted;

            // Both expensive projects use the same starting stock. Balanced
            // leaves it available for a human first, then favours the tower.
            if (Style == PartnerStyle.Build && Build(WorkKind.Wall, LastGap.Gap)) return;
            if (Style == PartnerStyle.Balanced && Build(WorkKind.Trench, LastGap.Gap - 1)) return;
            if (Build(WorkKind.TowerUpgrade, LastGap.Tower)) return;
            if (Build(WorkKind.Trench, LastGap.Gap - 1)) return;
            Build(WorkKind.Trench, LastGap.Gap + 1);
        }
    }
}
