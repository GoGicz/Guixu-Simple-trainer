using System.Text.Json;
using Godot;
using HarmonyLib;
using Xgame.Application.Combat;
using Xgame.Domain.Combat;

namespace CheatMenu;

/// <summary>
/// Extra stat points labelled "debug". They are added to the player's "innate" stat block every time the game builds the
/// player's combat numbers (CombatService.ToCombatant), which is the same source the character sheet and every fight use.
/// Nothing is written into the save; the values live in cheatmenu_bonuses.json in the game's user folder and apply to
/// whichever save is loaded. Switch them off (or delete the file) and the character is exactly vanilla again.
/// </summary>
public static class DebugBonuses
{
    public sealed class Def
    {
        public string Key, Label;
        public Func<GearPoints, double> Get;
        public Func<GearPoints, double, GearPoints> Add;
    }

    public static readonly Def[] All =
    {
        new() { Key = "attack",      Label = "Might",         Get = g => g.Attack,       Add = (g, v) => g with { Attack = g.Attack + v } },
        new() { Key = "spell",       Label = "Dao",           Get = g => g.Spell,        Add = (g, v) => g with { Spell = g.Spell + v } },
        new() { Key = "bodydef",     Label = "Might Ward",    Get = g => g.BodyDefense,  Add = (g, v) => g with { BodyDefense = g.BodyDefense + v } },
        new() { Key = "spelldef",    Label = "Dao Ward",      Get = g => g.SpellDefense, Add = (g, v) => g with { SpellDefense = g.SpellDefense + v } },
        new() { Key = "crit",        Label = "Crit",          Get = g => g.Crit,         Add = (g, v) => g with { Crit = g.Crit + v } },
        new() { Key = "critdamage",  Label = "Crit Damage",   Get = g => g.CritDamage,   Add = (g, v) => g with { CritDamage = g.CritDamage + v } },
        new() { Key = "lifesteal",   Label = "Lifesteal",     Get = g => g.Lifesteal,    Add = (g, v) => g with { Lifesteal = g.Lifesteal + v } },
        new() { Key = "statusresist",Label = "Status Resist", Get = g => g.StatusResist, Add = (g, v) => g with { StatusResist = g.StatusResist + v } },
        new() { Key = "swiftness",   Label = "Swiftness",     Get = g => g.Swiftness,    Add = (g, v) => g with { Swiftness = g.Swiftness + v } },
    };

    private static readonly Dictionary<string, double> Values = new();
    private static bool _enabled = true;
    private static bool _loaded;

    /// <summary>Person id of the current player (refreshed by the menu each frame). Only this person gets bonuses.</summary>
    public static volatile string PlayerId;

    /// <summary>False if the game method could not be patched; the stats tab then explains why.</summary>
    public static bool HookOk;
    public static string HookError = "";

    public const double MaxAbs = 1_000_000;

    public static bool Enabled
    {
        get { EnsureLoaded(); return _enabled; }
        set { EnsureLoaded(); _enabled = value; Save(); }
    }

    public static double Get(string key) { EnsureLoaded(); return Values.TryGetValue(key, out var v) ? v : 0; }

    public static void Set(string key, double value)
    {
        EnsureLoaded();
        value = Math.Clamp(value, -MaxAbs, MaxAbs);
        if (value == 0) Values.Remove(key); else Values[key] = value;
        Save();
    }

    public static void ClearAll() { EnsureLoaded(); Values.Clear(); Save(); }

    public static bool AnySet { get { EnsureLoaded(); return Values.Count > 0; } }

    /// <summary>Pure: the given stat block plus the configured bonuses (null input is treated as zero).</summary>
    public static GearPoints AddTo(GearPoints baseline)
    {
        var g = baseline ?? GearPoints.None;
        foreach (var d in All)
        {
            if (Values.TryGetValue(d.Key, out var v) && v != 0) g = d.Add(g, v);
        }
        return g;
    }

    public static bool Active { get { EnsureLoaded(); return _enabled && Values.Count > 0; } }

    // ------------------------------------------------------------------ persistence (best effort; never throws)

    private sealed class FileShape
    {
        public bool Enabled { get; set; } = true;
        public Dictionary<string, double> Values { get; set; } = new();
    }

    /// <summary>For tests only: store the settings here instead of the game's user folder.</summary>
    public static string PathOverride;

    private static string FilePath()
    {
        if (PathOverride != null) return PathOverride;
        try { return System.IO.Path.Combine(OS.GetUserDataDir(), "cheatmenu_bonuses.json"); }
        catch { return null; }
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            var path = FilePath();
            if (path == null || !System.IO.File.Exists(path)) return;
            var shape = JsonSerializer.Deserialize<FileShape>(System.IO.File.ReadAllText(path));
            if (shape == null) return;
            _enabled = shape.Enabled;
            foreach (var d in All)
                if (shape.Values != null && shape.Values.TryGetValue(d.Key, out var v) && v != 0 && !double.IsNaN(v) && !double.IsInfinity(v))
                    Values[d.Key] = Math.Clamp(v, -MaxAbs, MaxAbs);
        }
        catch (Exception e) { GD.PrintErr("[CheatMenu] could not read bonuses file: " + e.Message); }
    }

    private static void Save()
    {
        try
        {
            var path = FilePath();
            if (path == null) return;
            var shape = new FileShape { Enabled = _enabled, Values = new Dictionary<string, double>(Values) };
            System.IO.File.WriteAllText(path, JsonSerializer.Serialize(shape));
        }
        catch (Exception e) { GD.PrintErr("[CheatMenu] could not save bonuses file: " + e.Message); }
    }

    // ------------------------------------------------------------------ the hook

    /// <summary>Installs the postfix on CombatService.ToCombatant. Failure is reported, not thrown, so the rest of the menu still works.</summary>
    public static void Install(Harmony harmony)
    {
        try
        {
            var target = AccessTools.Method(typeof(CombatService), nameof(CombatService.ToCombatant));
            if (target == null) throw new MissingMethodException("CombatService.ToCombatant");
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(ToCombatantPatch), nameof(ToCombatantPatch.Postfix)));
            HookOk = true;
        }
        catch (Exception e)
        {
            HookOk = false;
            HookError = e.Message;
            GD.PrintErr("[CheatMenu] stat hook not installed: " + e);
        }
    }
}

public static class ToCombatantPatch
{
    public static void Postfix(ref Combatant __result)
    {
        try
        {
            if (__result == null || !DebugBonuses.Active) return;
            if (__result.PersonId == null || __result.PersonId != DebugBonuses.PlayerId) return;
            __result = __result with { InnatePoints = DebugBonuses.AddTo(__result.InnatePoints) };
        }
        catch { /* never break a fight or the character sheet over a bonus */ }
    }
}
