using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace RustSkinToGlb;

// Rust's 2026-12-03 update replaced WorkshopSource's one-OBJ-per-mesh layout (rifle.ak\ak47_Barrel_LOD0.obj, ...)
// with one Blender-exported OBJ per item (rifle.ak\rifle-ak.obj). The old files live on as `o` objects in it,
// named after the old file (sometimes with Blender's .001 suffix), and many get a `<name>_triangulated` duplicate
// with its own vertices. The `g` / `usemtl` groups are gone.
public static partial class Program
{
    private static readonly ConcurrentDictionary<string, IReadOnlyList<string>> ObjObjectNames = new();

    // true when this is the only OBJ file the config loads from that folder, so a merged file with no object
    // named after it can stand in for it whole
    private static bool IsOnlyObjInDir(ItemConfig config, string dir) =>
        config.Meshes.Where(m => (m.ObjDirOverride ?? config.ObjDir) == dir).Select(m => m.ObjFileName).Distinct().Count() == 1;

    // the OBJ to load for a mapping and, for the merged layout, which of its objects to keep (null = the old rules)
    internal static (string Path, IReadOnlySet<string>? Objects) ResolveObj(string dir, string fileName, bool onlyObjInDir,
        string? mergedObject = null)
    {
        string path = Path.Combine(dir, fileName);
        if (File.Exists(path)) return (path, null);

        var candidates = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.obj") : Array.Empty<string>();
        if (candidates.Length != 1)
            throw new FileNotFoundException($"Could not find file '{path}' and there is no single merged OBJ in that folder to take it from.", path);
        string merged = candidates[0];

        var all = ObjObjectNames.GetOrAdd(merged, p =>
            File.ReadLines(p).Where(l => l.StartsWith("o ")).Select(l => l.Substring(2).Trim()).ToList());
        // skip the _triangulated copies, unless the object only exists in that form
        var real = all.Where(n => !(n.EndsWith("_triangulated") && all.Contains(n[..^"_triangulated".Length]))).ToList();

        if (mergedObject != null)
        {
            var wanted = mergedObject.Split('+').ToHashSet();
            var absent = wanted.Where(n => !all.Contains(n)).ToList();
            if (absent.Count > 0)
                throw new FileNotFoundException(
                    $"{Path.GetFileName(merged)} has no object {string.Join(", ", absent)} (objects: {string.Join(", ", real)}). " +
                    "Update MergedObject in ItemConfigs.", merged);
            return (merged, wanted);
        }

        string stem = Path.GetFileNameWithoutExtension(fileName);
        var suffixed = new Regex("^" + Regex.Escape(stem) + @"\.\d{3}$", RegexOptions.IgnoreCase);
        var match = real.Where(n => n.Equals(stem, StringComparison.OrdinalIgnoreCase) || suffixed.IsMatch(n)).ToHashSet();
        if (match.Count > 0) return (merged, match);
        if (onlyObjInDir) return (merged, real.ToHashSet());

        throw new FileNotFoundException(
            $"Could not find file '{path}', and {Path.GetFileName(merged)} has no object named {stem} " +
            $"(objects: {string.Join(", ", real)}). Update the mapping in ItemConfigs.", path);
    }
}
