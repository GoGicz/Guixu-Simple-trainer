# Cheat Menu (mine.cheatmenu) 1.5.0

An in-game cheat menu for Guixu Mortal Realm, tested on game version **2.2.3**.
Press **F8** in game to open or close it.

## Install
1. Drag `mine.cheatmenu-1.5.0.zip` into the game window (or Mods > Installed > Install from file).
2. Enable the mod. The game shows its normal "this mod contains code" warning; accept it.
3. Load or start a save, press **F8**.

The DLL is already compiled in `code/`. To rebuild it yourself: install the .NET 8 SDK, then run
`dotnet build` inside `src/` (the project expects the mod to sit at `<game>/mods/mine.cheatmenu/`; otherwise add
`-p:GameBin="<path to data_Xgame_windows_x86_64>/"`).

## What it does
| Tab | Feature |
|---|---|
| Resources | Set spirit stones to an exact amount, add any amount, quick +1k / +100k / +10M, reset to 0. Refill HP and focus. |
| Cultivation | Live display of each track as `points / requirement`. Type an exact value for the **main cultivation**, **body** or **spirit** track and press Set (for example 254 of 556). Values clamp to 0..requirement. "Fill bar" and "Zero" buttons, and "Fill every bar". Set realm (stage 1, points reset, HP/focus refilled, same as the built-in console). |
| Stats | Extra "debug" bonus points for Might, Dao, Might Ward, Dao Ward, Crit, Crit Damage, Lifesteal, Status Resist, Swiftness. Shows on the character sheet and in battle. Master on/off switch and clear-all. Also percent boosts for **Insight** (study/cultivation efficiency), max HP and max focus, stored as a modifier labelled "Debug". |
| Items | Every item listed up front. Filter by category, tier and name, pick a count, give. |
| Techniques | All technique books listed up front. Show only what you can learn right now (uses the game's own rules), already learned, or everything; filter by type and name; learn at the highest layer your realm allows. |
| Life | Set your current age and your maximum lifespan to an exact number of years. The game computes lifespan from realm and bonus years; the menu adjusts the bonus years to reach your number. |
| Teleport | Every place in your world's counties, filterable. Instant, free, no time passes. |
| Sect | Shows your sect, contribution points and missed-duty strikes. Set exactly, add (negative spends), quick buttons, clear duty strikes. |
| Favor | Search people, see and set how much they like you (-350..350). |
| Cultivation | (also) **Guaranteed breakthrough** switch: your breakthrough roll always passes while on (off at every game start). Requirements and the tribulation fight still apply. |
| Stats | (also) set current HP and focus, fill to max, keep-full switch (off at every game start). |
| Resources | (also) "Back up saves" copies your save folder to a timestamped `cheatmenu_backups` folder next to it. It only copies. |
| Karma | Clear active Karma while preserving kill ledger entries, or clear kill Karma separately. Both actions ask for confirmation. |
| Crafts | Select any player craft, including Alchemy, and set its grade or aptitude independently. Changing grade clears practice for that craft. Higher grades may unlock recipes and items early. |

Karma options:

- **Clear Karma, Keep Kill Records** clears ordinary positive Karma and adds a credit for any remaining Karma. The total reaches 0 while the kill entries and their amounts remain in the tooltip. Existing reductions and Rootless sword debt are preserved.
- **Clear Kill Karma** removes kill entries and the mod credit. Other ledger entries and your character's life history are preserved.
- If an in-game action later changes kill Karma, use the first option again to recalculate the credit or the second to remove it with the kill entries.

Notes on the cultivation tab:
- The right-hand number is the game's own requirement, so it changes with realm, stage and spiritual roots.
- A character with no spiritual roots has no separate body bar: body *is* the main track, so use the main row.
- Fill the bar, then break through in the normal game way. The menu does not skip breakthrough checks.

## How it works (so you can trust it)
- Items, techniques and realm use the game's **own debug-console functions**, called the same way the console calls them.
- Stones, refill and track points are committed through the same path the console uses (clone the world, replace the player, assign the game's `_activeWorld`, flag the save as debug-used).
- If a game update renames something the mod needs, the menu shows which member is missing instead of crashing.

## Limits and warnings
- Using the menu flags the save as "debug console used". Code mods also disable achievements and use the modded-save side.
- Do not use it during a battle, a loading screen or a time-skip. The game may overwrite the change.
- Game updates can break code mods. The manifest targets 2.2.3. Compatibility should be checked after future patches.
- Stat bonuses are kept in `cheatmenu_bonuses.json` in the game's user folder (not in the save) and apply to whichever save you load. Switch them off in the Stats tab, or delete that file, and the character is vanilla again.
- Insight is added to your base Insight, so +200 means roughly triple rate; it does not scale fixed one-off rewards.
- Not included yet: god mode, time skip, setting the stage number directly, sect rank changes. Teleport skips travel events and arrival scenes on purpose.
- Problems? Look for lines starting with `[CheatMenu]` in the game log. Mod-page errors E-4001 to E-4003 are explained in the manual (chapter 40).
