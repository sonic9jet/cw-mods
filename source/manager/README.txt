CW MOD MANAGER 2 (Content Warning, Windows)
No window, no Steam API, no Photon. Just files in the game folder.

INSTALL
1. Steam > right-click Content Warning > Manage > Browse local files.
2. Extract everything from the zip into that folder.
3. Double-click build.bat (only needed once).
4. Start the game.

Check CWMods\log.txt. It should end with "Loaded: ExampleMod.dll" and "Done."

USING MODS
- Put mod .dll files in CWMods.
- Put helper libraries they need in CWMods\lib.
- CWMods\mods.txt is created on first run. Change =on to =off to disable a mod.
  Reorder the lines to change load order.

MAKING MODS
A mod is a DLL with a class called ModEntry that has: public static void Load()
See ExampleMod\ExampleMod.cs. build.bat rebuilds it after you edit it.

LIMITS
- BepInEx / Thunderstore mods do NOT work with this.
- After a game update or "Verify integrity of game files", run build.bat again.
- Only run mod DLLs you trust. A mod can do anything a program on your PC can.

UNINSTALL
Double-click uninstall.bat.
