using Godot;
using HarmonyLib;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.Infrastructure.Modding;

namespace CheatMenu;

public static class CheatMenuMod
{
    /// <summary>Key that opens / closes the menu. F8 is not used by the base game (F7 and F9 are).</summary>
    public const Key Hotkey = Key.F8;

    [ModInitializer]
    public static void Initialize(ModCodeContext context)
    {
        try
        {
            var harmony = new Harmony(context.ModId);
            harmony.PatchAll(typeof(CheatMenuMod).Assembly);
            DebugBonuses.Install(harmony); // optional hooks; each reports its own failure instead of throwing
            BreakthroughCheat.Install(harmony);
            GD.Print($"[CheatMenu] loaded. Press {Hotkey} in game to open the menu.");
        }
        catch (Exception e)
        {
            GD.PrintErr("[CheatMenu] failed to patch the game: " + e);
            throw; // shows up as an entry error on the mod page, so you know it did not load
        }
    }
}

/// <summary>
/// GameBootstrap._Process runs every frame on the main thread and is large enough that the JIT will not inline it,
/// so a postfix here is a reliable place to poll the hotkey without needing a custom Godot node class.
/// </summary>
[HarmonyPatch(typeof(GameBootstrap), nameof(GameBootstrap._Process))]
internal static class ProcessPatch
{
    private static void Postfix(GameBootstrap __instance, double delta) => MenuController.Tick(__instance, delta);
}

internal static class MenuController
{
    private static MenuUi _ui;
    private static GameBootstrap _host;
    private static bool _keyWasDown;
    private static bool _broken;
    private static double _sinceRefresh;

    public static void Tick(GameBootstrap instance, double delta)
    {
        if (_broken) return;
        try
        {
            DebugBonuses.PlayerId = GameApi.World(instance)?.PlayerPersonId;
            GameApi.KeepFullTick(instance, delta);
            bool down = Input.IsKeyPressed(CheatMenuMod.Hotkey);
            if (down && !_keyWasDown) Toggle(instance);
            _keyWasDown = down;

            if (_ui != null && _ui.Visible)
            {
                _sinceRefresh += delta;
                if (_sinceRefresh >= 0.5)
                {
                    _sinceRefresh = 0;
                    _ui.RefreshLive();
                }
            }
        }
        catch (Exception e)
        {
            // Never let a menu bug spam errors into the game loop every frame: log once and switch the menu off.
            _broken = true;
            GD.PrintErr("[CheatMenu] disabled after an error: " + e);
        }
    }

    private static void Toggle(GameBootstrap instance)
    {
        if (_ui == null || !ReferenceEquals(_host, instance) || !_ui.IsAlive)
        {
            _ui?.Dispose();
            _host = instance;
            _ui = new MenuUi(instance);
        }
        _ui.SetVisible(!_ui.Visible);
    }
}
