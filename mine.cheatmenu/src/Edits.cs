using Xgame.Application.Characters;
using Xgame.Application.World;
using System.Linq;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.Society;
using Xgame.Domain.World;

namespace CheatMenu;

/// <summary>
/// Pure character edits: (character, model) in, new character out. No game instance, no Godot, so they can be
/// tested on their own. GameApi feeds them through the game's commit path.
/// </summary>
public static class Edits
{
    public const string Main = "main";
    public const string Body = "body";
    public const string Spirit = "spirit";
    public const int StoneCap = 2_000_000_000;

    public static WorldCharacter WithCraftGrade(WorldCharacter player, CraftModelDefinition model, string craftId, long value)
    {
        RequirePlayerCraft(model, craftId);
        int grade = (int)Math.Clamp(value, 0, model.MaxTier);
        var crafts = player.Crafts ?? CraftState.Empty;
        if (crafts.TierOf(craftId) == grade) return player;

        var tiers = new Dictionary<string, int>(crafts.Tiers ?? new Dictionary<string, int>(), StringComparer.Ordinal);
        var practice = new Dictionary<string, int>(crafts.Practice ?? new Dictionary<string, int>(), StringComparer.Ordinal);
        var remainders = new Dictionary<string, double>(crafts.PracticeRemainders ?? new Dictionary<string, double>(), StringComparer.Ordinal);
        tiers[craftId] = grade;
        practice.Remove(craftId);
        remainders.Remove(craftId);
        return player with { Crafts = crafts with { Tiers = tiers, Practice = practice, PracticeRemainders = remainders } };
    }

    public static WorldCharacter WithCraftAptitude(WorldCharacter player, CraftModelDefinition model, string craftId, long value)
    {
        RequirePlayerCraft(model, craftId);
        int aptitude = (int)Math.Clamp(value, 0, CraftAptitudeRules.Max);
        var aptitudes = new Dictionary<string, int>(player.Profile.CraftAptitudes, StringComparer.Ordinal)
        {
            [craftId] = aptitude
        };
        return player with { Profile = player.Profile with { CraftAptitudes = aptitudes } };
    }

    private static void RequirePlayerCraft(CraftModelDefinition model, string craftId)
    {
        if (model.Find(craftId)?.IsPlayerCraft != true)
            throw new InvalidOperationException("Choose a player craft.");
    }

    private const string KarmaCreditSource = "Cheat Menu: kill karma credit";

    public static WorldCharacter WithKarmaCleared(WorldCharacter player, WorldDate date)
    {
        var entries = new List<KarmaEntry>();
        foreach (var entry in player.KarmaLedger)
        {
            if (IsKarmaCredit(entry)) continue;
            if (IsKillKarma(entry) || entry.Amount <= 0)
                entries.Add(entry);
            else if (entry.SwordBorne > 0)
                entries.Add(entry.PaidDown(0));
        }

        // Keep the original kill amounts visible in the game's tooltip.
        int remaining = entries.Sum(entry => entry.Amount);
        if (remaining > 0)
            entries.Add(KarmaEntry.Charge(player.PersonId, KarmaCreditSource, -remaining, date));

        return player with { KarmaEntries = entries.Count == 0 ? null : entries.ToArray() };
    }

    public static WorldCharacter WithKillKarmaCleared(WorldCharacter player)
    {
        var entries = player.KarmaLedger.Where(entry => !IsKillKarma(entry) && !IsKarmaCredit(entry)).ToArray();
        return player with { KarmaEntries = entries.Length == 0 ? null : entries };
    }

    private static bool IsKarmaCredit(KarmaEntry entry) =>
        entry.Amount < 0 && string.IsNullOrEmpty(entry.Toward) && entry.Source == KarmaCreditSource;

    // Normal kills can be settleable, and story kills can lack a target ID.
    private static bool IsKillKarma(KarmaEntry entry) =>
        entry.Indelible || entry.Source?.Contains('杀') == true ||
        entry.Source?.StartsWith("夺舍", StringComparison.Ordinal) == true;

    /// <summary>Clamps to 0..required. required == int.MaxValue means "no finite requirement".</summary>
    public static int Cap(long value, int required)
    {
        if (value < 0) value = 0;
        if (required != int.MaxValue && value > required) value = required;
        if (value > int.MaxValue) value = int.MaxValue;
        return (int)value;
    }

    public static int Required(WorldCharacter p, CultivationModelDefinition model, string track)
    {
        if (track == Main) return CultivationDemand.RequiredFor(p, model);
        var bar = TrackBarRules.Of(p, track, model);
        return TrackBarRules.RequiredFor(bar, p, model);
    }

    /// <summary>Exact points on one track, clamped to 0..requirement ("254 / 556").</summary>
    public static (WorldCharacter person, int applied) WithPoints(WorldCharacter p, CultivationModelDefinition model, string track, long value)
    {
        if (track == Main)
        {
            int applied = Cap(value, CultivationDemand.RequiredFor(p, model));
            return (p with { CultivationPoints = applied }, applied);
        }

        if (!TrackBarRules.KeepsBar(p, track))
            throw new InvalidOperationException(track == Body
                ? "This character has no separate body bar (body is merged into the main track - use the main one)."
                : "This character has no separate bar for that track.");

        var bar = TrackBarRules.Of(p, track, model);
        int required = TrackBarRules.RequiredFor(bar, p, model);
        var set = bar with { Points = Cap(value, required), Remainder = 0.0 };
        set = TrackBarRules.Clamp(set, p, model);
        return (TrackBarRules.With(p, track, set), set.Points);
    }

    public static WorldCharacter WithStones(WorldCharacter p, long value)
        => p with { SpiritStones = (int)Math.Clamp(value, 0, StoneCap) };

    public static WorldCharacter WithAddedStones(WorldCharacter p, long delta)
        => WithStones(p, (long)p.SpiritStones + delta);

    /// <summary>Full HP and focus: the game's own convention (its realm console does the same) is Vitals = null.</summary>
    public static WorldCharacter WithRefill(WorldCharacter p) => p with { Vitals = null };

    // ------------------------------------------------------------------ v1.1: debug modifiers (Insight %, Vitality %, Focus %)

    /// <summary>Label shown by the game next to bonuses added by this menu.</summary>
    public const string DebugSource = "Debug";
    public const int MaxDebugPct = 10_000;

    public static readonly string[] DebugPctStats =
    {
        CharacterModifiers.InsightPct,
        CharacterModifiers.VitalityCapPct,
        CharacterModifiers.FocusCapPct,
    };

    /// <summary>Current debug percentage for one stat (0 if none).</summary>
    public static int DebugPctOf(WorldCharacter p, string stat)
    {
        int sum = 0;
        if (p.TimedModifiers == null) return 0;
        foreach (var t in p.TimedModifiers)
            if (t != null && t.Source == DebugSource && t.Effect != null && t.Effect.Stat == stat) sum += t.Effect.AmountPct;
        return sum;
    }

    /// <summary>
    /// Replaces this menu's own bonus for a stat (never touches the game's or other mods' modifiers). Percent 0 removes it.
    /// The entry expires thousands of years from now, so it behaves as permanent until you reset it.
    /// </summary>
    public static WorldCharacter WithDebugPct(WorldCharacter p, string stat, long pct, WorldDate now)
    {
        if (Array.IndexOf(DebugPctStats, stat) < 0) throw new InvalidOperationException("Unknown stat: " + stat);
        int amount = (int)Math.Clamp(pct, -90, MaxDebugPct);
        var list = new List<TimedModifier>();
        if (p.TimedModifiers != null)
            foreach (var t in p.TimedModifiers)
                if (!(t != null && t.Source == DebugSource && t.Effect != null && t.Effect.Stat == stat)) list.Add(t);
        if (amount != 0)
            list.Add(new TimedModifier(new CharacterModifier(stat, amount), new WorldDate(now.Year + 5000, now.Month, now.Day), null, 0, DebugSource));
        return p with { TimedModifiers = list };
    }

    // ------------------------------------------------------------------ v1.1: sect contribution and standing

    public const int ContributionCap = 100_000_000;

    /// <summary>The sect the player belongs to, or null.</summary>
    public static OrganizationState PlayerOrganization(WorldSnapshot w)
    {
        if (w?.Organizations == null) return null;
        var id = w.SectStanding?.OrganizationId;
        if (!string.IsNullOrEmpty(id))
            foreach (var o in w.Organizations) if (o.Id == id) return o;
        var player = w.PlayerCharacter;
        if (player == null) return null;
        foreach (var o in w.Organizations)
            if (o.Kind != MembershipTags.ClanKind && MembershipTags.IsMemberOf(player, w.Organizations, o.Id)) return o;
        return null;
    }

    public static int Contribution(WorldSnapshot w) => PlayerOrganization(w) is { } o ? ContributionExchangeService.BalanceOf(o, w.PlayerPersonId) : 0;

    /// <summary>Sets the player's contribution points to an exact value (0..cap), using the game's own ledger function.</summary>
    public static (WorldSnapshot world, int applied) WithContribution(WorldSnapshot w, long target)
    {
        var org = PlayerOrganization(w) ?? throw new InvalidOperationException("You are not in a sect.");
        int applied = (int)Math.Clamp(target, 0, ContributionCap);
        int delta = applied - ContributionExchangeService.BalanceOf(org, w.PlayerPersonId);
        if (delta == 0) return (w, applied);
        var note = new ContributionNote(w.PlayerPersonId, w.CurrentDate, "debug", "Cheat menu");
        var updated = ContributionExchangeService.Post(org, w.PlayerPersonId, delta, note);
        var orgs = w.Organizations.Select(o => o.Id == org.Id ? updated : o).ToList();
        return (w with { Organizations = orgs }, applied);
    }

    /// <summary>Clears missed-duty strikes and marks this month's duty as done.</summary>
    public static WorldSnapshot WithClearedDutyStrikes(WorldSnapshot w)
    {
        var s = w.SectStanding ?? throw new InvalidOperationException("You are not in a sect.");
        return w with { SectStanding = s with { DutyMissStreak = 0, DutySatisfied = true } };
    }

    // ------------------------------------------------------------------ v1.1: favor (how an NPC feels about the player)

    public const int FavorMin = -350, FavorMax = 350;

    /// <summary>The NPC-toward-player relation, or null.</summary>
    public static WorldRelation FavorRelation(WorldSnapshot w, string npcId)
    {
        if (w?.Relations == null) return null;
        foreach (var r in w.Relations)
            if (r?.State != null && r.State.FromId == npcId && r.State.ToId == w.PlayerPersonId) return r;
        return null;
    }

    /// <summary>Moves an NPC's affinity toward you to an exact value using the game's own ledger entry (so tiers stay consistent).</summary>
    public static (WorldSnapshot world, int applied) WithFavor(WorldSnapshot w, string npcId, long target)
    {
        var rel = FavorRelation(w, npcId) ?? throw new InvalidOperationException("No relation record with that person.");
        int applied = (int)Math.Clamp(target, FavorMin, FavorMax);
        int delta = applied - rel.State.AffinityValue;
        if (delta == 0) return (w, applied);
        var entry = new RelationLedgerEntry("debug:" + w.CurrentDate.TotalDays, RelationAxis.Affinity, delta, LedgerWeight.Light, "debug", w.CurrentDate, "debug");
        var updated = rel.Apply(entry);
        var list = w.Relations.Select(r => ReferenceEquals(r, rel) ? updated : r).ToList();
        var next = w with { Relations = list };
        return (next, updated.State.AffinityValue);
    }

    // ------------------------------------------------------------------ v1.2: age and maximum lifespan

    public const int MaxAge = 100_000;

    public static WorldCharacter WithAge(WorldCharacter p, long years)
        => p with { AgeYears = (int)Math.Clamp(years, 0, MaxAge) };

    /// <summary>The maximum lifespan exactly as the game computes it (realm + innate factor + bonus years, scaled by difficulty).</summary>
    public static int Lifespan(WorldCharacter p, CultivationModelDefinition model, int worldSeed) => LifespanModel.Of(p, model, worldSeed);

    /// <summary>
    /// Makes the maximum lifespan equal to the target by shifting only the ledger's bonus years (the game's own formula does the rest).
    /// Sources already in the ledger are left alone. Returns the lifespan actually reached (it can differ if the game's formula rounds or has a floor).
    /// </summary>
    public static (WorldCharacter person, int applied) WithLifespan(WorldCharacter p, CultivationModelDefinition model, int worldSeed, long target)
    {
        int want = (int)Math.Clamp(target, 1, MaxAge);
        var person = p;
        long bonus = p.LongevityBonusYears;
        for (int i = 0; i < 4; i++)
        {
            int current = LifespanModel.Of(person, model, worldSeed);
            if (current == want) break;
            bonus = Math.Clamp(bonus + (want - current), -1_000_000, 1_000_000);
            person = person with { Longevity = new LongevityLedger(p.LongevitySourceIds, (int)bonus) };
        }
        return (person, LifespanModel.Of(person, model, worldSeed));
    }

    // ------------------------------------------------------------------ v1.3: current HP / focus

    /// <summary>
    /// Sets current vitality and/or focus (null = leave that one as it is) clamped to 0..cap. Vitality never goes below 1 so the character is not killed by a typo.
    /// Caps come from the character sheet, so they include gear and modifiers.
    /// </summary>
    public static WorldCharacter WithVitals(WorldCharacter p, long? vitality, long? focus, int vitalityCap, int focusCap, int currentVitality, int currentFocus)
    {
        int v = vitality.HasValue ? (int)Math.Clamp(vitality.Value, 1, Math.Max(1, vitalityCap)) : currentVitality;
        int f = focus.HasValue ? (int)Math.Clamp(focus.Value, 0, Math.Max(0, focusCap)) : currentFocus;
        return p with { Vitals = new VitalsState(v, f) };
    }

    // ------------------------------------------------------------------ v1.3: which technique books can this character learn right now

    public sealed record BookStatus(string Id, string Title, string Class, bool Known, bool Learnable, int Layer, string Reason);

    /// <summary>Uses the game's own rules on a throw-away copy (nothing is committed): the same Grant call the built-in console makes.</summary>
    public static BookStatus StatusOf(WorldCharacter p, CultivationModelDefinition model, MethodBookCatalogDefinition catalog, MethodBookDefinition book, string title)
    {
        bool known = BookLearning.IsKnown(p, book.Id);
        if (known) return new BookStatus(book.Id, title, book.Class ?? "", true, false, BookLearning.LayerOf(p, book.Id), "already learned");
        try
        {
            int rank = model.RealmRankOf(p.Realm);
            int layer = Math.Max(1, BookLearning.LayerCeiling(p, catalog, book, rank, 0));
            var r = BookLearning.Grant(p, catalog, book, layer, 0);
            return new BookStatus(book.Id, title, book.Class ?? "", false, r.Accepted, layer, r.Accepted ? "" : (r.Reason ?? ""));
        }
        catch (Exception e) { return new BookStatus(book.Id, title, book.Class ?? "", false, false, 0, e.Message); }
    }
}
