#if GTD_G7 || GTD_V5
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using taunaria.mathtoad.core.mathematics;
using taunaria.voxelnexus.storage.iff;
using VoxelLab.Content;

namespace Grimbel.Map
{
    // These capabilities refer to VoxelLab import. The existing game simulations
    // for buildings and water do not imply an importer for either data set.
    internal enum VoxelUse { Terrain, Building, Earthworks, Field, Water }

    internal sealed class GtdVoxelProfile
    {
        public static readonly GtdVoxelProfile L5 = new("full-cells", 3, true, 1);
        public static readonly GtdVoxelProfile QuarterMetre = new("gtd-quarter-metre", 4, false, 1, 2, 4, 8, 16);

        public readonly string Id;
        public const string Version = "1";
        public const string SchemaId = "SFDI";
        public const ushort SchemaVersion = 1;
        public const int SchemaBytes = sizeof(ulong);
        public readonly bool Enabled;
        public readonly IReadOnlyList<int> Factors;
        public readonly int ColumnsPerMetre;
        public const int LayersPerMetre = 4;
        public const int SnapMetres = 1;

        public readonly size3 TileSize;
        public readonly int3 Origin;
        public readonly size3 ViewSize;

        GtdVoxelProfile(string id, int columnsPerMetre, bool enabled, params int[] factors)
        {
            Id = id;
            Enabled = enabled;
            Factors = Array.AsReadOnly(factors);
            ColumnsPerMetre = columnsPerMetre;
            int edge = 16 * columnsPerMetre;
            TileSize = new size3(edge, 128, edge);
            Origin = new int3(-edge, 0, -edge);
            ViewSize = new size3(2 * edge, 128, 2 * edge);
        }

        // World cells are addressed at their lower corner, X/Z horizontal, Y up.
        public (int x, int z) TileKey(int worldX, int worldZ)
        {
            int edge = 16 * ColumnsPerMetre;
            int Index(int cell) => cell / edge - (cell % edge < 0 ? 1 : 0);
            return (Index(worldX), Index(worldZ));
        }

        public bool CanImport(VoxelUse use, string schema, int version, int bytes, int factor)
        {
            return Enabled && (use == VoxelUse.Terrain || use == VoxelUse.Earthworks) &&
                schema == SchemaId && version == SchemaVersion && bytes == SchemaBytes && Factors.Contains(factor);
        }

        bool MatchesGrid(Grid grid) => grid.VoxelMeters == 1d / ColumnsPerMetre &&
            grid.SnapMeters == SnapMetres;

        // VLB checks the codec, target and content closure while loading into its
        // own level. Only return the level after checking the GTD adapter contract.
        public Level<ulong> LoadTerrain(string path, Func<InvalidDataException> profileError = null)
        {
            if (!CanImport(VoxelUse.Terrain, SchemaId, SchemaVersion, SchemaBytes, 1))
                throw new InvalidDataException($"Disabled GTD terrain profile {Id}.");

            var codec = new VoxelCodec<ulong>(SchemaId, SchemaVersion, SchemaBytes,
                (writer, value) => writer.Write(value), reader => reader.ReadUInt64());
            var target = new ContentTarget("gtd", "1", "OSXPlayer", "6000.3.21f1", "builtin");
            var export = RuntimeExport<ulong>.Load(Path.GetFullPath(path), "gtd", target, codec);
            var project = export.Project;
            var level = export.Level;
            var layout = level.Layout;
            if (project.ProfileId != Id || project.Version != Version || !MatchesGrid(project.Grid) ||
                level.Profile.LevelId != "L5" || level.Profile.LevelVersion != "1" || !MatchesGrid(level.Profile.Grid) ||
                layout.ProfileId != Id || layout.ProfileVersion != Version || layout.VerticalMeters != 1d / LayersPerMetre ||
                !layout.TileSize.Equals(TileSize) || !layout.Origin.Equals(Origin) ||
                !layout.Offset.Equals(default(int3)) || !layout.ViewSize.Equals(ViewSize))
                throw profileError?.Invoke() ?? new InvalidDataException($"Incompatible GTD terrain profile. Expected L5/1, {Id}/{Version}.");
            return level;
        }
    }
}
#endif
