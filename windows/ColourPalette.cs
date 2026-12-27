using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Per-user palette; each picker edits its own draft until confirmation.
sealed class ColourPalette
{
    public int version = 1;
    public string[] custom = new string[16];
    public string[] recent = new string[0];
    public static string FilePath => Path.Combine(Store.Folder, "colours.json");
    public static ColourPalette Load()
    {
        if (!File.Exists(FilePath)) return new ColourPalette();
        if (new FileInfo(FilePath).Length > 32768) throw new InvalidDataException("Palette is too large");
        var palette = new JavaScriptSerializer().Deserialize<ColourPalette>(File.ReadAllText(FilePath));
        if (palette == null || palette.version != 1 || palette.custom == null || palette.custom.Length != 16 || palette.recent == null || palette.recent.Length > 8)
            throw new InvalidDataException("Invalid palette");
        if (palette.custom.Any(c => c != null && !ColourMath.TryHex(c, out _)) || palette.recent.Any(c => !ColourMath.TryHex(c, out _)))
            throw new InvalidDataException("Invalid palette colour");
        palette.custom = palette.custom.Select(Normalize).ToArray();
        palette.recent = palette.recent.Select(Normalize).Distinct().ToArray();
        return palette;
    }
    static string Normalize(string value) { if (value == null) return null; ColourMath.TryHex(value, out var colour); return ColourMath.Hex(colour); }
    public void Save(string chosen)
    {
        var committed = new ColourPalette { custom = (string[])custom.Clone(), recent = new[] { chosen }.Concat(recent).Distinct().Take(8).ToArray() };
        Store.Write("colours.json", committed);
    }
}
