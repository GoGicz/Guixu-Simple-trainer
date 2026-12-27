using Godot;
using HarmonyLib;
using Xgame.Application.Cultivation;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;

namespace CheatMenu;

/// <summary>
/// "Guaranteed breakthrough": while the switch is on, the success chance of YOUR breakthrough attempt is forced to 100%.
/// The game rolls 0..99 and succeeds when the roll is below BreakthroughRules.FinalChance (normally capped at 95), so 100 always passes.
/// Scope is deliberately narrow: the flag is only raised for the duration of the game's player-side
/// CultivationService.AttemptBreakthrough / PreviewBreakthrough calls, so NPC breakthroughs keep their normal odds.
/// It does NOT remove requirements (full bar, experience, elements, injuries...) and does not touch the tribulation fight itself.
/// The switch is not saved: it is off every time the game starts.
/// </summary>
public static class BreakthroughCheat
{
    public static volatile bool Enabled;
    public static bool HookOk;
    public static string HookError = "";

    [ThreadStatic] private static bool _inPlayerCall;

    public static bool Forcing => Enabled && _inPlayerCall;

    public static void Install(Harmony harmony)
    {
        try
        {
            var attempt = AccessTools.Method(typeof(CultivationService), "AttemptBreakthrough") ?? throw new MissingMethodException("CultivationService.AttemptBreakthrough");
            var preview = AccessTools.Method(typeof(CultivationService), "PreviewBreakthrough") ?? throw new MissingMethodException("CultivationService.PreviewBreakthrough");
            var chance = AccessTools.Method(typeof(BreakthroughRules), "FinalChance") ?? throw new MissingMethodException("BreakthroughRules.FinalChance");
            harmony.Patch(attempt, prefix: new HarmonyMethod(typeof(BreakthroughPatches), nameof(BreakthroughPatches.AttemptPrefix)),
                                   finalizer: new HarmonyMethod(typeof(BreakthroughPatches), nameof(BreakthroughPatches.Finalizer)));
            harmony.Patch(preview, prefix: new HarmonyMethod(typeof(BreakthroughPatches), nameof(BreakthroughPatches.PreviewPrefix)),
                                   finalizer: new HarmonyMethod(typeof(BreakthroughPatches), nameof(BreakthroughPatches.Finalizer)));
            harmony.Patch(chance, postfix: new HarmonyMethod(typeof(BreakthroughPatches), nameof(BreakthroughPatches.ChancePostfix)));
            HookOk = true;
        }
        catch (Exception e)
        {
            HookOk = false;
            HookError = e.Message;
            GD.PrintErr("[CheatMenu] breakthrough hook not installed: " + e);
        }
    }

    internal static void Enter(bool playerSide) { _inPlayerCall = playerSide; }
    internal static void Leave() { _inPlayerCall = false; }
}

public static class BreakthroughPatches
{
    public static void AttemptPrefix() { try { BreakthroughCheat.Enter(true); } catch { } }

    // PreviewBreakthrough(world, content, forced, personId): personId null = the player.
    public static void PreviewPrefix(WorldSnapshot world, string personId)
    {
        try { BreakthroughCheat.Enter(personId == null || (world != null && personId == world.PlayerPersonId)); } catch { }
    }

    // void finalizer: always runs, never changes the exception the game would have thrown.
    public static void Finalizer() { try { BreakthroughCheat.Leave(); } catch { } }

    public static void ChancePostfix(ref int __result)
    {
        try { if (BreakthroughCheat.Forcing) __result = 100; } catch { }
    }
}
