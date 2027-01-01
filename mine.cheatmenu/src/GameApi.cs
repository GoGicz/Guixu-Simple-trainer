using System.Reflection;
using HarmonyLib;
using Xgame.Application.Characters;
using Xgame.Application.Contracts;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace CheatMenu;

/// <summary>
/// Everything that touches the running game. Two rules keep this safe:
///  1. Items / techniques / realm go through the game's OWN debug-console methods (GiveDebugItem, LearnDebugArt,
///     SetDebugRealm...), called by reflection, so they behave exactly like the built-in console.
///  2. Our own edits (stones, refill, bar points) follow the same commit path the console uses:
///     clone the world, replace the player via ReplacePlayer, then assign GameBootstrap._activeWorld through its
///     property setter (which runs the game's reconcile/commit logic), then mark DebugConsoleUsed.
/// If a game update renames any of these private members, Problems() reports it instead of crashing.
/// </summary>
internal static class GameApi
{
    public const string Main = Edits.Main;
    public const string Body = Edits.Body;
    public const string Spirit = Edits.Spirit;
    public const int StoneCap = Edits.StoneCap;

    private static readonly Type Boot = typeof(GameBootstrap);
    private static readonly PropertyInfo WorldProp = AccessTools.Property(Boot, "_activeWorld");
    private static readonly FieldInfo WorldField = AccessTools.Field(Boot, "_activeWorldValue");
    private static readonly FieldInfo ContentField = AccessTools.Field(Boot, "_content");
    private static readonly MethodInfo ReplacePlayer = AccessTools.Method(Boot, "ReplacePlayer");
    private static readonly MethodInfo MarkUsed = AccessTools.Method(Boot, "MarkDebugConsoleUsed");
    private static readonly MethodInfo FindItems = AccessTools.Method(Boot, "FindDebugItems");
    private static readonly MethodInfo GiveItem = AccessTools.Method(Boot, "GiveDebugItem");
    private static readonly MethodInfo FindArts = AccessTools.Method(Boot, "FindDebugArts");
    private static readonly MethodInfo LearnArt = AccessTools.Method(Boot, "LearnDebugArt");
    private static readonly MethodInfo FindRealms = AccessTools.Method(Boot, "FindDebugRealms");
    private static readonly MethodInfo SetRealm = AccessTools.Method(Boot, "SetDebugRealm");
    private static readonly MethodInfo PlacePlayer = AccessTools.Method(Boot, "PlacePlayerForDiagnostics");
    private static readonly MethodInfo SetViewed = AccessTools.Method(Boot, "SetViewedLocationForDiagnostics");

    /// <summary>Names of game members this mod needs but could not find (empty = all good).</summary>
    public static List<string> Problems()
    {
        var missing = new List<string>();
        void Check(object member, string name) { if (member == null) missing.Add(name); }
        Check(WorldProp, "GameBootstrap._activeWorld");
        Check(WorldField, "GameBootstrap._activeWorldValue");
        Check(ContentField, "GameBootstrap._content");
        Check(ReplacePlayer, "GameBootstrap.ReplacePlayer");
        Check(MarkUsed, "GameBootstrap.MarkDebugConsoleUsed");
        Check(FindItems, "GameBootstrap.FindDebugItems");
        Check(GiveItem, "GameBootstrap.GiveDebugItem");
        Check(FindArts, "GameBootstrap.FindDebugArts");
        Check(LearnArt, "GameBootstrap.LearnDebugArt");
        Check(FindRealms, "GameBootstrap.FindDebugRealms");
        Check(SetRealm, "GameBootstrap.SetDebugRealm");
        Check(PlacePlayer, "GameBootstrap.PlacePlayerForDiagnostics");
        Check(SetViewed, "GameBootstrap.SetViewedLocationForDiagnostics");
        return missing;
    }

    // ---------------------------------------------------------------- reading

    public static WorldSnapshot World(GameBootstrap g) => (WorldSnapshot)WorldField.GetValue(g);

    public static IContentCatalog Content(GameBootstrap g) => (IContentCatalog)ContentField.GetValue(g);

    public static WorldCharacter Player(GameBootstrap g) => World(g)?.PlayerCharacter;

    /// <summary>Required points shown as the right-hand number ("254 / 556"). int.MaxValue means "no limit / capped".</summary>
    public static int Required(WorldCharacter p, IContentCatalog c, string track) => Edits.Required(p, c.CultivationModel, track);

    /// <summary>The Body bar only exists for characters who have spiritual roots; rootless characters use Body as their main track.</summary>
    public static bool HasBar(WorldCharacter p, string track) => TrackBarRules.KeepsBar(p, track);

    public static bool BodyIsMain(WorldCharacter p) => TrackBarRules.BodyIsRealm(p);

    public static string StageText(IContentCatalog c, string realm, int stage)
    {
        try { return UiText.T(c.CultivationModel.DescribeStage(realm, stage), ""); }
        catch { return $"{realm} {stage}"; }
    }

    // ---------------------------------------------------------------- committing

    /// <summary>Applies an edit to the player through the game's own commit path. Throws InvalidOperationException with a readable message on failure.</summary>
    private static void Edit(GameBootstrap g, Func<WorldCharacter, IContentCatalog, WorldCharacter> edit)
    {
        var world = World(g);
        var player = world?.PlayerCharacter;
        if (world == null || player == null) throw new InvalidOperationException("No game in progress (load or start a save first).");
        var content = Content(g) ?? throw new InvalidOperationException("Game content is not loaded yet.");

        var edited = edit(player, content);
        var next = (WorldSnapshot)Invoke(ReplacePlayer, null, world, edited);
        WorldProp.SetValue(g, next);
        Invoke(MarkUsed, g);
    }

    public static int SetCraftGrade(GameBootstrap g, string craftId, long value)
    {
        Edit(g, (player, content) => Edits.WithCraftGrade(player, content.CraftModel, craftId, value));
        return Player(g).Crafts?.TierOf(craftId) ?? 0;
    }

    public static int SetCraftAptitude(GameBootstrap g, string craftId, long value)
    {
        Edit(g, (player, content) => Edits.WithCraftAptitude(player, content.CraftModel, craftId, value));
        return CraftAptitudeRules.Of(Player(g), craftId);
    }

    public static int ClearKarma(GameBootstrap g)
    {
        var date = World(g)?.CurrentDate ?? throw new InvalidOperationException("No game in progress.");
        Edit(g, (player, _) => Edits.WithKarmaCleared(player, date));
        return Player(g).Karma;
    }

    public static int ClearKillKarma(GameBootstrap g)
    {
        Edit(g, (player, _) => Edits.WithKillKarmaCleared(player));
        return Player(g).Karma;
    }

    private static object Invoke(MethodInfo m, object target, params object[] args)
    {
        try { return m.Invoke(target, args); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            // keep the original stack trace of the game's exception
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw; // unreachable
        }
    }

    // ---------------------------------------------------------------- our own cheats

    public static void SetStones(GameBootstrap g, long value) => Edit(g, (p, c) => Edits.WithStones(p, value));

    public static void AddStones(GameBootstrap g, long delta) => Edit(g, (p, c) => Edits.WithAddedStones(p, delta));

    public static void Refill(GameBootstrap g) => Edit(g, (p, c) => Edits.WithRefill(p));

    /// <summary>Sets the points on one track to an exact value, clamped to 0..required. Returns the value applied.</summary>
    public static int SetPoints(GameBootstrap g, string track, long value)
    {
        int applied = 0;
        Edit(g, (p, c) =>
        {
            var result = Edits.WithPoints(p, c.CultivationModel, track, value);
            applied = result.applied;
            return result.person;
        });
        return applied;
    }

    /// <summary>Fills a track's bar to its requirement. Returns false if the bar has no finite requirement.</summary>
    public static bool FillPoints(GameBootstrap g, string track)
    {
        var p = Player(g) ?? throw new InvalidOperationException("No game in progress (load or start a save first).");
        int required = Required(p, Content(g), track);
        if (required == int.MaxValue) return false;
        SetPoints(g, track, required);
        return true;
    }

    // ---------------------------------------------------------------- the game's own console functions

    public static List<DebugConsoleEntry> SearchItems(GameBootstrap g, string query) => Search(FindItems, g, query);
    public static List<DebugConsoleEntry> SearchArts(GameBootstrap g, string query) => Search(FindArts, g, query);

    public static List<DebugConsoleEntry> SearchRealms(GameBootstrap g, string query)
    {
        var found = Search(FindRealms, g, query);
        if (found.Count > 0) return found;
        // Fallback: list every realm from the cultivation model if the console search needs a non-empty query.
        var model = Content(g)?.CultivationModel;
        if (model?.Realms == null) return found;
        foreach (var realm in model.Realms)
            found.Add(new DebugConsoleEntry(realm.Id, UiText.T(model.DescribeStage(realm.Id, 1), ""), "realm"));
        return found;
    }

    private static List<DebugConsoleEntry> Search(MethodInfo method, GameBootstrap g, string query)
    {
        var result = Invoke(method, g, query ?? "") as IEnumerable<DebugConsoleEntry>;
        return result == null ? new List<DebugConsoleEntry>() : result.ToList();
    }

    public static (bool ok, string message) Give(GameBootstrap g, string itemId, int count)
        => Console(GiveItem, g, itemId, count);

    public static (bool ok, string message) Learn(GameBootstrap g, string artOrBookId)
        => Console(LearnArt, g, artOrBookId);

    public static (bool ok, string message) ChangeRealm(GameBootstrap g, string realmId)
        => Console(SetRealm, g, realmId);

    private static (bool ok, string message) Console(MethodInfo method, GameBootstrap g, params object[] args)
    {
        var r = (DebugConsoleResult)Invoke(method, g, args);
        if (r.Ok) Invoke(MarkUsed, g); // same as the console: using it flags the save, so achievements stay off
        return (r.Ok, r.Message?.ToString() ?? "");
    }

    // ================================================================ v1.1

    /// <summary>Applies a whole-world edit through the same commit path (assign _activeWorld, flag the save).</summary>
    private static void EditWorld(GameBootstrap g, Func<WorldSnapshot, WorldSnapshot> edit)
    {
        var world = World(g);
        if (world?.PlayerCharacter == null) throw new InvalidOperationException("No game in progress (load or start a save first).");
        WorldProp.SetValue(g, edit(world));
        Invoke(MarkUsed, g);
    }

    public static void MarkUsedNow(GameBootstrap g) => Invoke(MarkUsed, g);

    /// <summary>The player's numbers as the character sheet computes them (includes any debug bonuses).</summary>
    public static CharacterAttributeView Attributes(GameBootstrap g)
    {
        var p = Player(g);
        var c = Content(g);
        return p == null || c == null ? null : CharacterAttributes.Of(p, c);
    }

    public static int DebugPct(GameBootstrap g, string stat) => Player(g) is { } p ? Edits.DebugPctOf(p, stat) : 0;

    public static void SetDebugPct(GameBootstrap g, string stat, long pct)
    {
        var now = World(g)?.CurrentDate ?? throw new InvalidOperationException("No game in progress.");
        Edit(g, (p, c) => Edits.WithDebugPct(p, stat, pct, now));
    }

    public static string SectName(GameBootstrap g) => Edits.PlayerOrganization(World(g))?.Name;

    public static int Contribution(GameBootstrap g) => Edits.Contribution(World(g));

    public static int SetContribution(GameBootstrap g, long value)
    {
        int applied = 0;
        EditWorld(g, w => { var r = Edits.WithContribution(w, value); applied = r.applied; return r.world; });
        return applied;
    }

    public static int AddContribution(GameBootstrap g, long delta) => SetContribution(g, (long)Contribution(g) + delta);

    public static int DutyStrikes(GameBootstrap g) => World(g)?.SectStanding?.DutyMissStreak ?? 0;

    public static void ClearDutyStrikes(GameBootstrap g) => EditWorld(g, Edits.WithClearedDutyStrikes);

    /// <summary>People who have a favor record toward the player: (id, display name, affinity value).</summary>
    public static List<(string id, string name, int value)> FavorList(GameBootstrap g)
    {
        var w = World(g);
        var list = new List<(string, string, int)>();
        if (w?.Relations == null) return list;
        var names = new Dictionary<string, string>();
        if (w.Characters != null)
            foreach (var ch in w.Characters)
                if (ch?.PersonId != null) names[ch.PersonId] = UiText.T(ch.Profile?.Name ?? ch.PersonId, "");
        foreach (var r in w.Relations)
        {
            if (r?.State == null || r.State.ToId != w.PlayerPersonId) continue;
            names.TryGetValue(r.State.FromId, out var name);
            list.Add((r.State.FromId, name ?? r.State.FromId, r.State.AffinityValue));
        }
        return list;
    }

    public static int SetFavor(GameBootstrap g, string npcId, long value)
    {
        int applied = 0;
        EditWorld(g, w => { var r = Edits.WithFavor(w, npcId, value); applied = r.applied; return r.world; });
        return applied;
    }

    /// <summary>
    /// Copies the game's save folder(s) to a timestamped folder next to them (…/cheatmenu_backups/yyyyMMdd-HHmmss/).
    /// It only reads the saves and writes new files elsewhere, so it cannot damage anything. Returns where it went.
    /// </summary>
    public static string BackupSaves(GameBootstrap g)
    {
        var dirs = new List<string>();
        foreach (var field in new[] { "_saveRepository", "_moddedLocal", "_localSaveRepository", "_moddedSaveRepository", "_vanillaSaveRepository" })
        {
            var repo = AccessTools.Field(Boot, field)?.GetValue(g);
            var dir = repo == null ? null : AccessTools.Field(repo.GetType(), "_saveDirectory")?.GetValue(repo) as string;
            if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir) && !dirs.Contains(dir)) dirs.Add(dir);
        }
        // A folder nested inside another listed folder (modded saves live in a "mods" subfolder) is already covered by its parent.
        string Norm(string d) => System.IO.Path.GetFullPath(d).TrimEnd('/', '\\') + System.IO.Path.DirectorySeparatorChar;
        dirs = dirs.Where(d => !dirs.Any(o => o != d && Norm(d).StartsWith(Norm(o), StringComparison.OrdinalIgnoreCase))).ToList();
        if (dirs.Count == 0) throw new InvalidOperationException("Could not locate the save folder.");

        long total = 0;
        foreach (var d in dirs)
            foreach (var f in System.IO.Directory.EnumerateFiles(d, "*", System.IO.SearchOption.AllDirectories))
                total += new System.IO.FileInfo(f).Length;
        if (total > 1_500_000_000L) throw new InvalidOperationException($"Saves are {total / 1_000_000:N0} MB - too big for a quick backup, copy the folder by hand.");

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string first = null;
        int i = 0;
        foreach (var d in dirs)
        {
            var parent = System.IO.Directory.GetParent(d.TrimEnd('/', '\\'))?.FullName ?? d;
            var target = System.IO.Path.Combine(parent, "cheatmenu_backups", stamp, dirs.Count > 1 ? $"saves{++i}" : "saves");
            CopyDir(d, target);
            first ??= System.IO.Path.GetDirectoryName(target);
        }
        return first;
    }

    private static void CopyDir(string from, string to)
    {
        System.IO.Directory.CreateDirectory(to);
        foreach (var f in System.IO.Directory.GetFiles(from))
            System.IO.File.Copy(f, System.IO.Path.Combine(to, System.IO.Path.GetFileName(f)), false);
        foreach (var d in System.IO.Directory.GetDirectories(from))
            CopyDir(d, System.IO.Path.Combine(to, System.IO.Path.GetFileName(d)));
    }

    // ================================================================ v1.2

    public static int Age(GameBootstrap g) => Player(g)?.AgeYears ?? 0;

    public static int Lifespan(GameBootstrap g)
    {
        var p = Player(g); var c = Content(g); var w = World(g);
        return p == null || c == null || w == null ? 0 : Edits.Lifespan(p, c.CultivationModel, w.WorldSeed);
    }

    public static void SetAge(GameBootstrap g, long years) => Edit(g, (p, c) => Edits.WithAge(p, years));

    /// <summary>Returns the lifespan actually reached.</summary>
    public static int SetLifespan(GameBootstrap g, long years)
    {
        int seed = World(g)?.WorldSeed ?? throw new InvalidOperationException("No game in progress.");
        int applied = 0;
        Edit(g, (p, c) => { var r = Edits.WithLifespan(p, c.CultivationModel, seed, years); applied = r.applied; return r.person; });
        return applied;
    }

    public static string LocationName(GameBootstrap g, string id)
    {
        var maps = Content(g)?.CountyMaps;
        if (maps != null)
            foreach (var m in maps)
                if (m?.Locations != null)
                    foreach (var l in m.Locations)
                        if (l.Id == id) return UiText.T(l.DisplayName ?? id, "");
        return id;
    }

    public static string CurrentLocation(GameBootstrap g) => World(g)?.PlayerLocationId;

    /// <summary>Every location in the counties of the current world: (id, name, county, type).</summary>
    public static List<(string id, string name, string county, string type)> Locations(GameBootstrap g)
    {
        var list = new List<(string, string, string, string)>();
        var w = World(g); var maps = Content(g)?.CountyMaps;
        if (w == null || maps == null) return list;
        var counties = w.CountyIds != null ? new HashSet<string>(w.CountyIds) : null;
        foreach (var m in maps)
        {
            if (m?.Locations == null) continue;
            if (counties != null && counties.Count > 0 && !counties.Contains(m.CountyId)) continue;
            var county = UiText.T(m.DisplayName ?? m.CountyId ?? "", "");
            foreach (var l in m.Locations)
                if (!string.IsNullOrEmpty(l.Id)) list.Add((l.Id, UiText.T(l.DisplayName ?? l.Id, ""), county, l.Type ?? ""));
        }
        return list;
    }

    /// <summary>Instant teleport with no cost and no time passing: the game's own "place player" step, then the map view follows.</summary>
    public static void Teleport(GameBootstrap g, string locationId)
    {
        if (string.IsNullOrEmpty(locationId)) throw new InvalidOperationException("Pick a destination first.");
        if (World(g)?.PlayerCharacter == null) throw new InvalidOperationException("No game in progress (load or start a save first).");
        Invoke(PlacePlayer, g, locationId);
        Invoke(SetViewed, g, locationId);
        Invoke(MarkUsed, g);
    }

    // ================================================================ v1.3

    /// <summary>Every technique book with its status for the current character (learnable now / already known / refused and why), plus standalone arts.</summary>
    public static List<Edits.BookStatus> Books(GameBootstrap g)
    {
        var list = new List<Edits.BookStatus>();
        var p = Player(g); var c = Content(g);
        if (p == null || c?.MethodBooks == null) return list;
        foreach (var b in c.MethodBooks.All)
            {
                var st = Edits.StatusOf(p, c.CultivationModel, c.MethodBooks, b, UiText.T(b.Title ?? b.Id, ""));
                list.Add(st with { Reason = UiText.T(st.Reason ?? "", "") });
            }
        if (c.CombatMethods != null)
            foreach (var m in c.CombatMethods)
                if (!m.InBook)
                    list.Add(new Edits.BookStatus(m.Id, UiText.T(m.DisplayName ?? m.Id, ""), "standalone art", false, false, 0, "not checked here - the game decides when you press Learn"));
        return list;
    }

    /// <summary>Current and maximum HP / focus exactly as the character sheet shows them.</summary>
    public static (int vit, int vitCap, int foc, int focCap) Vitals(GameBootstrap g)
    {
        var v = Attributes(g);
        if (v == null) return (0, 0, 0, 0);
        return (v.Vitality, (int)Math.Round(v.VitalityCap?.Value ?? 0), v.Focus, (int)Math.Round(v.FocusCap?.Value ?? 0));
    }

    public static void SetVitals(GameBootstrap g, long? vitality, long? focus)
    {
        var (vit, vitCap, foc, focCap) = Vitals(g);
        if (vitCap <= 0) throw new InvalidOperationException("Could not read your maximum HP yet.");
        Edit(g, (p, c) => Edits.WithVitals(p, vitality, focus, vitCap, focCap, vit, foc));
    }

    public static void SetVitalsToMax(GameBootstrap g) => Edit(g, (p, c) => Edits.WithRefill(p));

    public static bool KeepFull;
    private static double _keepFullClock;

    /// <summary>Called every frame; when the switch is on, tops HP and focus up about once a second if either is below maximum.</summary>
    public static void KeepFullTick(GameBootstrap g, double delta)
    {
        if (!KeepFull) return;
        _keepFullClock += delta;
        if (_keepFullClock < 1.0) return;
        _keepFullClock = 0;
        var (vit, vitCap, foc, focCap) = Vitals(g);
        if (vitCap > 0 && (vit < vitCap || foc < focCap)) SetVitalsToMax(g);
    }
}
