# Mycelium

Drop-in mod menu for Mycopunk. Put one file (`version.dll`) next to `Mycopunk.exe` and you're done. You don't need a mod loader, and it works alongside BepInEx if you already use it.

- **Version:** 0.1.0
- **Game:** Mycopunk 2.0.6 on Windows
- **Open menu:** F8

![The Combat tab, on the Aim page](assets/screenshots/combat.jpg)

## What you get

| Tab | What's in it |
| --- | --- |
| Player | God mode, healing, revives, abilities, fall damage and more |
| Combat | Ammo, reload, fire rate, damage, spread, recoil, bullets and aim assist |
| Loot | Resources, XP, skill points, upgrades, skins and free purchases |
| Movement | Speed, jumps, gravity, dash, fly, noclip, vehicles and teleports with named saved spots |
| ESP | Enemies, players, pickups and objectives, with boxes, health, tracers, a radar and a free camera |
| World | Enemy health and damage, mission timers, extraction and weather |
| Lobby | Host tools for co-op: help, chaos, power-ups, an announcer, markers, global rules, mission setup and lobby loot |
| Spawn | Enemies, upgrades, skins, unlocks and a gear browser with the game's icons |
| System | Settings, presets, languages and save backups |

Most rows have a short description in the menu. Rest your mouse on a row's name to see more. Search finds rows on the open page, and long lists open a bigger picker with a search box.

If a game update breaks something, only that feature turns off. The menu shows what's missing, and there's more info in the log.

## Showcase

Click any picture to see it full size.

<table>
  <tr>
    <td width="50%"><b>Combat</b><br><a href="assets/screenshots/combat.jpg"><img src="assets/screenshots/combat.jpg" alt="Combat tab with aim mode, aim key, aim assist and magic bullets"></a></td>
    <td width="50%"><b>Lobby loot</b><br><a href="assets/screenshots/lobby.jpg"><img src="assets/screenshots/lobby.jpg" alt="Lobby tab with kill drops, resource share, drop rarity and loot rain"></a></td>
  </tr>
</table>

## Install

1. Close the game.
2. Get `version.dll` from [Releases](../../releases), or build it yourself (see below).
3. Put it in the game folder, next to `Mycopunk.exe`.
4. Start the game and press **F8**.

Middle click a row to pin it to the quick panel. You can show or hide the quick panel in **ESP > HUD**.

To uninstall, close the game and delete `version.dll`. You can also delete `Mycelium.log`, `Mycelium.settings.json` and the `presets` and `Locales` folders, but **your save backups are in the `backups` folder**, so move any you want to keep first.

Settings, logs, presets and backups go in the game folder. If Mycelium can't save there, look in `%AppData%\Mycelium`.

## Co-op

Mycelium works solo, as the host and as a guest.

- Rows marked **SHARED** change things for everyone in your game, like enemies, the mission or other players. Turn on **Don't affect co-op** in **System > Settings** to skip them while anyone else is in your game.
- The **Lobby** tab and a few other rows need you to be the host. The menu says which ones. Your friends don't need the mod.
- Mycelium doesn't mark your lobby as modded. If you want the game's MODDED tag on lobbies you host, turn on **Show as modded** in Settings.

Only use the Lobby tools on people who are in on the fun.

## Build it yourself

You'll need:

- Windows and your own copy of the game
- [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer
- [Visual Studio](https://visualstudio.microsoft.com/downloads/) 2022 (17.4) or newer, or its Build Tools. Install **Desktop development with C++** and leave its CMake tools checked.

Open PowerShell in this folder and run this with your own game path:

```powershell
.\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\Mycopunk"
```

You can leave out `-GamePath` if the game is in Steam's default folder. To save a different path, set a `GamePath` environment variable or edit `Mycelium.csproj`. Your first build needs internet to download Harmony.

If Windows blocks the script, use this instead:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\Mycopunk"
```

You'll find `version.dll` and both `.pdb` files in the `out` folder. `version.dll` is the whole mod. The script builds the loader in a temporary folder to keep your Windows username out of the `.pdb` files.

To copy it into the game, run `install.ps1` with the same `-GamePath`. If another mod already has a `version.dll` there, the script keeps it as `version.dll.before-mycelium`. `install.ps1 -Uninstall` removes Mycelium and puts that file back.

## Change the code

`version.dll` loads with the game, waits for it to start, then runs the C# code stored inside it. The C# code looks up game code by name, so there are no fixed addresses to update. If another mod already loaded Harmony, Mycelium uses that copy.

| Folder | What's in it |
| --- | --- |
| `loader` | The C code that loads the mod |
| `src/Mycelium/Core` | Settings, hotkeys, logs, translations and number helpers |
| `src/Mycelium/Game` | Game lookups, switches and sliders, and the Harmony host |
| `src/Mycelium/Features` | Every feature, one file per area |
| `src/Mycelium/UI` | The menu and everything else on screen |
| `src/Mycelium/Locales` | English text |
| `assets` | The logo |

### Add a switch or slider

1. Add the game code it needs to `Game/Targets.cs`.
2. Make it with `Tweaks.Toggle`, `Tweaks.Range` or `Tweaks.Choice` in a feature file. Its value and hotkeys save for you. Add `shared: true` if it changes things for other players.
3. Put its name (`f.<id>`) and description (`f.<id>.d`) in `Locales/en.json`.
4. Add it to a page with `Pages.Add`.

One-time buttons use `Pages.Action`. For a new feature file, call its `Init` in `Host.cs`. If it needs Harmony patches, add them with `HarmonyHost.Group`. `Features/PlayerFeatures.cs` is a good one to copy from.

### Add or move a page

Edit the list in `UI/Pages.cs`. New tabs and pages also need names in `en.json` (`tab.<id>` and `part.<id>`).

### Translate the menu

Click **Export English text** in **System > Settings**. This writes `Locales\en.json` next to `Mycopunk.exe`. Copy it and name the copy after your language, like `de.json`. Translate the text on the right side of each line, then pick your language in Settings. Anything you skip stays in English.

## Contributing

Bug reports, ideas, translations and code are all welcome.

**Found a bug?** [Open an issue](../../issues) and include:

- What you did, what happened and what you expected
- Your game version, and whether you were solo, hosting or a guest
- `Mycelium.log` from the game folder

**Want to send code?** For anything big, open an issue first so we can talk about it. Then:

1. Fork the repo and make a branch.
2. Stick to one fix or feature per pull request.
3. Build it and test it in game. Back up your save before testing anything that changes it.
4. Open a pull request. Say what you changed and how you tested it. Add a screenshot if you changed the menu.

A few rules:

- Mark anything that changes things for other players as shared, so **Don't affect co-op** can skip it.
- Back up the save before making permanent changes to it.
- Use your own code. Don't add game files or code copied from the game or other mods.
- Keep menu text and comments short and easy to understand.

Translations can go in a pull request too. Add your file to `src/Mycelium/Locales`. For now, the mod only includes English, so players have to copy your file into the `Locales` folder next to `Mycopunk.exe`.

Anything you contribute will use the same GPL 3.0 license as the rest of the project.

## Disclaimer

This is an unofficial fan project. It isn't approved, supported by or affiliated with the game's developer or publisher, or with Unity.

I don't own Mycopunk or the Unity engine, or any of their code, art or trademarks. Those belong to their owners, and Mycelium's license doesn't cover them. This repo doesn't include any game or engine files, so you need your own copy of the game. Game art in the screenshots belongs to its owners.

Use Mycelium at your own risk, and back up your saves. Game updates can break things.

## Credits

- [Harmony](https://github.com/pardeike/Harmony) by Andreas Pardeike (MIT License)

## License

Copyright (C) 2026 Loathe. Mycelium uses the GNU General Public License v3.0. See [LICENSE](LICENSE).
