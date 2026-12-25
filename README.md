# PoE 2 Loot Companion

[![Build & Auto-Release](https://github.com/DaigoiS/poe2-loot-companion/actions/workflows/release.yml/badge.svg)](https://github.com/DaigoiS/poe2-loot-companion/actions/workflows/release.yml)
[![Latest Release](https://img.shields.io/github/v/release/DaigoiS/poe2-loot-companion)](https://github.com/DaigoiS/poe2-loot-companion/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D6)](#build-test-and-diagnostics)
[![Runtime](https://img.shields.io/badge/.NET%20Framework-4.8%20%28zero%20dependencies%29-512BD4)](#build-test-and-diagnostics)

Click-through loot evaluation, stash highlighting, and on-demand price-checking overlay for **Path of Exile 2** on Windows 10/11. Supports both **local clients** (native clipboard parsing, EN/RU) and **GeForce NOW** (screen capture + Windows WinRT OCR).

Built as a single self-contained C# executable (zero NuGet dependencies) compiled directly against the built-in Windows `.NET Framework 4.8` and `WinMetadata` APIs.

---

## Design Guarantees (Safety & Rate Limits)

- **Read-only & non-intrusive:** No game memory reading, no DLL injection, no mouse movement, and no automated clicks. On explicit hotkey press, it only sends a single `Ctrl+C` (on `Alt+D`) or briefly holds `Alt` (on `F2` when `autoHoldAltOnF2` is enabled) — zero game server actions.
- **Explicit hotkey triggers:** Evaluation runs only when you press a hotkey (`Alt+D`, `Ctrl+C`, `F2`, or `Alt+W`).
- **Offline-first scoring:** Rare item triage (`F2` / `Alt+D`) runs completely offline against `stat_matrix.json`—zero Trade API requests while sorting a stash tab.
- **Header-driven GGG rate limiting:** Live queries parse `X-Rate-Limit-Rules`, `X-Rate-Limit-*-State`, and `Retry-After` across `search`, `fetch`, and `exchange` pools, failing fast instead of freezing the UI and persisting active IP cooldowns across restarts.

---

## Architecture

```mermaid
flowchart LR
    subgraph Input["Input Pipelines"]
        CLIP["`Local Client
        WM_CLIPBOARDUPDATE / Alt+D / Ctrl+C
        ClipboardItemParser (EN + RU)`"]
        OCR["`GeForce NOW
        F2 + optional Alt-Inspect
        LockBits Grid/Box + WinRT OCR
        RGB Color Segmentation`"]
    end

    subgraph Normalize["Normalization & Parsing"]
        PI["`ParsedItem
        Q20 pDPS/eDPS & AR/EV/ES
        Roll Percentiles / Mod Tags`"]
    end

    subgraph Offline["Offline Evaluation (0 API calls for Rares)"]
        SM["`StatMatrix Engine
        115 EN/RU Stats + 20 Dead Patterns
        Pseudo Totals + Market Gates`"]
        BP["`Optional BuildProfile
        Local build_profile.json`"]
        TR["`Decoded Trade URL Rules
        config.json rules`"]
    end

    subgraph Online["On-Demand Trade2 API (Alt+W / Uniques)"]
        TS["`TradeService
        Smart Filter Plan + 3-Step Relaxation
        2h Unique Cache / 30m Rates Cache`"]
        RL["`TradeRateLimiter
        X-Rate-Limit-* & Retry-After
        Persisted IP Cooldown`"]
    end

    subgraph UI["WinForms Click-Through Overlay"]
        OV["`OverlayForm
        Slot Borders + Grade/Price Card
        Settings GUI (Alt+S) + Tray`"]
    end

    CLIP --> PI
    OCR --> PI
    PI --> SM
    PI --> BP
    PI --> TR
    SM --> OV
    BP --> OV
    TR --> OV
    SM -->|"Alt+W or Unique"| TS
    TS <--> RL
    RL <-->|"pathofexile.com/api/trade2"| TS
    TS --> OV
```

---

## Quick Start

1. Download `poe2-loot-companion-portable.zip` from the [latest release](https://github.com/DaigoiS/poe2-loot-companion/releases/latest).
2. Extract to any folder (e.g. `C:\Tools\poe2-loot-companion`).
3. Run `run.cmd` (no .NET SDK or external runtime install required).
   - If Path of Exile 2 or GeForce NOW runs elevated (as Administrator), run `run.cmd` as Administrator so Windows delivers global hotkeys across UIPI boundaries.

### Local PoE 2 vs. GeForce NOW

| Mode | Trigger | How It Works | Requirements |
| :--- | :--- | :--- | :--- |
| **Local Client** (default) | `Alt+D` or game `Ctrl+C` / `Ctrl+Alt+C` | Listens via `WM_CLIPBOARDUPDATE` (or triggers copy on `Alt+D`) and parses structured EN/RU item text directly. | PoE 2 in Windowed Fullscreen / Windowed mode. |
| **GeForce NOW** | `F2` (enable **GeForce NOW cloud mode** in `Alt+S`) | Briefly holds `Alt` (`autoHoldAltOnF2`) to expose item level and mod tiers, captures the frame, locates the tooltip & hovered slot, runs WinRT OCR with RGB color segmentation, and evaluates offline. | Windows `English (United States)` language pack installed for WinRT OCR. |

---

## Technical Subsystems

### 1. Hybrid Input & WinRT OCR Pipeline (`OcrEngineWrapper.cs`, `ClipboardItemParser.cs`, `ItemParser.cs`)

- **GFN-safe global input:** Combines `RegisterHotKey` with a low-level keyboard hook (`WH_KEYBOARD_LL`) so hotkeys fire reliably inside GeForce NOW and when another overlay claims `Alt+D`.
- **DWM DirectFlip / MPO guard:** Detects all-black captures (`IsFrameAllBlack`) on Windows 11 before running OCR.
- **Fast `LockBits` stash & hover geometry:**
  - Auto-detects **Quad (24×24)** vs. **Normal (12×12)** stash tabs by comparing odd vs. even horizontal grid-line edge contrast via `LockBits`.
  - Flood-fills PoE 2's green item hover backdrop (`TryDetectGreenHoverBox`) and estimates multi-slot bounds (`1×1` up to `2×4`) across Inventory, Quad/Normal Stash, equipped gear, and vendor windows.
- **Color-aware tooltip segmentation:** Samples per-row foreground RGB and badge colors directly from the unscaled crop to classify explicit mods, ice-blue runes/crafted lines, fractured/Forgemarked gold, corrupted red, green Abyss Desecrated badges, and orange Unique flavor lore (automatically trimmed before OCR).
- **OCR accuracy recovery:** Upscales crops 2× with contrast enhancement for `Windows.Media.Ocr.OcrEngine`, then runs a targeted leading-value micro-OCR pass to rescue dropped numeric prefixes (e.g. `+45(41-45)%`) on Alt-Inspect lines.
- **Clipboard parser (`Ctrl+C` & `Ctrl+Alt+C`):** Parses both English and Russian item blocks, extracts exact roll percentiles from advanced ranges (`+134(120-139)`), and normalizes non-corrupted weapon DPS and armour/evasion/ES values to **20% Quality (Q20)**.

### 2. Offline StatMatrix Scoring Engine (`StatMatrix.cs`, `stat_matrix.json`)

- **External JSON ruleset:** `stat_matrix.json` ships with **115 bilingual (EN + RU) stat definitions**, **20 dead-mod regex patterns**, slot-specific tier brackets, and slot multipliers calibrated for PoE 2 Patch 1.0 (*Conquerors of Wraeclast*; see [market_audit.md](market_audit.md) for the slot-by-slot calibration analysis). Editable without recompiling.
- **Aggregation & pseudo stats:** Sums duplicate/hybrid mod lines into one combined value (e.g. Hybrid `% Physical` + Pure `% Physical`), and computes Trade-equivalent pseudo totals (`pseudo_total_elemental_resistance`, `pseudo_total_life = Life + 2 × Strength`, total Chaos Res, total Attributes).
- **Synergy & market-demand gates (Rares):**
  - Applies a `+25%` synergy multiplier when an item hits `2+ T1` and `3+ T1/T2` coherent mods.
  - Penalizes **Split Identity** (conflicting Attack + Caster mods on the same item).
  - Enforces slot-specific market gates: Boots `< 25%` Movement Speed, 1H/2H weapon Q20 DPS floors, caster weapon `+Skills` minimums, 1-charm-slot Belt penalties, Amulet anchor stats (`+Skills` / `Spirit` / `% Max ES` / `Crit`), and archetype-neutral Ring anti-noise gating.
  - Excludes matched dead mods from Alt-Inspect native `T1/T2` tier bonuses so T1 Light Radius or Thorns never inflate grades.

### 3. Smart Price Check & Rate Limiter (`TradeService.cs`, `RateLimiter.cs`)

- **Market-driver filter selection (`Alt+W`):** Selects up to 4 top-weighted stats for Rares (3 for Uniques), drops dead/filler and minority split-archetype mods, collapses scattered resistances and Life+Strength into `pseudo.*` filters, suppresses redundant local flat stats when equipment `pDPS`/`AR`/`EV`/`ES` filters are active, and matches exact base types for weapons, offhands, and high-value bases (`Breach Ring`, `Stellar Amulet`, `Heavy Belt`, etc.).
- **3-step progressive auto-relaxation:**
  1. Exact base (when relevant) + top stats at **85%** roll tolerance + equipment DPS/defenses.
  2. Broad category + drop weakest stat at **78%** tolerance.
  3. Top 1–2 anchor stats at **75%** tolerance (or base floor fallback for Uniques).
- **Caching & live currency rates:**
  - Unique floor prices cached on disk for **2 hours** (`cache/`).
  - Live `Chaos / Divine / Exalted` ratios fetched via `/api/trade2/exchange/poe2/{league}` and cached for **30 minutes** (`cache/rates_cache.json`).
  - Official PoE 2 EN/RU item & unique catalogs cached for **7 days** (`cache/poe2_items*.json`) with fuzzy Levenshtein OCR recovery.
- **Custom Trade URL rules:** Decodes gzip/base64-encoded `pathofexile2.com/trade/search/...` URLs from `config.json` `rules` into local stat filters for instant rule matching.
- **Fail-fast `TradeRateLimiter`:** Tracks per-pool sliding windows from GGG response headers, shares IP cooldowns across `search`/`fetch`/`exchange` on HTTP `429`, fails fast when the required wait exceeds its 2.2s budget, and persists active cooldowns to `cache/ratelimit_cooldown.txt` so restarts never escalate IP penalties.

### 4. Overlay Rendering & Self-Updater (`OverlayForm.cs`, `SettingsForm.cs`, `AutoUpdater.cs`)

- **Click-through window:** Uses `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_NOACTIVATE` with `TransparencyKey` compositing; visible to Discord overlay and screen share by default (configurable via `overlay.excludeFromCapture`).
- **Single-instance guard:** Automatically closes stale `poe2-companion.exe` processes on launch to prevent hotkey and debug-port conflicts.
- **In-app auto-updater:** Queries GitHub Releases (`/releases/latest`), downloads and unpacks the portable zip via `tar.exe`, replaces `bin\poe2-companion.exe`, `stat_matrix.json`, `assets\app.ico`, `run.cmd`, and `README.md` via a detached script while preserving user `config.json` and `build_profile.json`, then restarts.

---

## Hotkeys & Evaluation Verdicts

All bindings are configurable in **Settings (`Alt+S` or double-click tray icon)** and stored in `config.json`.

| Default Key | Action |
| :--- | :--- |
| `Alt+D` / `Ctrl+C` | Evaluate hovered item from clipboard (falls back to OCR when GFN mode is enabled) |
| `F2` | Evaluate hovered item via Windows WinRT OCR (GeForce NOW) |
| `Alt+W` | Smart on-demand Trade 2 price check (top market drivers + auto-relaxation) |
| `Alt+E` | Open last price-check search on `pathofexile.com/trade2` (or `ru.pathofexile.com/trade2` in RU mode) |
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
| **Red** | `JUNK` | Below min price threshold, low-iLvl base, or failed rare scoring—the card footer states the exact rejection reason (e.g. missing Boots MS, low 2H DPS, Split Identity, 1-charm belt). |

---

## Configuration

| File | Purpose | Tracked in Git |
| :--- | :--- | :--- |
| `config.json` | Language (`en` / `ru` / `auto`), hotkeys, overlay flags, `pricing.minPriceValue` & `pricing.minPriceCurrency` (`exalted`/`chaos`/`divine`), crafting base thresholds, 1920×1080-referenced stash/inventory grid coordinates (auto-scaled to active resolution), custom `rules` Trade URLs. | Yes (sanitized on CI release) |
| `stat_matrix.json` | League metadata, scoring thresholds (`checkMinScore`, `livePriceRareMinScore`, `sTierMinScore`), tolerances, 20 dead-mod regexes, 115 EN/RU stat definitions. | Yes |
| `build_profile.json` | Optional local-only build evaluator (`BuildProfile.cs`) that adds `BiS` / `Good` / `Maybe` / `OffBuild` badges for your character's slots, preferred bases, build uniques, and anti-mods. | No (`.gitignore`d) |

---

## Build, Test, and Diagnostics

### Build from Source (Zero SDK Required)

Requires Windows 10/11 (uses the system `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` and `C:\Windows\System32\WinMetadata\*.winmd`):

```cmd
build.cmd
```

Produces `bin\poe2-companion.exe`.

### Automated Regression Tests

Runs the **44-case parser, crafting, StatMatrix, and build-fit regression suite** plus smart-filter plan, currency-conversion, and bilingual EN/RU clipboard assertions:

```cmd
bin\poe2-companion.exe --test-parser-cases
```

### CLI Diagnostic Modes

| Flag | Purpose |
| :--- | :--- |
| `--test-parser-cases` | Offline regression suite (runs in CI on every push to `main`). |
| `--test-clipboard` | Verifies clipboard parser + live currency rates on built-in `Ctrl+Alt+C` samples. |
| `--test-smart-pricecheck` | Exercises live `Alt+W` smart filter planning and Trade 2 search. |
| `--test-gfn-shot <img> <x> <y> [--out <png>]` | Runs full GFN hover/tooltip/OCR/eval pipeline against a saved screenshot. |
| `--debug-replay <imgPath> <x> <y> [left\|right]` | Offline replay returning structured JSON capture diagnostics. |

### Opt-In Loopback Debug Bridge (`127.0.0.1:47821`)

Disabled by default (`logging.enableDebugBridge: false`). When enabled in `config.json`, `DebugBridge.cs` starts a loopback-only `TcpListener` (no admin rights or URLACL required) storing a 20-capture ring buffer with annotated frame JPEGs and OCR crops in `logs\live_debug\`:

- `GET /health`, `GET /state` — process status, elevation, uptime, active grid/config snapshot.
- `GET /captures`, `GET /captures/{id|latest}`, `GET /wait?afterId=N&timeoutMs=25000` — inspect or long-poll live triggers.
- `POST /capture-now`, `POST /replay`, `POST /eval-text`, `POST /reload`, `POST /clear` — remote capture, offline replay, parser testing, and hot-reload of `config.json` / `stat_matrix.json` / `build_profile.json`.

Logs are written daily to `logs\companion_YYYY-MM-DD.log`.

---

## Project Structure

```text
poe2-loot-companion/
├── .github/workflows/release.yml  # CI: stamp version, build, test, strip personal config, publish Release
├── assets/app.ico                 # Application & tray icon
├── build.cmd                      # Direct csc.exe (.NET 4.8 + WinRT WinMD) build script
├── run.cmd                        # Launcher (auto-builds if bin\poe2-companion.exe is missing)
├── config.json                    # Runtime settings, hotkeys, grid geometry, custom rules
├── stat_matrix.json               # External bilingual (EN/RU) stat weights, tiers, dead-mod patterns
├── market_audit.md                # Patch 1.0 (Conquerors of Wraeclast) market calibration notes
└── src/
    ├── Program.cs                 # Entry point, single-instance guard, CLI test & benchmark runners
    ├── OverlayForm.cs             # Click-through GDI+ overlay, WH_KEYBOARD_LL hook, clipboard/OCR dispatch
    ├── OcrEngineWrapper.cs        # LockBits grid/green-box detection, color segmentation, WinRT OCR
    ├── ClipboardItemParser.cs     # EN/RU clipboard parser (Ctrl+C & Ctrl+Alt+C), Q20 normalization
    ├── ItemParser.cs              # OCR line parser, category/slot mapping, final verdict engine
    ├── StatMatrix.cs              # Data-driven mod scoring, pseudo totals, synergy & market gates
    ├── TradeService.cs            # PoE 2 Trade API client, Smart Price Check relaxation, URL rule decoder
    ├── RateLimiter.cs             # Dynamic X-Rate-Limit-* sliding windows & persisted 429 IP cooldowns
    ├── BuildProfile.cs            # Optional local build-fit evaluator (build_profile.json)
    ├── SettingsForm.cs            # Dark-themed WinForms settings & hotkey recorder UI
    ├── AutoUpdater.cs             # GitHub Releases checker & safe portable self-updater
    ├── DebugBridge.cs             # Opt-in localhost:47821 HTTP telemetry & frame annotation bridge
    ├── Models.cs                  # Shared config, item, pricing, OCR, and evaluation DTOs
    ├── UiText.cs                  # EN/RU UI string helper
    ├── Logger.cs                  # Daily file + console logger
    └── AppVersion.cs              # Version & default update repo (stamped by CI)
```

---

## CI/CD Release Pipeline

Every push to `main` (or manual `workflow_dispatch`) runs `.github/workflows/release.yml` on `windows-latest`:
1. Stamps `src\AppVersion.cs` with `1.0.<run_number>` and repository slug.
2. Compiles `bin\poe2-companion.exe` via `build.cmd`.
3. Gates the release on `bin\poe2-companion.exe --test-parser-cases`.
4. Packages a sanitized `poe2-loot-companion-portable.zip` (EN local mode default, empty `rules`, no personal `build_profile.json` or caches) and publishes a GitHub Release.

---

## Credits & License

- Clipboard format conventions, Q20 normalization (`calc-q20.ts`), Trade stat/pseudo lookup patterns, and header-driven rate limiting were inspired by [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2) (licensed under MIT).
- **Project license:** No `LICENSE` file is currently included in this repository (all rights reserved until a license is added).
