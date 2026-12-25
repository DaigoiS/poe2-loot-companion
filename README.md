# PoE 2 Loot Companion

[![Build & Auto-Release](https://github.com/DaigoiS/poe2-loot-companion/actions/workflows/release.yml/badge.svg)](https://github.com/DaigoiS/poe2-loot-companion/actions/workflows/release.yml)
[![Latest Release](https://img.shields.io/github/v/release/DaigoiS/poe2-loot-companion)](https://github.com/DaigoiS/poe2-loot-companion/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Click-through loot evaluation, stash highlighting, and on-demand price-checking overlay for **Path of Exile 2** on Windows 10/11. Supports both **local clients** (EN/RU clipboard parsing) and **GeForce NOW** (screen capture + Windows WinRT OCR).

Built as a single self-contained C# executable with zero NuGet dependencies, compiled directly against Windows' built-in `.NET Framework 4.8` and `WinMetadata` APIs.

## Design Guarantees (Safety & Rate Limits)

- **Non-intrusive:** No game memory reading, no DLL injection, no mouse movement, and no automated clicks. On explicit hotkey press, it only sends a single `Ctrl+C` (on `Alt+D`) or briefly holds `Alt` (on `F2` when `autoHoldAltOnF2` is enabled) — zero game server actions.
- **Offline-first rare triage:** Evaluating rares (`Alt+D` / `F2`) runs completely offline against `stat_matrix.json` (115 EN/RU stat definitions, 20 dead-mod patterns, Q20 DPS/defense normalization, pseudo totals, and slot market gates) — zero Trade API calls while sorting a stash tab.
- **Header-driven GGG rate limiting:** On-demand price checks (`Alt+W`) and unique lookups (2-hour disk cache) track `X-Rate-Limit-*` / `Retry-After` across `search`, `fetch`, and `exchange`, fail fast past a 2.2s wait budget, and persist active IP cooldowns across restarts.

## Quick Start

1. Download **`poe2-companion.exe`** from the [latest release](https://github.com/DaigoiS/poe2-loot-companion/releases/latest) (single standalone executable, no `.cmd` scripts or console window).
2. Place `poe2-companion.exe` in any folder (e.g. `C:\Tools\poe2-loot-companion`) and double-click it. On first launch it auto-creates `config.json` next to itself and uses its embedded `stat_matrix.json` (no .NET SDK or external runtime install required).
   - If Path of Exile 2 or GeForce NOW runs elevated (as Administrator), run `poe2-companion.exe` as Administrator so Windows delivers global hotkeys across UIPI boundaries.
3. To update later, open Settings (`Alt+S`) → **Update** (or right-click tray icon → **Check for updates**); the new `poe2-companion.exe` self-updates in place (no `cmd.exe`/`.bat` scripts) while `config.json` and `build_profile.json` stay untouched.

### Local PoE 2 vs. GeForce NOW

| Mode | Trigger | How It Works | Requirements |
| :--- | :--- | :--- | :--- |
| **Local Client** (default) | `Alt+D` or game `Ctrl+C` / `Ctrl+Alt+C` | Reads EN/RU clipboard item text via `WM_CLIPBOARDUPDATE` (or triggers copy on `Alt+D`) with Q20 and advanced roll-range parsing. | PoE 2 in Windowed Fullscreen / Windowed mode. |
| **GeForce NOW** | `F2` (enable **GeForce NOW cloud mode** in `Alt+S`) | Briefly holds `Alt` to show item level/tiers, auto-detects Quad (`24×24`) vs. Normal (`12×12`) stash and hovered item bounds via `LockBits`, runs RGB-segmented WinRT OCR, and evaluates offline. | Windows `English (United States)` language pack installed for WinRT OCR. |

## Hotkeys & Evaluation Verdicts

All bindings can be rebound in **Settings (`Alt+S` or double-click tray icon)** and saved to `config.json`.

| Default Key | Action |
| :--- | :--- |
| `Alt+D` / `Ctrl+C` | Evaluate hovered item from clipboard (falls back to OCR when GFN mode is enabled) |
| `F2` | Evaluate hovered item via Windows WinRT OCR (GeForce NOW) |
| `Alt+W` | Smart on-demand Trade 2 price check (top market drivers, pseudo stats, 3-step auto-relaxation) |
| `Alt+E` | Open last price-check search on `pathofexile.com/trade2` (`ru.pathofexile.com/trade2` in RU mode) |
| `Alt+Q` | Toggle overlay visibility |
| `Alt+C` | Clear highlighted stash/inventory borders |
| `Alt+T` | Toggle stash grid manually (`24×24` Quad / `12×12` Normal; also auto-detected) |
| `Alt+S` | Open Settings (EN/RU UI & Trade locale, min price & currency, GFN mode, hotkeys, updater) |
| `Alt+X` | Exit |

| Highlight | Verdict | Meaning |
| :--- | :--- | :--- |
| **Green** | `SELL` | Unique above `pricing.minPriceValue` (`exalted`/`chaos`/`divine`, roll-matched when applicable), or item matching a custom Trade URL rule in `config.json`. |
| **Cyan** | `CRAFT` | Clean Normal/Magic crafting base (not Corrupted/Mirrored) meeting iLvl/ReqLevel thresholds or `crafting.highValueBases`. |
| **Yellow** | `CHECK` | Rare scored `S`, `A`, or `B` tier by `stat_matrix.json`. Press `Alt+W` for a live comparable search. |
| **Red** | `JUNK` | Below min price threshold, low-iLvl base, or failed rare scoring — the card footer shows the exact rejection reason. |

## Configuration

| File | Purpose | Tracked in Git |
| :--- | :--- | :--- |
| `config.json` | Language (`en` / `ru` / `auto`), hotkeys, overlay flags, `pricing.minPriceValue` & `pricing.minPriceCurrency` (`exalted`/`chaos`/`divine`), crafting thresholds, 1920×1080-referenced grid coordinates (auto-scaled), optional custom `rules` Trade URLs. | Yes (sanitized on CI release) |
| `stat_matrix.json` | External bilingual (EN/RU) stat weights, slot multipliers, tier brackets, and dead-mod patterns (editable across patches without recompiling). | Yes |
| `build_profile.json` | Optional local-only build evaluator adding `BiS` / `Good` / `Maybe` / `OffBuild` badges for your character's slots and build uniques. | No (`.gitignore`d) |

## Build & Test

Requires Windows 10/11 (uses the system `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` and `C:\Windows\System32\WinMetadata\*.winmd`; no Visual Studio or .NET SDK needed):

```cmd
build.cmd
```

Produces standalone `poe2-companion.exe` (with embedded icon, `stat_matrix.json`, and `default_config.json`).

Run the offline parser, crafting, `StatMatrix`, currency-conversion, and EN/RU clipboard regression suite (same gate used by CI):

```cmd
poe2-companion.exe --test-parser-cases
```

Daily runtime logs are written to `logs\companion_YYYY-MM-DD.log`.

## Credits & License

- Clipboard format conventions, Q20 normalization (`calc-q20.ts`), Trade stat/pseudo lookup patterns, and header-driven rate limiting were inspired by [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2) (MIT License).
- This project is licensed under the [MIT License](LICENSE).
