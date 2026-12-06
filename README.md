**Guixu-Simple-trainer**

Simple trainer menu for guixu mortal realm which has these options:

- **modify your stats**
- **modify cultivation progress and efficiency**
- **Item spawner**
- **Favor modifier**
- **sect contribution point and sect reputation modifier**
- **Back up your save**
- **cheat in more money**
- **and more**
- **Techniques | Search by id or name, learn at the highest layer your realm allows.**

## **How to use:**

**built against game version "0.14.2".**

**Press **F8** in game to open or close it.**

## How it works (so you can trust it)
- Items, techniques and realm use the game's **own debug-console functions**, called the same way the console calls them.
- Stones, refill and track points are committed through the same path the console uses (clone the world, replace the player, assign the game's `_activeWorld`, flag the save as debug-used).
- If a game update renames something the mod needs, the menu shows which member is missing instead of crashing.

## Limits and warnings
- Using the menu flags the save as "debug console used". Code mods also disable achievements and use the modded-save side.
- Do not use it during a battle, a loading screen or a time-skip. The game may overwrite the change.
- Game updates can break code mods. The manifest says 0.14.2; rebuild or ask for an update after a patch.
- Stat bonuses are kept in `cheatmenu_bonuses.json` in the game's user folder (not in the save) and apply to whichever save you load. Switch them off in the Stats tab, or delete that file, and the character is vanilla again.
- Insight is added to your base Insight, so +200 means roughly triple rate; it does not scale fixed one-off rewards.
- Problems? Look for lines starting with `[CheatMenu]` in the game log. Mod-page errors E-4001 to E-4003 are explained in the manual (chapter 40).
