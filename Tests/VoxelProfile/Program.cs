using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml.Linq;
using Grimbel.Map;

static void Check(bool success, string detail)
{
    if (!success) throw new Exception(detail);
}

var native = GtdVoxelProfile.L5;
var comparison = GtdVoxelProfile.QuarterMetre;
// Example authoring assignments. SFDI is a terrain material payload. A
// matching byte count cannot give another content layer a GTD importer.
var examples = new[] {
    (VoxelUse.Terrain, "SFDI", true),
    (VoxelUse.Earthworks, "SFDI", true),
    (VoxelUse.Building, "SFDI", false),
    (VoxelUse.Field, "SFDI", false),
    (VoxelUse.Water, "SFDI", false)
};
foreach (var (use, schema, accepted) in examples)
    Check(native.CanImport(use, schema, 1, 8, 1) == accepted, use.ToString());
Check(!native.CanImport(VoxelUse.Terrain, "U064", 1, 8, 1), "unknown schema of same width");
Check(!native.CanImport(VoxelUse.Terrain, "SFDI", 2, 8, 1), "schema version");
Check(!native.CanImport(VoxelUse.Terrain, "SFDI", 1, 4, 1), "schema width");
Check(!native.CanImport(VoxelUse.Terrain, "SFDI", 1, 8, 2), "unsupported factor");
Check(comparison.ColumnsPerMetre == 4 && comparison.Factors.SequenceEqual(new[]{1,2,4,8,16}), "comparison grid");
foreach (int factor in comparison.Factors)
    Check(!comparison.CanImport(VoxelUse.Terrain, "SFDI", 1, 8, factor), "comparison was enabled");
Check(native.TileKey(-48, -1) == (-1,-1) && native.TileKey(-49, 0) == (-2,0) &&
      native.TileKey(0, 47) == (0,0) && native.TileKey(48, 0) == (1,0), "signed tile seams");

// Read the existing export via the exact same preflight as the mission.
var original = native.LoadTerrain(args[0]);
foreach (int x in new[]{-1,0})
foreach (int z in new[]{-1,0})
{
    var tile = original.ReadOriginalTile((x,z));
    Check(tile[0,31,0] == 0x13f800000UL && tile[0,32,0] == 0, $"old tile {x},{z}");
}

// Modify independent export copies and refresh the marker digest so that the
// reader exercises metadata compatibility even when transport integrity is OK.
string copy = args[1];
foreach (string path in Directory.GetFiles(args[0], "*", SearchOption.AllDirectories))
{
    string dest = Path.Combine(copy, Path.GetRelativePath(args[0], path));
    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
    File.Copy(path, dest);
}
string markerPath = Path.Combine(copy, "export.xml");
var marker = XElement.Load(markerPath);
string generation = Path.Combine(copy, (string)marker.Attribute("generation")!);
native.LoadTerrain(copy);
foreach (var (file, element, attribute, value) in new[] {
    ("level/level.xml", "landscape", "codec", "U064"),
    ("level/level.xml", "landscape", "codecVersion", "2"),
    ("level/level.xml", "level", "version", "2"),
    ("level/level.xml", "layout", "version", "2"),
    ("level/level.xml", "layout", "verticalMeters", "0.5"),
    ("level/level.xml", "layout", "offsetZ", "-1"),
    ("level/level.xml", "layout", "originX", "0"),
    ("level/level.xml", "tile", "x", "2"),
    ("project.xml", "project", "coordinates", "xyz-z-up-feet"),
    ("level/level.xml", "level", "voxel", "0.25"),
    ("project.xml", "project", "voxel", "0.25"),
    ("project.xml", "project", "snap", "0.5"),
    ("project.xml", "project", "profile", "gtd-quarter-metre")
})
{
    string path = Path.Combine(generation, file);
    var baseline = File.ReadAllBytes(path);
    var root = XElement.Load(path);
    root.DescendantsAndSelf(element).First().SetAttributeValue(attribute, value);
    root.Save(path);
    var changedMarker = new XElement(marker);
    changedMarker.SetAttributeValue(file == "project.xml" ? "projectHash" : "levelHash",
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant());
    changedMarker.Save(markerPath);
    try
    {
        native.LoadTerrain(copy);
    }
    catch (InvalidDataException)
    {
        File.WriteAllBytes(path, baseline);
        continue;
    }
    throw new Exception($"Accepted {file}/{element} {attribute}={value}");
}
Console.WriteLine("GTD profile passed: five uses, schema and factor checks, tile seams, four legacy tiles and incompatible exports.");
