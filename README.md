# PoE 2 Loot Companion

Lightweight click-through loot evaluation and price-checking overlay for Path of Exile 2 on Windows 10/11. Works with both local PoE 2 clients (clipboard) and GeForce NOW (Windows OCR).

The overlay does not read game memory, move the mouse, or send automated clicks. Item checks only run when you press a hotkey.

## Download and Run

1. Grab `poe2-loot-companion-portable.zip` from the [latest release](https://github.com/DaigoiS/poe2-loot-companion/releases/latest).
2. Extract it anywhere (for example, `C:\Tools\poe2-loot-companion`).
3. Run `run.cmd`. No extra runtime is required; it uses the built-in .NET Framework 4.8 on Windows.
   - If Path of Exile 2 or GeForce NOW runs as Administrator, run `run.cmd` as Administrator as well so global hotkeys work.

## Local Client vs GeForce NOW

- **Local PoE 2 (default):** Hover over an item and press `Alt+D` (or the game's built-in `Ctrl+C`). Item text is parsed directly from the clipboard. Supports both English and Russian game clients out of the box.
- **GeForce NOW:** Open Settings (`Alt+S`) and check **GeForce NOW cloud mode**. Hover over any item (stash, inventory, equipped slots, or NPC merchant) and press `F2`. The overlay briefly holds `Alt` to show advanced mod tiers and item level, reads the tooltip with Windows WinRT OCR, and evaluates it offline. Requires the `English (United States)` language pack installed in Windows for English GFN clients.

## Hotkeys

All hotkeys can be changed in Settings (`Alt+S` or double-click the system tray icon).

| Key | Action |
| :--- | :--- |
| `Alt+D` / `Ctrl+C` | Evaluate hovered item from clipboard (falls back to OCR if GFN mode is on) |
| `F2` | Evaluate hovered item via screen OCR (GeForce NOW) |
| `Alt+W` | Smart price check against live PoE 2 Trade (keeps valuable stats, drops filler mods, relaxes roll tolerance automatically) |
| `Alt+E` | Open the last price check search on `pathofexile.com/trade2` (or `ru.pathofexile.com/trade2` in RU mode) |
| `Alt+Q` | Hide or show the overlay |
| `Alt+C` | Clear highlighted item borders |
| `Alt+T` | Toggle stash grid manually between 24x24 (Quad) and 12x12 (Normal); also auto-detected |
| `Alt+S` | Open Settings (language, hotkeys, min Chaos threshold, GFN mode, updater) |
| `Alt+X` | Exit |

## How Items Are Marked

- **Green (`SELL`):** Unique above the minimum Chaos price threshold (roll-matched when possible), or an item matching a custom Trade search rule in `config.json`.
- **Cyan (`CRAFT` / `CRFT`):** Clean Normal or Magic high-iLvl base (not Corrupted or Mirrored) worth crafting.
- **Yellow (`CHECK` / `CHK`):** Rare item scored `S`, `A`, or `B` tier by `stat_matrix.json`. Press `Alt+W` to run a live Trade query using its core stats only.
- **Red (`JUNK`):** Below the Chaos threshold, low-iLvl base, or weak rare. The bottom line of the card explains why (for example: missing Movement Speed on boots, low weapon DPS, split Attack/Caster mods, or 1-charm belt).

Offline scoring on `F2` / `Alt+D` does not hit the Trade API for rares, so you will not get rate-limited while sorting a stash tab. Trade queries only fire on `Alt+W` / `Alt+E` or when checking uniques (cached locally for 2 hours).

## Updating

Open Settings (`Alt+S`) and click **Update**, or right-click the tray icon and select **Check for updates**. The updater pulls the latest zip from GitHub Releases, replaces the binary and `stat_matrix.json`, keeps your `config.json` intact, and restarts the overlay.

## Configuration and League Updates

- `config.json`:
  - `gameLanguage`: `"en"`, `"ru"`, or `"auto"`. Switching between `"en"` and `"ru"` updates both the overlay UI and the Trade site locale.
  - `pricing.minPriceChaos`: minimum value in Chaos Orbs (default `1.0`). Anything cheaper is marked as Junk.
  - `crafting`: minimum `Item Level` / `Requires Level` thresholds and base list for `CRAFT` highlights.
  - `rules`: optional list of `pathofexile2.com/trade/search/poe2/...` URLs decoded automatically for instant rule matching.
- `stat_matrix.json`: external JSON table with stat weights, slot multipliers, tier brackets, and dead mod patterns. When a new league or patch drops, you can edit `stat_matrix.json` without recompiling the executable.

## Building from Source

Requires Windows 10/11 (uses the system `csc.exe` from `.NET Framework 4.8`; no Visual Studio or .NET SDK needed).

```cmd
build.cmd
```

Outputs `bin\poe2-companion.exe`.

Run the parser and stat-matrix test suite:

```cmd
bin\poe2-companion.exe --test-parser-cases
```

Logs are written to `logs\companion_YYYY-MM-DD.log`.

## Credits

- Clipboard format conventions and PoE 2 Trade stat/pseudo lookup patterns were informed by [Exiled Exchange 2](https://github.com/kvan7/Exiled-Exchange-2) (MIT).
