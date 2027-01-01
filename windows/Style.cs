using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;

// Member names match the Mac app's styles.json, so styles can be shared between the two.
enum Animal { cat, fox, bunny, bear, dog, hamster, picture }      // the shader knows them by their place in this row
// Styles are saved with these numbers, so they never change. 6 and 7 are the Mac's hero suits.
enum Pattern { solid = 0, tabby, tuxedo, patches, points, spots, belly = 8, stripe = 9, mantle = 10, piebald = 11, brows = 12 }
enum Accessory { none, collar, bow, santa }

/// What tells one pet rodent from another, all from 0 to 1. All zero is a hamster; long, pointed and with a tail is a rat.
struct Rodent
{
    public float length, snout, tail;
    /// Hamsters carry food in their cheeks. Rats and mice, the ones with a long tail, can't.
    public bool Pouches => tail < 0.2f;
    public override string ToString() => string.Join(" ", new[] { length, snout, tail }.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    public Dictionary<string, object> ToJson() => new Dictionary<string, object> { ["length"] = length, ["snout"] = snout, ["tail"] = tail };
    public static Rodent FromJson(IDictionary<string, object> d)
    {
        float N(string k) { float x = d.TryGetValue(k, out var v) && v != null ? Convert.ToSingle(v) : 0; return float.IsNaN(x) || float.IsInfinity(x) ? 0 : x; }
        return new Rodent { length = N("length"), snout = N("snout"), tail = N("tail") };
    }
}

/// Everything that makes one character look different from another. Colours are "RRGGBB".
sealed class Style
{
    public string id = Guid.NewGuid().ToString().ToUpperInvariant(), name = "Midnight";
    public Animal animal = Animal.cat;
    public Pattern pattern = Pattern.solid;
    public string fur = "050505", fur2 = "2A2A2A", eye = "E5B437", pupil = "050505";
    public float pupilSize = 0.68f, eyeSize = 1;
    public string outline = "FAFAF7";
    public float outlineWidth = 1;
    public string inner = "161616";
    public bool nose = false;
    public string accent = "E5B437";
    public Accessory accessory = Accessory.none;
    public string accessoryColor = "D8392F";
    public float chub = 1, head = 1, ears = 1, tail = 1, fluff = 1;
    public string word = "MEOW!", emoji = "\U0001F438", imageFile = null;
    public bool? pinkPaws = null;       // hamsters only; null = as in nature: bare pink feet under a pale belly, furry ones with a hint of pink on dwarf hamsters
    public Rodent? rodent = null;
    public Rodent Build { get => rodent.GetValueOrDefault(); set => rodent = value; }
    public Rodent? Kin => animal == Animal.hamster ? Build : (Rodent?)null;      // for the Animator: who moves like a rodent
    public bool BarePaws => pinkPaws ?? (pattern == Pattern.belly || pattern == Pattern.mantle || pattern == Pattern.piebald);
    public bool BareTail => fluff < 1.3f && (BarePaws || Build.tail > 0.02f);
    /// The patterns to choose from. Two of them are drawn on a rodent's body only.
    public static Pattern[] Made(Animal a) => ((Pattern[])Enum.GetValues(typeof(Pattern))).Where(p => a == Animal.hamster || p != Pattern.piebald && p != Pattern.brows).ToArray();
    public void FitPattern() { if (!Made(animal).Contains(pattern)) pattern = pattern == Pattern.piebald ? Pattern.patches : Pattern.belly; }

    public static string[] AnimalLabels => Enum.GetNames(typeof(Animal)).Select(n => Lang.L("animal." + n)).ToArray();
    public static string[] PatternLabels(Animal a) => Made(a).Select(n => Lang.L("pattern." + n)).ToArray();
    public static string[] AccessoryLabels => Enum.GetNames(typeof(Accessory)).Select(n => Lang.L("wear." + n)).ToArray();
    public static string Word(Animal a) => new[] { "MEOW!", "YIP!", "SQUEAK!", "ROAR!", "WOOF!", "SQUEAK!", "HEY!" }[(int)a];

    public static readonly Style[] Builtins = {
        new Style { id = "midnight" },
        new Style { id = "marmalade", name = "Marmalade", pattern = Pattern.tabby, fur = "F08C2E", fur2 = "B9531A", eye = "FFFFFF", pupil = "1A1210", pupilSize = 0.84f, inner = "F6B07A" },
        new Style { id = "tuxedo", name = "Tuxedo", pattern = Pattern.tuxedo, fur = "17181C", fur2 = "FBFAF6", eye = "8CCB5E", pupil = "0B0B0B", pupilSize = 0.7f, outline = "D9DCE3", inner = "E9A7A7", nose = true, accessory = Accessory.bow },
        new Style { id = "calico", name = "Calico", pattern = Pattern.patches, fur = "FBF5EA", fur2 = "E58A3A", eye = "5B9E6B", pupil = "171310", pupilSize = 0.74f, outline = "C9BBA6", inner = "F2B6AC", nose = true },
        new Style { id = "siamese", name = "Siamese", pattern = Pattern.points, fur = "EFE2CC", fur2 = "4A382F", eye = "6FB6E8", pupil = "14202B", pupilSize = 0.62f, inner = "6B5145" },
        new Style { id = "smoke", name = "Smoke", pattern = Pattern.tabby, fur = "8E97A3", fur2 = "59626F", eye = "F2D24B", pupil = "15181C", pupilSize = 0.66f, inner = "C8A3A6", nose = true, accessory = Accessory.collar, chub = 1.1f },
        new Style { id = "fox", name = "Fox", animal = Animal.fox, pattern = Pattern.tuxedo, fur = "E2642B", fur2 = "FFF6EA", eye = "2A1712", pupil = "1A0E0A", pupilSize = 0.9f, eyeSize = 0.85f, inner = "3A2019", nose = true, ears = 1.05f, tail = 1.05f, fluff = 2.6f, word = "YIP!" },
        new Style { id = "bunny", name = "Bunny", animal = Animal.bunny, fur = "FFF9F3", fur2 = "F3DCD3", eye = "3A2B2B", pupil = "241919", pupilSize = 0.9f, outline = "D9C6BF", inner = "F6B8BE", nose = true, accent = "F08CA0", word = "SQUEAK!" },
        new Style { id = "bear", name = "Bear", animal = Animal.bear, fur = "8A5A3A", fur2 = "D9B48C", eye = "20130C", pupil = "160C07", pupilSize = 0.9f, eyeSize = 0.8f, inner = "D9B48C", nose = true, chub = 1.18f, word = "ROAR!" },
        new Style { id = "puppy", name = "Puppy", animal = Animal.dog, pattern = Pattern.patches, fur = "FFF4E2", fur2 = "A86A3D", eye = "2A1B12", pupil = "1B110B", pupilSize = 0.9f, outline = "CDB79C", inner = "A86A3D", nose = true, accessory = Accessory.collar, accessoryColor = "3E8EDE", word = "WOOF!" },
        // Hamsters: `inner` also colours bare paws and the stub of a tail.
        new Style { id = "syrian", name = "Syrian", animal = Animal.hamster, pattern = Pattern.belly, fur = "E39A4B", fur2 = "FFF8EC", eye = "1C120D", pupil = "120B08", pupilSize = 0.9f, outline = "D8C3A5", inner = "F2A9A0", nose = true, accent = "F08CA0", word = "SQUEAK!" },
        new Style { id = "djungarian", name = "Djungarian", animal = Animal.hamster, pattern = Pattern.stripe, fur = "A39A92", fur2 = "3F3835", eye = "17110F", pupil = "0E0A09", pupilSize = 0.9f, inner = "EDB3AC", nose = true, accent = "F08CA0", chub = 1.06f, word = "SQUEAK!" },
        new Style { id = "pudding", name = "Pudding", animal = Animal.hamster, fur = "FBD98B", fur2 = "FFF6E0", eye = "2A1410", pupil = "1A0C0A", pupilSize = 0.9f, outline = "D9BE8C", inner = "F6B0A6", nose = true, accent = "F08CA0", chub = 1.12f, word = "SQUEAK!" },
        new Style { id = "roborovski", name = "Roborovski", animal = Animal.hamster, pattern = Pattern.brows, fur = "D2A878", fur2 = "FFFDF8", eye = "17110F", pupil = "0E0A09", pupilSize = 0.9f, outline = "D3BFA4", inner = "EDB9AE", nose = true, accent = "F08CA0", chub = 0.94f, ears = 1.12f, word = "SQUEAK!" },
        new Style { id = "piebald", name = "Piebald Syrian", animal = Animal.hamster, pattern = Pattern.piebald, fur = "3B3436", fur2 = "FFFCF6", eye = "17110F", pupil = "0E0A09", pupilSize = 0.9f, outline = "D5CCC4", inner = "EFB0A8", nose = true, accent = "F08CA0", chub = 1.04f, word = "SQUEAK!" },
        new Style { id = "fancyrat", name = "Fancy Rat", animal = Animal.hamster, pattern = Pattern.mantle, fur = "55505A", fur2 = "FDFAF5", eye = "17110F", pupil = "0E0A09", pupilSize = 0.9f, eyeSize = 0.85f, inner = "EFB0A8", nose = true, accent = "F08CA0", head = 0.9f, ears = 1.1f, word = "SQUEAK!", rodent = new Rodent { length = 0.85f, snout = 0.75f, tail = 0.85f } },
        new Style { id = "santa", name = "Santa Paws", accessory = Accessory.santa },
        new Style { id = "frog", name = "Emoji", animal = Animal.picture, word = "RIBBIT!" },
    };
    /// What people read. A style is saved with its English words, and words somebody typed are never translated.
    public string Title { get { var b = Builtins.FirstOrDefault(x => x.id == id); return b != null && b.name == name ? Lang.L("style." + id) : name; } }
    public string Says => Words.TryGetValue(word ?? "", out var k) ? Lang.L("word." + k) : word;
    static readonly Dictionary<string, string> Words = new Dictionary<string, string> { ["MEOW!"] = "meow", ["YIP!"] = "yip", ["SQUEAK!"] = "squeak", ["ROAR!"] = "roar", ["WOOF!"] = "woof", ["HEY!"] = "hey", ["RIBBIT!"] = "ribbit", ["ZAP!"] = "zap", ["FWOOSH!"] = "fwoosh", ["BRRR!"] = "brrr", ["BOOM!"] = "boom", ["POOF!"] = "poof", ["TA-DA!"] = "tada" };
    public bool IsBuiltin => Builtins.Any(b => b.id == id);
    public Style Copy() => (Style)MemberwiseClone();

    static readonly FieldInfo[] Fields = typeof(Style).GetFields(BindingFlags.Public | BindingFlags.Instance);
    /// Every setting in one string: used to compare styles and to name cached pictures.
    public string Key => string.Join("|", Fields.Select(f => Convert.ToString(f.GetValue(this), System.Globalization.CultureInfo.InvariantCulture)));

    public Dictionary<string, object> ToJson()
    {
        var d = new Dictionary<string, object>();
        foreach (var f in Fields)
        {
            var v = f.GetValue(this);
            if (v == null) continue;
            d[f.Name] = v is Pattern p ? (int)p : v is Rodent r ? r.ToJson() : v is Enum ? v.ToString() : v;
        }
        return d;
    }
    public static Style FromJson(IDictionary<string, object> d)
    {
        var s = new Style();
        foreach (var f in Fields)
        {
            if (!d.TryGetValue(f.Name, out var v) || v == null) continue;
            if (f.FieldType.IsEnum) { var e = Enum.Parse(f.FieldType, Convert.ToString(v)); if (Enum.IsDefined(f.FieldType, e)) f.SetValue(s, e); }
            else if (f.FieldType == typeof(float)) { var x = Convert.ToSingle(v); if (!float.IsNaN(x) && !float.IsInfinity(x)) f.SetValue(s, x); }
            else if (f.FieldType == typeof(Rodent?)) { if (v is IDictionary<string, object> r) s.rodent = Rodent.FromJson(r); }
            else f.SetValue(s, Convert.ChangeType(v, Nullable.GetUnderlyingType(f.FieldType) ?? f.FieldType));
        }
        return s;
    }

    static readonly Random R = new Random();
    static double In(double a, double b) => a + (b - a) * R.NextDouble();
    static T Pick<T>(params T[] l) => l[R.Next(l.Length)];
    public static Style Surprise()
    {
        var s = new Style { name = Pick(Lang.L("surprise.names").Split(',', '，', '、').Select(x => x.Trim()).Where(x => x != "").DefaultIfEmpty("Biscuit").ToArray()), animal = Pick(Animal.cat, Animal.cat, Animal.cat, Animal.fox, Animal.bunny, Animal.bear, Animal.dog, Animal.hamster) };
        s.word = Word(s.animal); s.pattern = Pick(Made(s.animal));
        if (s.animal == Animal.hamster) s.rodent = new Rodent { length = (float)In(0, 1), snout = (float)In(0, 1), tail = R.Next(2) == 0 ? 0 : (float)In(0.3, 1) };
        double h = In(0, 1); bool dark = R.Next(2) == 0;
        s.fur = Hsb(h, In(0.15, 0.7), dark ? In(0.1, 0.35) : In(0.75, 1));
        s.fur2 = Hsb(h + In(-0.08, 0.08), In(0.2, 0.7), dark ? In(0.6, 1) : In(0.3, 0.6));
        s.eye = Hsb(h + 0.5, 0.65, 0.95); s.pupil = "101010"; s.pupilSize = (float)In(0.6, 0.85);
        s.inner = Hsb(0.98, 0.3, 0.92); s.nose = R.Next(2) == 0; s.accent = s.eye;
        s.accessory = (Accessory)R.Next(4); s.accessoryColor = Hsb(h + 0.35, 0.75, 0.85);
        s.chub = (float)In(0.88, 1.22); s.head = (float)In(0.9, 1.15); s.ears = (float)In(0.8, 1.25); s.tail = (float)In(0.7, 1.2);
        s.fluff = s.animal == Animal.fox ? 2.4f : (float)In(0.9, 1.9);
        return s;
    }
    static string Hsb(double h, double s, double b)
    {
        h = (h - Math.Floor(h)) * 6;
        double F(double n) { double k = (n + h) % 6; return b - b * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Hex((int)Math.Round(F(5) * 255), (int)Math.Round(F(3) * 255), (int)Math.Round(F(1) * 255));
    }
    public static string Hex(int r, int g, int b) => $"{r:X2}{g:X2}{b:X2}";
    public static Color Rgb(string hex, double alpha = 1)
    {
        int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v);
        return Color.FromArgb((int)(Math.Max(0, Math.Min(1, alpha)) * 255), v >> 16 & 255, v >> 8 & 255, v & 255);
    }
    public static V4 Vec(string hex) { var c = Rgb(hex); return new V4(c.R / 255f, c.G / 255f, c.B / 255f, 1); }
}
