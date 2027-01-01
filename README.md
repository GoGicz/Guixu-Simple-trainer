**Guixu-Simple-trainer**

**tested on game version "2.2.3".**

*Simple trainer menu for guixu cultivation: mortal realm which has these options:*

- **modify your stats**
- **modify cultivation progress and efficiency**
- **Item spawner**
- **Favor modifier**
- **sect contribution point and sect reputation modifier**
- **Back up your save**
- **cheat in more money**
- **Techniques, Search by id or name, learn at the highest layer your realm allows.**
- **Modify your current age and maximum lifespan**
- **Teleport anywhere for free and instantly**
- **Clear ordinary Karma and kill Karma separately**
- **Edit grade and aptitude for Alchemy and the other player crafts**

**Example**
  <img width="1920" height="1080" alt="obrazek" src="https://github.com/user-attachments/assets/f01256c6-7f33-414d-b89d-5aa16967e2bd" />

  **Example 2**
  <img width="1920" height="1080" alt="obrazek" src="https://github.com/user-attachments/assets/720fc563-3bab-4eb7-8417-71ba796a3fc1" />

  **Example 3**
  <img width="1920" height="1080" alt="obrazek" src="https://github.com/user-attachments/assets/a9e11d24-b15f-45de-a4b3-d1dff239eb6f" />




## **How to use and Install:**

 You can either download automatically using the mod from steam: https://steamcommunity.com/sharedfiles/filedetails/?id=3858673088

**OR**

1. Drag `mine.cheatmenu-1.5.0.zip` into the game window (or Mods > Installed > Install from file).
2. Enable the mod. The game shows its normal "this mod contains code" warning; accept it.
3. Load or start a save, press **F8**.
4. Alternatively you can also just unzip `mine.cheatmenu-1.5.0.zip` to a folder and then drag it to the **"mods"** folder in the game directory (next to your .exe), create one if you don't have one yet.

**Example of the mod structure in the game directory:**

<img width="621" height="162" alt="obrazek" src="https://github.com/user-attachments/assets/9c54a44a-818b-4027-8174-a87a69aef455" />


The DLL is already compiled in `code/`. To rebuild it yourself: install the .NET 8 SDK, then run
`dotnet build` inside `src/` (the project expects the mod to sit at `<game>/mods/mine.cheatmenu/`; otherwise add
`-p:GameBin="<path to data_Xgame_windows_x86_64>/"`).

The Karma tab keeps the two actions separate. **Clear Karma, Keep Kill Records** sets active Karma to 0 with a credit while keeping kill entries visible. **Clear Kill Karma** removes the kill entries and the mod credit while preserving other Karma and your life history.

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
- Problems? Look for lines starting with `[CheatMenu]` in the game log. Mod-page errors E-4001 to E-4003 are explained in the manual (chapter 40).
