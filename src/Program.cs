using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Poe2LootCompanion {
    static class Program {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        static int Main(string[] args) {
            // Pure .exe self-updater entrypoints (no cmd.exe / .bat scripts!)
            if (args.Length >= 1 && args[0] == "--apply-update") {
                return AutoUpdater.RunApplyUpdateMode(args);
            }
            if (args.Length >= 2 && args[0] == "--cleanup-update") {
                AutoUpdater.CleanupUpdateDirAsync(args[1]);
                args = new string[0];
            }

            bool isCliTestMode = args.Length >= 1 && (args[0] == "--test-clipboard" || args[0] == "--test-multislot" || args[0] == "--test-gfn-shot" || args[0] == "--test-regression" || args[0] == "--test-parser-cases" || args[0] == "--benchmark" || args[0] == "--debug-replay" || args[0] == "--test-smart-pricecheck");
            if (isCliTestMode && !Console.IsOutputRedirected) {
                try { AttachConsole(-1); } catch { }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(baseDir, "config.json");
            if (!File.Exists(configPath)) {
                string parentCfg = Path.Combine(Path.GetFullPath(Path.Combine(baseDir, "..")), "config.json");
                if (File.Exists(parentCfg)) {
                    configPath = parentCfg;
                    baseDir = Path.GetDirectoryName(parentCfg);
                } else {
                    // Standalone single-exe first run: extract default_config.json right next to poe2-companion.exe!
                    string embeddedCfg = StatMatrix.ReadEmbeddedResource("default_config.json");
                    if (!string.IsNullOrEmpty(embeddedCfg)) {
                        try {
                            File.WriteAllText(configPath, embeddedCfg, new UTF8Encoding(false));
                        } catch { }
                    }
                }
            }

            if (!File.Exists(configPath)) {
                if (isCliTestMode) Console.Error.WriteLine("ERROR: config.json not found at " + configPath);
                else MessageBox.Show("config.json could not be created at:\n" + configPath, "PoE2 Loot Companion", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            AppConfig config = LoadConfig(configPath);
            UiText.SetLanguage(config.GameLanguage);
            Logger.Init(baseDir, (config.Logging == null || config.Logging.Enabled) && (args.Length == 0 || args[0] != "--debug-replay"), isCliTestMode);

            var tradeService = new TradeService(baseDir, config.GameLanguage);
            var ocr = new OcrEngineWrapper();
            var statMatrix = StatMatrix.Load(Path.Combine(baseDir, "stat_matrix.json"));
            var buildProfile = BuildProfile.Load(Path.Combine(baseDir, "build_profile.json"));
            Logger.Info(string.Format("Loaded StatMatrix: {0} stat definitions (league={1}, patch={2}, updated={3}, deadPatterns={4})",
                statMatrix.Entries.Count, statMatrix.League, statMatrix.Patch, statMatrix.UpdatedAt, statMatrix.DeadModPatterns.Count));
            if (buildProfile.Enabled) {
                Logger.Info(string.Format("Loaded BuildProfile: '{0}' ({1}, slots={2}, uniques={3})",
                    buildProfile.Name, buildProfile.Character, buildProfile.SlotRules.Count, buildProfile.BuildUniques.Count));
            }

            var rules = new List<DecodedTradeRule>();
            foreach (var rCfg in config.Rules) {
                var decoded = tradeService.DecodeTradeRule(rCfg);
                rules.Add(decoded);
                Logger.Info(string.Format("Loaded rule '{0}' | League={1} | Category={2} | Filters={3}",
                    decoded.Name, decoded.League, decoded.CategoryOption, decoded.Filters.Count));
            }

            if (args.Length >= 1 && args[0] == "--test-clipboard") {
                return RunClipboardVerification(config, tradeService, statMatrix, rules);
            }
            if (args.Length >= 2 && args[0] == "--test-multislot") {
                return RunMultiSlotVerification(config, tradeService, ocr, statMatrix, rules, args);
            }
            if (args.Length >= 4 && args[0] == "--test-gfn-shot") {
                return RunGfnShotVerification(config, tradeService, ocr, statMatrix, buildProfile, rules, args);
            }
            if (args.Length >= 1 && args[0] == "--test-regression") {
                return RunFullGreenAndOcrRegression(config, ocr, args);
            }
            if (args.Length >= 1 && args[0] == "--test-parser-cases") {
                return RunParserLogRegression(config, tradeService, statMatrix, buildProfile, rules);
            }
            if (args.Length >= 1 && args[0] == "--benchmark") {
                return RunTimingBenchmark(config, ocr, statMatrix, rules);
            }
            if (args.Length >= 4 && args[0] == "--debug-replay") {
                return RunOfflineDebugReplay(baseDir, config, ocr, statMatrix, buildProfile, rules, args);
            }
            if (args.Length >= 1 && args[0] == "--test-smart-pricecheck") {
                return RunLiveSmartPriceCheckTest(tradeService, statMatrix, rules);
            }

            // Single-instance guard: cleanly close any older poe2-companion.exe so RegisterHotKey & port 47821 never conflict!
            try {
                using (var cur = System.Diagnostics.Process.GetCurrentProcess()) {
                    var others = System.Diagnostics.Process.GetProcessesByName(cur.ProcessName);
                    foreach (var p in others) {
                        if (p.Id == cur.Id) { p.Dispose(); continue; }
                        try {
                            Logger.Info("Closing previous poe2-companion instance (PID=" + p.Id + ") to prevent hotkey/port conflicts...");
                            if (!p.CloseMainWindow() || !p.WaitForExit(600)) {
                                p.Kill();
                                p.WaitForExit(500);
                            }
                        } catch (Exception exKill) {
                            Logger.Warn("Could not close existing instance PID=" + p.Id + " (likely elevated): " + exKill.Message);
                        } finally {
                            p.Dispose();
                        }
                    }
                }
            } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new OverlayForm(config, tradeService, ocr, statMatrix, rules, baseDir, buildProfile)) {
                Application.Run(form);
            }
            return 0;
        }

        private static int RunClipboardVerification(AppConfig config, TradeService tradeService, StatMatrix statMatrix, List<DecodedTradeRule> rules) {
            Logger.Info("=== Clipboard Parser & Evaluator Verification (Exiled Exchange 2 Mode) ===");
            string league = rules.Count > 0 ? rules[0].League : "Conquerors of Wraeclast";
            var rates = tradeService.FetchLiveCurrencyRates(league);
            Logger.Info("Live rates (" + league + "): " + rates.ToShortSummary());
            foreach (var r in rules) {
                var snap = tradeService.FetchFreshPriceSnapshot(r);
                Logger.Info("Snapshot [" + r.Name + "]: " + snap.ToShortSummary());
            }

            var samples = new Tuple<string, string>[] {
                Tuple.Create("User Oblivion Circle Ring (Ctrl+Alt+C format!)", @"Item Class: Rings
Rarity: Rare
Oblivion Circle
Amethyst Ring
--------
Requirements:
Level: 54
--------
Item Level: 73
--------
{ Implicit Modifier }
+7(7-13)% to Chaos Resistance (implicit)
--------
{ Prefix Modifier ""Flaming"" (Tier: 5) — Damage, Elemental, Fire, Attack }
Adds 11(10-14) to 24(21-28) Fire damage to Attacks
{ Prefix Modifier ""Frigid"" (Tier: 4) — Damage, Elemental, Cold, Attack }
Adds 13(11-15) to 21(18-24) Cold damage to Attacks
{ Prefix Modifier ""Virile"" (Tier: 2) — Life }
+134(120-139) to maximum Life
{ Suffix Modifier ""of Excavation"" (Tier: 2) — Drop }
18(16-20)% increased Rarity of Items found
{ Suffix Modifier ""of the Rainbow"" (Tier: 1) — Elemental, Resistance }
+15(13-16)% to all Elemental Resistances
{ Suffix Modifier ""of the Storm"" (Tier: 2) — Elemental, Lightning, Resistance }
+32(31-35)% to Lightning Resistance"),

                Tuple.Create("Pragmatism 2x3 (Ctrl+Alt+C format!)", @"Item Class: Body Armours
Rarity: Unique
Pragmatism
Maji Platemail
--------
Quality: +20% (augmented)
Armour: 1356 (augmented)
Evasion Rating: 1235 (augmented)
--------
Requirements:
Level: 65
Str: 67
Dex: 67
--------
Sockets: S S
--------
Item Level: 82
--------
20% increased Armour, Evasion and Energy Shield (rune)
5% increased maximum Life (rune)
--------
{ Explicit Modifier }
253(150-250)% increased Armour and Evasion
{ Explicit Modifier }
+11(10-15)% to all Elemental Resistances
{ Explicit Modifier }
+17(13-19)% to Chaos Resistance
{ Explicit Modifier }
+3 Charm Slots
Charms cannot be Used
Grants Wildwood Empowerment Bonuses based on your Charms
--------
Corrupted"),

                Tuple.Create("Rare 2H Sword (Ctrl+Alt+C format, 562 pDPS!)", @"Item Class: Two Hand Swords
Rarity: Rare
Demon Skewer
Ezomyte Greatsword
--------
Quality: +20% (augmented)
Physical Damage: 340-785 (augmented)
Lightning Damage: 2-102 (augmented)
Critical Hit Chance: 7.50%
Attacks per Second: 1.00
--------
Requirements:
Level: 73
Str: 171
Dex: 62
--------
Sockets: S S
--------
Item Level: 79
--------
{ Implicit Modifier }
Can have 1 additional Crafted Modifier (implicit)
--------
{ Prefix Modifier ""Merciless"" (Tier: 1) }
155(150-169)% increased Physical Damage
{ Prefix Modifier ""Tempered"" (Tier: 2) }
Adds 22(18-26) to 48(40-55) Physical Damage
{ Prefix Modifier ""Shocking"" (Tier: 2) }
Adds 2(1-5) to 102(90-115) Lightning Damage
{ Suffix Modifier ""of the Titan"" (Tier: 2) }
+29(28-32) to Strength
{ Suffix Modifier ""of Mastery"" (Tier: 2) }
+3 to Level of all Attack Skills"),

                Tuple.Create("Unusable Unique Sword Warning Header", @"You cannot use this item. Its stats will be ignored
--------
Item Class: One Hand Swords
Rarity: Unique
Greentusk
Sanctuary Sword
--------
Requirements:
Level: 10
--------
Item Level: 78
--------
Adds 10(8-12) to 18(15-20) Physical Damage"),

                Tuple.Create("Normal High-Level Talisman (2x2)", @"Item Class: Talismans
Rarity: Normal
Exceptional Ashbark Talisman
--------
Physical Damage: 51-107
Fire Damage: 22-45
Critical Hit Chance: 8.00%
Attacks per Second: 1.20
--------
Requirements:
Level: 72
Str: 141
Int: 101
--------
Item Level: 79
--------
50% increased Flammability Magnitude (implicit)")
            };

            foreach (var s in samples) {
                if (!ClipboardItemParser.LooksLikePoeItem(s.Item2)) {
                    Logger.Info("[" + s.Item1 + "] -> IGNORED (not a PoE2 item)");
                    continue;
                }
                var parsed = ClipboardItemParser.ParseClipboardText(s.Item2);
                var eval = ItemParser.EvaluateItem(parsed, rules, config, tradeService, statMatrix, "StashQuad", 0, 0, parsed.SlotWidth, parsed.SlotHeight, Rectangle.Empty);
                Logger.Info(string.Format("[{0}] '{1}' / '{2}' [{3} {4} {5}x{6} iLvl={7} req={8} dps={9} ar={10} ev={11}] -> {12} ({13})",
                    s.Item1, parsed.Title, parsed.BaseType, parsed.Rarity, parsed.Category,
                    parsed.SlotWidth, parsed.SlotHeight,
                    parsed.ItemLevel.HasValue ? parsed.ItemLevel.Value.ToString() : "-",
                    parsed.RequiresLevel.HasValue ? parsed.RequiresLevel.Value.ToString() : "-",
                    parsed.TotalDps, parsed.Armour, parsed.Evasion,
                    eval.Verdict, eval.Reason));
            }
            return 0;
        }

        private static int RunMultiSlotVerification(
            AppConfig config,
            TradeService tradeService,
            OcrEngineWrapper ocr,
            StatMatrix statMatrix,
            List<DecodedTradeRule> rules,
            string[] args) {

            Logger.Info("=== Multi-Slot & Anti-Hallucination Verification ===");
            string league = rules.Count > 0 ? rules[0].League : "Conquerors of Wraeclast";
            var rates = tradeService.FetchLiveCurrencyRates(league);
            Logger.Info("Live rates (" + league + "): " + rates.ToShortSummary());
            foreach (var r in rules) {
                var snap = tradeService.FetchFreshPriceSnapshot(r);
                Logger.Info("Snapshot [" + r.Name + "]: " + snap.ToShortSummary());
            }

            // args: --test-multislot <no_hover_12x12> <belt_quad> <pragmatism_12x12> <pragmatism_quad> <talisman_quad> [--out <png>]
            var testCases = new Tuple<string, string, Point, bool>[] {
                Tuple.Create("NoHover_12x12_EmptyCheck", args[1], new Point(335, 397), true),
                Tuple.Create("Belt_2x1_Quad", args[2], new Point(515, 405), true),
                Tuple.Create("Pragmatism_2x3_12x12", args[3], new Point(320, 515), true),
                Tuple.Create("Pragmatism_2x3_Quad", args[4], new Point(535, 520), true),
                Tuple.Create("Talisman_2x2_Quad", args[5], new Point(565, 330), true)
            };

            string previewOut = null;
            for (int i = 0; i < args.Length - 1; i++) {
                if (args[i] == "--out") previewOut = args[i + 1];
            }

            var quadResults = new List<CellEvalResult>();
            foreach (var tc in testCases) {
                using (var bmp = new Bitmap(tc.Item2)) {
                    bool? isQuad = ocr.DetectStashIsQuad(bmp, config.StashQuad, config.ReferenceResolution.Width, config.ReferenceResolution.Height);
                    GridConfig grid = (isQuad.HasValue && !isQuad.Value) ? config.StashNormal : config.StashQuad;

                    int col, row;
                    Rectangle cellRect;
                    grid.TryGetCell(tc.Item3, bmp.Width, bmp.Height, config.ReferenceResolution.Width, config.ReferenceResolution.Height, out col, out row, out cellRect);

                    var ocrRes = ocr.RecognizeFromFullBitmap(bmp, cellRect, tc.Item4, null);
                    if (!ocrRes.HasTooltip) {
                        Logger.Info(string.Format("[{0}] Grid={1} (autoQuad={2}) -> NO TOOLTIP ({3})",
                            tc.Item1, grid.Name, isQuad, ocrRes.SkipReason));
                        continue;
                    }

                    var parsed = (ocrRes.LineInfos != null && ocrRes.LineInfos.Count > 0)
                    ? ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity)
                    : ItemParser.Parse(ocrRes.Lines, ocrRes.DetectedRarity);
                    if (string.IsNullOrEmpty(parsed.Category) || !parsed.HasItemBodyIndicators) {
                        Logger.Warn(string.Format("[{0}] Grid={1} -> REJECTED non-item (cat={2}, bodyOk={3}) lines=[{4}]",
                            tc.Item1, grid.Name, parsed.Category ?? "NONE", parsed.HasItemBodyIndicators, string.Join(" | ", ocrRes.Lines.ToArray())));
                        continue;
                    }

                    int startCol, startRow;
                    ocr.EstimateMultiSlotPlacement(
                        bmp, grid, config.ReferenceResolution.Width, config.ReferenceResolution.Height,
                        col, row, parsed.SlotWidth, parsed.SlotHeight, ocrRes.TooltipBoxScreen,
                        out startCol, out startRow);

                    Rectangle itemRect = grid.GetMultiCellRect(
                        startCol, startRow, parsed.SlotWidth, parsed.SlotHeight,
                        bmp.Width, bmp.Height, config.ReferenceResolution.Width, config.ReferenceResolution.Height);

                    var eval = ItemParser.EvaluateItem(
                        parsed, rules, config, tradeService, statMatrix,
                        grid.Name, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, itemRect);

                    Logger.Info(string.Format("[{0}] Grid={1} (autoQuad={2}) Cell=({3},{4} {5}x{6}) OCR={7}ms | Title='{8}' Base='{9}' Cat={10} Rarity={11} Req={12} | Verdict={13} ({14})",
                        tc.Item1, grid.Name, isQuad, startCol, startRow, parsed.SlotWidth, parsed.SlotHeight,
                        ocrRes.ElapsedMs, parsed.Title, parsed.BaseType, parsed.Category, parsed.Rarity,
                        parsed.RequiresLevel.HasValue ? parsed.RequiresLevel.Value.ToString() : "-",
                        eval.Verdict, eval.Reason));

                    if (grid.Name == "StashQuad") {
                        quadResults.Add(eval);
                    }
                }
            }

            if (!string.IsNullOrEmpty(previewOut) && File.Exists(args[2])) {
                // Draw multi-slot quad results onto the Quad Stash screenshot (using args[4] or earlier quad base)
                using (var bg = new Bitmap(args[4]))
                using (var g = Graphics.FromImage(bg)) {
                    string summary = rules.Count > 0 && rules[0].Snapshot != null
                        ? rules[0].Snapshot.ToShortSummary() + " | " + rates.ToShortSummary()
                        : rates.ToShortSummary();
                    CellEvalResult last = quadResults.Count > 0 ? quadResults[quadResults.Count - 1] : null;
                    OverlayForm.DrawOverlay(g, bg.Width, bg.Height, config, true, true, "GFN OCR", summary, quadResults, last);
                    bg.Save(previewOut, ImageFormat.Png);
                }
                Logger.Info("Multi-slot preview saved to: " + previewOut);
            }

            return 0;
        }

        private static int RunGfnShotVerification(
            AppConfig config,
            TradeService tradeService,
            OcrEngineWrapper ocr,
            StatMatrix statMatrix,
            BuildProfile buildProfile,
            List<DecodedTradeRule> rules,
            string[] args) {

            string imgPath = args[1];
            int cx = int.Parse(args[2]);
            int cy = int.Parse(args[3]);
            string previewOut = null;
            for (int i = 4; i < args.Length - 1; i++) {
                if (args[i] == "--out") previewOut = args[i + 1];
            }

            var cursor = new Point(cx, cy);
            using (var bmp = new Bitmap(imgPath)) {
                int sw = bmp.Width, sh = bmp.Height;
                int rw = config.ReferenceResolution.Width, rh = config.ReferenceResolution.Height;
                bool isLeftPanel = cursor.X < sw / 2;
                bool useQuad = true;
                GridConfig activeGrid = null;
                int col = -1, row = -1;
                Rectangle cellRect = new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                Rectangle tmpCell;

                bool freeGreen = false;
                Rectangle freeItemRect = Rectangle.Empty;
                if (config.Inventory != null && config.Inventory.Enabled &&
                    config.Inventory.TryGetCell(cursor, sw, sh, rw, rh, out col, out row, out tmpCell)) {
                    activeGrid = config.Inventory;
                    cellRect = tmpCell;
                    isLeftPanel = false;
                } else {
                    bool? isQuad = ocr.DetectStashIsQuad(bmp, config.StashQuad, rw, rh);
                    if (isQuad.HasValue) useQuad = isQuad.Value;
                    GridConfig stash = useQuad ? config.StashQuad : config.StashNormal;
                    if (stash != null && stash.TryGetCell(cursor, sw, sh, rw, rh, out col, out row, out tmpCell)) {
                        Rectangle fr;
                        if (ocr.TryDetectFreeGreenHoverBox(bmp, cursor, out fr) &&
                            (fr.Bottom > stash.GetScaledBounds(sw, sh, rw, rh).Bottom + 4 || Math.Abs(fr.Top - tmpCell.Top) > 10)) {
                            freeGreen = true;
                            freeItemRect = fr;
                            cellRect = fr;
                            isLeftPanel = true;
                        } else {
                            activeGrid = stash;
                            cellRect = tmpCell;
                            isLeftPanel = true;
                        }
                    } else if (ocr.TryDetectFreeGreenHoverBox(bmp, cursor, out freeItemRect)) {
                        freeGreen = true;
                        cellRect = freeItemRect;
                    }
                }

                var ocrRes = ocr.RecognizeFromFullBitmap(bmp, cellRect, isLeftPanel, null);
                Console.WriteLine("IMAGE=" + Path.GetFileName(imgPath) + " cursor=" + cursor + " stashQuad=" + useQuad + " freeGreen=" + freeGreen + " freeRect=" + freeItemRect + " hasTooltip=" + ocrRes.HasTooltip + " elapsedMs=" + ocrRes.ElapsedMs);
                if (!ocrRes.HasTooltip) {
                    Console.WriteLine("SKIP=" + ocrRes.SkipReason);
                    return 2;
                }
                Console.WriteLine("BOX=" + ocrRes.TooltipBoxScreen + " detectedRarity=" + ocrRes.DetectedRarity);
                Console.WriteLine("LINES=[" + string.Join(" | ", ocrRes.Lines.ToArray()) + "]");

                var parsed = (ocrRes.LineInfos != null && ocrRes.LineInfos.Count > 0)
                    ? ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity)
                    : ItemParser.Parse(ocrRes.Lines, ocrRes.DetectedRarity);
                Console.WriteLine(string.Format("PARSED title='{0}' base='{1}' cat='{2}' rarity={3} bodyOk={4} iLvl={5} req={6} {7}P/{8}S gT1={9} gT2={10} roll={11:0}% mods={12}",
                    parsed.Title, parsed.BaseType, parsed.Category ?? "NONE", parsed.Rarity, parsed.HasItemBodyIndicators,
                    parsed.ItemLevel.HasValue ? parsed.ItemLevel.Value.ToString() : "-",
                    parsed.RequiresLevel.HasValue ? parsed.RequiresLevel.Value.ToString() : "-",
                    parsed.PrefixCount, parsed.SuffixCount, parsed.GameTier1Count, parsed.GameTier2Count,
                    parsed.AvgRollPercentile, parsed.ModLines.Count));

                if (string.IsNullOrEmpty(parsed.Category) || !parsed.HasItemBodyIndicators) {
                    Console.WriteLine("REJECTED!");
                    return 3;
                }

                Rectangle itemRect = activeGrid != null
                    ? activeGrid.GetMultiCellRect(col, row, parsed.SlotWidth, parsed.SlotHeight, sw, sh, rw, rh)
                    : Rectangle.Empty;
                var eval = ItemParser.EvaluateItem(parsed, rules, config, tradeService, statMatrix,
                    activeGrid != null ? activeGrid.Name : "OutsideGrid", col, row, parsed.SlotWidth, parsed.SlotHeight, itemRect, buildProfile);
                Console.WriteLine("EVAL verdict=" + eval.Verdict + " reason=" + eval.Reason +
                    (eval.BuildFit != null ? " | BUILD=" + eval.BuildFit.Grade + " (" + eval.BuildFit.BadgeText + ": " + eval.BuildFit.SummaryRu + ")" : ""));

                if (!string.IsNullOrEmpty(previewOut)) {
                    // Render new User-Friendly Floating UI preview with realistic Pragmatism / Demon Skewer card + slot badges!
                    var demoList = new List<CellEvalResult>();
                    if (!itemRect.IsEmpty) demoList.Add(eval);

                    var pragRect = config.Inventory.GetMultiCellRect(3, 0, 2, 3, sw, sh, rw, rh);
                    var pragDemo = new CellEvalResult {
                        GridName = "Inventory", Col = 3, Row = 0, SpanCols = 2, SpanRows = 3,
                        CellRect = pragRect,
                        Verdict = EvalVerdict.SellNow,
                        ShortSlotTag = "20d",
                        PriceBig = "~20 div",
                        PriceSub = "~540c • низ: 16 div",
                        FriendlyTip = "Уник с учётом твоих роллов (S-Tier) — не отдавай по низу рынка (16 div)!",
                        BuildFit = new BuildFitAssessment {
                            Enabled = true,
                            BuildName = "Eviscerate Master at Arms",
                            Grade = BuildFitGrade.BiS,
                            Score = 95,
                            BadgeText = "★ БИЛД-УНИК",
                            SummaryRu = "Ключевой уник для Eviscerate Master at Arms (Pragmatism)"
                        },
                        Item = new ParsedItem {
                            Title = "PRAGMATISM", BaseType = "MAJI PLATEMAIL", Category = "BODY ARMOUR",
                            Rarity = ItemRarity.Unique, RequiresLevel = 65, ArmourQ20 = 1356, EvasionQ20 = 1235, IsCorrupted = true
                        },
                        Matrix = new MatrixAssessment {
                            Grade = "S", TotalScore = 138,
                            ScoredMods = new List<ScoredMod> {
                                new ScoredMod { Tier = "T1", Name = "+Charm Slots (Global)", RolledValue = 3 },
                                new ScoredMod { Tier = "T1", Name = "Energy Shield / Evasion / Armour %", RolledValue = 253 },
                                new ScoredMod { Tier = "T2", Name = "Chaos Resistance", RolledValue = 17 },
                                new ScoredMod { Tier = "T2", Name = "All Elemental Resistances", RolledValue = 11 }
                            }
                        }
                    };
                    demoList.Add(pragDemo);

                    var swordRect = config.Inventory.GetMultiCellRect(9, 1, 2, 4, sw, sh, rw, rh);
                    demoList.Add(new CellEvalResult {
                        GridName = "Inventory", Col = 9, Row = 1, SpanCols = 2, SpanRows = 4,
                        CellRect = swordRect, Verdict = EvalVerdict.SellNow, ShortSlotTag = "70c"
                    });

                    // Simulate exact Windows TransparencyKey=Color.Magenta binary compositing!
                    using (var layer = new Bitmap(sw, sh, PixelFormat.Format32bppArgb)) {
                        using (var lg = Graphics.FromImage(layer)) {
                            lg.Clear(Color.Magenta);
                            OverlayForm.DrawOverlay(lg, sw, sh, config, useQuad, true, "GFN OCR",
                                "1 div = 25c  •  1c = 12ex", demoList, pragDemo);
                        }
                        layer.MakeTransparent(Color.Magenta);
                        using (var g = Graphics.FromImage(bmp)) {
                            g.DrawImageUnscaled(layer, 0, 0);
                        }
                    }
                    bmp.Save(previewOut, ImageFormat.Png);
                    Console.WriteLine("PREVIEW=" + previewOut);
                }
            }
            return 0;
        }

        private class RegCase {
            public string Name;
            public string Path;
            public int Cx, Cy;
            public string ExpectedGrid; // "StashQuad", "StashNormal", "Inventory"
            public int ExpCol, ExpRow, ExpW, ExpH;
            public string ExpCat; // null to skip OCR assert (e.g. screenshot with overlay line over text)
            public ItemRarity? ExpRarity; // optional strict rarity check (e.g. Unique Polcirkeln!)
            public bool CheckGreen;
        }

        private static RegCase[] GetAllRegressionCases() {
            string attDir = @"C:\Users\pnpul\.t3\userdata\attachments\";
            return new RegCase[] {
                new RegCase { Name="EagleStinger_Sword_2x4_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-30805770-b163-4557-8b9f-db2fce5c8287.png", Cx=405, Cy=480, ExpectedGrid="StashQuad", ExpCol=14, ExpRow=12, ExpW=2, ExpH=4, ExpCat="TWO HAND SWORD", CheckGreen=true },
                new RegCase { Name="BalancedLongsword_Norm_2x4_Q", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-83925542-b585-4be3-9f58-b4989b3f7b88.png", Cx=568, Cy=471, ExpectedGrid="StashQuad", ExpCol=20, ExpRow=12, ExpW=2, ExpH=4, ExpCat="TWO HAND SWORD", CheckGreen=true },
                new RegCase { Name="OblivionBite_Sword_2x4_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-93ae3232-bdbc-4741-9c70-1f69e4521286.png", Cx=615, Cy=465, ExpectedGrid="StashQuad", ExpCol=22, ExpRow=12, ExpW=2, ExpH=4, ExpCat="TWO HAND SWORD", CheckGreen=true },
                new RegCase { Name="VengeanceIdol_Amulet_1x1_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-6ee4f6ba-1191-4f1a-a82b-dbf3d107e9d6.png", Cx=136, Cy=585, ExpectedGrid="StashQuad", ExpCol=4, ExpRow=17, ExpW=1, ExpH=1, ExpCat="AMULET", CheckGreen=true },
                new RegCase { Name="BurnishedRubyRing_1x1_Norm", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-98b1833f-6986-476c-9ab5-33f1d91137da.png", Cx=195, Cy=290, ExpectedGrid="StashNormal", ExpCol=3, ExpRow=3, ExpW=1, ExpH=1, ExpCat="RING", CheckGreen=true },
                new RegCase { Name="Belt_2x1_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-844810e5-5b4c-4fe3-924b-6d4533d82dc1.png", Cx=515, Cy=405, ExpectedGrid="StashQuad", ExpCol=18, ExpRow=10, ExpW=2, ExpH=1, ExpCat="BELT", CheckGreen=true },
                new RegCase { Name="Pragmatism_2x3_Norm", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-4528e5a9-6dd3-46cc-84ee-b877df11f9ef.png", Cx=320, Cy=515, ExpectedGrid="StashNormal", ExpCol=4, ExpRow=5, ExpW=2, ExpH=3, ExpCat="BODY ARMOUR", CheckGreen=true },
                new RegCase { Name="Pragmatism_2x3_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-44ecd566-2fa0-46e7-ae1c-613e282b6b35.png", Cx=535, Cy=520, ExpectedGrid="StashQuad", ExpCol=19, ExpRow=12, ExpW=2, ExpH=3, ExpCat="BODY ARMOUR", CheckGreen=true },
                new RegCase { Name="Talisman_2x2_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-fb2cf5c0-0d0f-485c-8eac-1f5f85c2c087.png", Cx=565, Cy=330, ExpectedGrid="StashQuad", ExpCol=20, ExpRow=6, ExpW=2, ExpH=2, ExpCat="TALISMAN", CheckGreen=true },
                new RegCase { Name="GoldAmulet_1x1_Norm", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-129d30d7-12c6-4766-bc53-bb61d1d54107.png", Cx=609, Cy=467, ExpectedGrid="StashNormal", ExpCol=11, ExpRow=6, ExpW=1, ExpH=1, ExpCat=null, CheckGreen=true },
                new RegCase { Name="AmberAmulet_1x1_Norm", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-bbee747c-7786-4f7f-bc0d-c28076b81dbd.png", Cx=615, Cy=415, ExpectedGrid="StashNormal", ExpCol=11, ExpRow=5, ExpW=1, ExpH=1, ExpCat=null, CheckGreen=true },
                new RegCase { Name="PearlRing_1x1_Norm", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-8f9d24b0-d1cf-4dbf-a82e-cf13addcd15f.png", Cx=145, Cy=205, ExpectedGrid="StashNormal", ExpCol=2, ExpRow=1, ExpW=1, ExpH=1, ExpCat="RING", CheckGreen=true },
                new RegCase { Name="InvJewel_1x1_Inventory", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-0b5b0579-0c10-4624-b869-91fff83f6b31.png", Cx=1355, Cy=720, ExpectedGrid="Inventory", ExpCol=1, ExpRow=2, ExpW=1, ExpH=1, ExpCat="JEWEL", CheckGreen=true },
                new RegCase { Name="AltJewel_iLvl81_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-f6f6c847-0dcc-4f51-963d-8d4197831aa7.png", Cx=190, Cy=355, ExpectedGrid="StashQuad", ExpCol=6, ExpRow=8, ExpW=1, ExpH=1, ExpCat="JEWEL", CheckGreen=false },
                new RegCase { Name="NoHover_12x12_Empty", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-79f80004-e2c5-49a1-9942-ca3e019316bf.png", Cx=335, Cy=397, ExpectedGrid="StashNormal", ExpCol=-1, ExpRow=-1, ExpW=0, ExpH=0, ExpCat="NONE", CheckGreen=false },
                // 4 new PoE2 1.0 Alt-Inspect + Color Segmentation screenshots (Storm Mitts, Apocalypse Slicer, Pragmatism, Flanged Mace)
                new RegCase { Name="StormMitts_CoW_Abyss_Rune", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-4b47d5a3-41bd-4ff0-926d-7733be10b15a.png", Cx=1455, Cy=420, ExpectedGrid="Equipped", ExpCol=-1, ExpRow=-1, ExpW=0, ExpH=0, ExpCat="GLOVES", CheckGreen=false },
                new RegCase { Name="ApocalypseSlicer_CoW_Crafted", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-c61a8e58-0a2a-448e-9a88-a0f37fbc19d0.png", Cx=1395, Cy=300, ExpectedGrid="Equipped", ExpCol=-1, ExpRow=-1, ExpW=0, ExpH=0, ExpCat="TWO HAND SWORD", CheckGreen=false },
                new RegCase { Name="Pragmatism_Equipped_Flavor", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-23d6e8bc-1f67-43a3-964c-86f3b0fdf83c.png", Cx=1580, Cy=340, ExpectedGrid="Equipped", ExpCol=-1, ExpRow=-1, ExpW=0, ExpH=0, ExpCat="BODY ARMOUR", CheckGreen=false },
                new RegCase { Name="FlangedMace_Normal_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-20895e62-2e38-476c-b06a-6d061a2aa43a.png", Cx=618, Cy=420, ExpectedGrid="StashQuad", ExpCol=22, ExpRow=9, ExpW=2, ExpH=3, ExpCat="ONE HAND MACE", CheckGreen=true },
                // 2 new green-cursor & wide Unique tooltip screenshots (Maelstrom Knot Pearl Ring + Polcirkeln Unique Sapphire Ring)
                new RegCase { Name="MaelstromKnot_GreenCursor_Q", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-30d7ade6-81ed-45f0-927a-742820fb9cfd.png", Cx=133, Cy=348, ExpectedGrid="StashQuad", ExpCol=4, ExpRow=8, ExpW=1, ExpH=1, ExpCat="RING", ExpRarity=ItemRarity.Rare, CheckGreen=true },
                new RegCase { Name="Polcirkeln_Unique_GreenCur_Q", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-cd190228-4129-4365-a9dd-81396fdbae49.png", Cx=343, Cy=344, ExpectedGrid="StashQuad", ExpCol=12, ExpRow=8, ExpW=1, ExpH=1, ExpCat="RING", ExpRarity=ItemRarity.Unique, CheckGreen=true },
                // Live DebugBridge capture #271: Brimstone Eye Pearl Ring at Quad (6,5) whose tooltip grazed cellCenter.Y!
                new RegCase { Name="BrimstoneEye_Row5_Graze_Q", Path=@"E:\Code\t3-windows-agent\poe2-loot-companion\cache\reg_brimstone_eye_row5.png", Cx=183, Cy=264, ExpectedGrid="StashQuad", ExpCol=6, ExpRow=5, ExpW=1, ExpH=1, ExpCat="RING", ExpRarity=ItemRarity.Rare, CheckGreen=true },
                // Real user screenshots: Brood Gyre Triple Ele% Ring (Quad, old overlay red border covers green hover) & Apocalypse Slicer 2x4 Sword (Inventory)
                new RegCase { Name="BroodGyre_TripleElePct_Quad", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-ceff1b3b-dc9d-4771-99fb-9c76d5502e4f.png", Cx=320, Cy=486, ExpectedGrid="StashQuad", ExpCol=11, ExpRow=13, ExpW=1, ExpH=1, ExpCat="RING", ExpRarity=ItemRarity.Rare, CheckGreen=false },
                new RegCase { Name="ApocalypseSlicer_Inv_2x4", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-6c61e9f6-98b3-4d03-a8c9-c5854322705b.png", Cx=1335, Cy=720, ExpectedGrid="Inventory", ExpCol=0, ExpRow=1, ExpW=2, ExpH=4, ExpCat="TWO HAND SWORD", ExpRarity=ItemRarity.Rare, CheckGreen=true },
                new RegCase { Name="DemonSkewer_Inv_2x4_Alt", Path=attDir+"209f1d8a-23ef-472f-aad6-4cee4e0c92a0-13e94ab8-9b4e-44c5-9efb-9aa97af03ad9.png", Cx=1340, Cy=680, ExpectedGrid="Inventory", ExpCol=0, ExpRow=0, ExpW=2, ExpH=4, ExpCat="TWO HAND SWORD", ExpRarity=ItemRarity.Rare, CheckGreen=true }
            };
        }

        private static int RunFullGreenAndOcrRegression(AppConfig config, OcrEngineWrapper ocr, string[] args) {
            string outDir = args.Length >= 2 ? args[1] : null;
            var cases = GetAllRegressionCases();

            int rw = config.ReferenceResolution.Width, rh = config.ReferenceResolution.Height;
            int passed = 0, failed = 0;
            Console.WriteLine("=== FULL GREEN-BACKDROP & OCR REGRESSION SUITE (" + cases.Length + " REAL SCREENSHOTS) ===");

            foreach (var tc in cases) {
                if (!File.Exists(tc.Path)) {
                    Console.WriteLine("SKIP (missing): " + tc.Name);
                    continue;
                }
                using (var bmp = new Bitmap(tc.Path)) {
                    var cursor = new Point(tc.Cx, tc.Cy);
                    bool isInv = tc.ExpectedGrid == "Inventory";
                    bool isEquipped = tc.ExpectedGrid == "Equipped";
                    bool isLeft = !isInv && !isEquipped;
                    int c0 = -1, r0 = -1, w = 0, h = 0;
                    Rectangle itemRect = Rectangle.Empty;
                    bool greenOk = false;
                    string detGrid = tc.ExpectedGrid;

                    if (isInv) {
                        bool dummy;
                        greenOk = ocr.TryDetectGreenHoverBox(bmp, config.Inventory, rw, rh, cursor, false, null, out c0, out r0, out w, out h, out itemRect, out dummy);
                        detGrid = "Inventory";
                    } else if (!isEquipped) {
                        bool? detQ = ocr.DetectStashIsQuad(bmp, config.StashQuad, rw, rh);
                        bool infQ;
                        greenOk = ocr.TryDetectGreenHoverBox(bmp, config.StashQuad, rw, rh, cursor, true, detQ, out c0, out r0, out w, out h, out itemRect, out infQ);
                        if (greenOk) detGrid = infQ ? "StashQuad" : "StashNormal";
                        else detGrid = (detQ.HasValue && detQ.Value) ? "StashQuad" : "StashNormal";
                    }

                    // Test OCR using the detected itemRect (just like live OverlayForm!)
                    string err = "";
                    bool gridPass = true;
                    bool ocrPass = true;
                    string catGot = "-";
                    string extraInfo = "";
                    TooltipOcrResult lastOcr = null;
                    if (tc.ExpCat != null) {
                        Rectangle cellForOcr = !itemRect.IsEmpty
                            ? itemRect
                            : new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                        var ocrRes = ocr.RecognizeFromFullBitmap(bmp, cellForOcr, isLeft, null, true);
                        lastOcr = ocrRes;
                        if (tc.ExpCat == "NONE") {
                            if (ocrRes.HasTooltip) {
                                var p = ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity);
                                bool accepted = !string.IsNullOrEmpty(p.Category) && p.HasItemBodyIndicators;
                                catGot = accepted ? ("FALSE_" + p.Category) : "REJECTED_OK";
                                if (accepted) { ocrPass = false; err += "FALSE_ITEM_ON_EMPTY "; }
                            } else {
                                catGot = "NONE";
                            }
                        } else {
                            if (!ocrRes.HasTooltip) {
                                ocrPass = false; catGot = "NO_TOOLTIP"; err += "OCR_NO_TOOLTIP ";
                            } else {
                                var p = ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity);
                                catGot = p.Category ?? "NONE";
                                extraInfo = string.Format("R={0} m={1} rune={2} des={3} crft={4} cow={5} trim={6}",
                                    p.Rarity, p.ModLines.Count, p.RuneLines.Count,
                                    p.HasDesecratedMod ? 1 : 0, p.HasCraftedMod ? 1 : 0, p.HasForgemarkedMod ? 1 : 0,
                                    ocrRes.FlavorTrimmed ? ocrRes.TrimmedPixelsY : 0);
                                if (greenOk && isLeft && !string.IsNullOrEmpty(p.Category)) {
                                    bool qFlag = (detGrid == "StashQuad");
                                    OcrEngineWrapper.RefineStashGridWithCategory(p.Category, ref qFlag, ref c0, ref r0, ref w, ref h);
                                    detGrid = qFlag ? "StashQuad" : "StashNormal";
                                }
                                if (!string.Equals(catGot, tc.ExpCat, StringComparison.OrdinalIgnoreCase) || !p.HasItemBodyIndicators) {
                                    ocrPass = false;
                                    err += string.Format("OCR_CAT({0},body={1} != {2}) ", catGot, p.HasItemBodyIndicators, tc.ExpCat);
                                }
                                if (tc.ExpRarity.HasValue && p.Rarity != tc.ExpRarity.Value) {
                                    ocrPass = false;
                                    err += string.Format("OCR_RARITY({0} != {1}) ", p.Rarity, tc.ExpRarity.Value);
                                }
                            }
                        }
                    }

                    // Re-check gridPass after category cross-check (mirrors live OverlayForm order!)
                    gridPass = true;
                    if (tc.CheckGreen) {
                        if (!greenOk) { gridPass = false; err += "GREEN_NOT_FOUND "; }
                        if (detGrid != tc.ExpectedGrid) { gridPass = false; err += "GRID(" + detGrid + "!=" + tc.ExpectedGrid + ") "; }
                        if (c0 != tc.ExpCol || r0 != tc.ExpRow || w != tc.ExpW || h != tc.ExpH) {
                            gridPass = false;
                            err += string.Format("BOX({0},{1} {2}x{3} != {4},{5} {6}x{7}) ", c0, r0, w, h, tc.ExpCol, tc.ExpRow, tc.ExpW, tc.ExpH);
                        }
                    } else if (tc.ExpCat == "NONE") {
                        if (greenOk) { gridPass = false; err += "FALSE_GREEN_ON_EMPTY "; }
                    }

                    bool ok = gridPass && ocrPass;
                    if (ok) passed++; else failed++;
                    Console.WriteLine(string.Format("[{0}] {1,-30} | grid={2,-11} box=({3,2},{4,2} {5}x{6}) | cat={7,-14} {8} {9}",
                        ok ? "PASS" : "FAIL", tc.Name, detGrid, c0, r0, w, h, catGot, extraInfo, err));
                    if (!ocrPass && lastOcr != null) {
                        Console.WriteLine("   DEBUG OCR box=" + lastOcr.TooltipBoxScreen + " lines=[" + string.Join(" | ", lastOcr.Lines.ToArray()) + "]");
                    }

                    // Save annotated visual proof for the 3 newest hovered screenshots
                    if (!string.IsNullOrEmpty(outDir) && !itemRect.IsEmpty &&
                        (tc.Name.StartsWith("OblivionBite") || tc.Name.StartsWith("VengeanceIdol") || tc.Name.StartsWith("BurnishedRuby"))) {
                        if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
                        using (var g = Graphics.FromImage(bmp))
                        using (var pen = new Pen(Color.FromArgb(255, 0, 230, 120), 3f))
                        using (var font = new Font("Segoe UI", 9f, FontStyle.Bold))
                        using (var bg = new SolidBrush(Color.FromArgb(255, 14, 18, 26)))
                        using (var fg = new SolidBrush(Color.FromArgb(255, 0, 230, 120))) {
                            g.DrawRectangle(pen, itemRect);
                            string tag = string.Format("{0} ({1}x{2})", detGrid == "StashQuad" ? "24x24" : "12x12", w, h);
                            g.FillRectangle(bg, itemRect.X, Math.Max(0, itemRect.Y - 20), 115, 19);
                            g.DrawString(tag, font, fg, itemRect.X + 3, Math.Max(0, itemRect.Y - 19));
                        }
                        bmp.Save(Path.Combine(outDir, "reg_" + tc.Name + ".png"), ImageFormat.Png);
                    }
                }
            }

            Console.WriteLine(string.Format("=== REGRESSION SUMMARY: {0} PASSED / {1} FAILED (Total {2}) ===", passed, failed, passed + failed));
            return failed == 0 ? 0 : 1;
        }

        private class ParserCase {
            public string Name;
            public ItemRarity HeaderRarity;
            public string[] Lines;
            public ItemRarity ExpRarity;
            public int? ExpItemLevel;
            public int? ExpReqLevel;
            public EvalVerdict ExpVerdict;
            public string ExpTitleNotEq; // ensure Title is NOT noise like "IMPLICIT"/"Expedition"/"PREFIW"
            public BuildFitGrade? ExpBuildFit; // optional assertion for personal build profile
        }

        private static int RunParserLogRegression(AppConfig config, TradeService tradeService, StatMatrix statMatrix, BuildProfile buildProfile, List<DecodedTradeRule> rules) {
            var cases = new ParserCase[] {
                // Exact log line 1508: Magic Amulet iLvl=81, Req=60 -> was falsely called "low-lvl/base"!
                new ParserCase {
                    Name = "AmberAmulet_Magic_iLvl81_Req60",
                    HeaderRarity = ItemRarity.Magic,
                    Lines = new[] { "2", "3", "4", "IMPLICIT", "PREFIX", "SUFFIX", "UNASSAILABLE AMBER AMULET OF IMMORTALITY", "AMULET: ITEM LEVEL 81", "REQUIRES: LEVEL 60", "+12(1M5) TO STRENGTH", "50(45-50)% INCREASED MAXIMUM ENERGY SHIELD", "31.3(29.1-33) LIFE REGENERATION PER SECOND" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 81, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1521: White Azure Amulet iLvl=79 with only its implicit -> was falsely Rare + Junk ("мало полезных")!
                new ParserCase {
                    Name = "AzureAmulet_Normal_iLvl79_ImplicitOnly",
                    HeaderRarity = ItemRarity.Rare, // simulate noisy gold header color
                    Lines = new[] { "IMPLICIT", "Expedition", "AZURE AMULET", "AMULET: ITEM LEVEL 79", "INCREASED MANA REGENERATION RATE" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 79, ExpReqLevel = null, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "Expedition"
                },
                // Exact log line 1413: White Ruby Ring iLvl=80, Req=8 with only its implicit -> was Junk!
                new ParserCase {
                    Name = "RubyRing_Normal_iLvl80_Req8",
                    HeaderRarity = ItemRarity.Normal,
                    Lines = new[] { "IMPLICIT", "RUBY RING", "RING: ITEM LEVEL 80", "REQUIRES: LEVEL 8", "TO FIRE RESISTANCE" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 80, ExpReqLevel = 8, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1419: White Amethyst Ring iLvl=80, Req=20
                new ParserCase {
                    Name = "AmethystRing_Normal_iLvl80_Req20",
                    HeaderRarity = ItemRarity.Normal,
                    Lines = new[] { "IMPLICIT", "AMETHYST RING", "RING: ITEM LEVEL 80", "REQUIRES: LEVEL 20", "TO CHAOS RESISTANCE", "ICH" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 80, ExpReqLevel = 20, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1526: Magic Azure Amulet iLvl=80, Req=60 -> was Rare + Junk!
                new ParserCase {
                    Name = "UnassailableAzureAmulet_Magic_iLvl80_Req60",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "Fragment", "Runes", "Delirium", "IMPLICIT", "PREFIX", "UNASSAILABLE AZURE AMULET", "AMULET: ITEM LEVEL 80", "REQUIRES: LEVEL 60", "22(20-30)% INCREASED MANA REGENERATION RATE", "47(45-50)% INCREASED MAXIMUM ENERGY SHIELD" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 80, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1518: Magic Topaz Ring iLvl=81, Req=16 -> was Junk low-lvl!
                new ParserCase {
                    Name = "TopazRing_Magic_iLvl81_Req16",
                    HeaderRarity = ItemRarity.Magic,
                    Lines = new[] { "IMPLICIT", "SUFFIX", "Fragment", "Runes", "Delirium", "t Flask", "TOPAZ RING OF THE CRYSTAL", "RING: ITEM LEVEL 81", "REQUIRES: LEVEL 16", "+21(20-30)% TO LIGHTNING RESISTANCE", "+3(3-5)% TO ALL ELEMENTAL RESISTANCES" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 81, ExpReqLevel = 16, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1558: Magic Lapis Amulet iLvl=79, Req=8 -> was Junk low-lvl!
                new ParserCase {
                    Name = "LapisAmulet_Magic_iLvl79_Req8",
                    HeaderRarity = ItemRarity.Magic,
                    Lines = new[] { "IMPLICIT", "SUFFIX", "LAPIS AMULET OF THE CLOUDS", "AMULET: ITEM LEVEL 79", "REQUIRES: LEVEL 8", "+11(10-15) TO INTELLIGENCE", "+3(2-4) TO ALL ATTRIBUTES" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 79, ExpReqLevel = 8, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1484: Magic Ruby Ring iLvl=82, Req=12 with 1 implicit + 2 explicit -> was Rare + Junk!
                new ParserCase {
                    Name = "AcrobatsRubyRing_Magic_iLvl82_Req12",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "STASH", "ACROBAT'S RUBY RING OF SUCCESS", "RING: ITEM LEVEL 82", "REQUIRES: LEVEL 12", "+25(20-30)% TO FIRE RESISTANCE", "+45(39-51) TO EVASION RATING", "GAIN 5(4-6) LIFE PER ENEMY KILLED", "Currency" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 82, ExpReqLevel = 12, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1534: Magic Sapphire Ring iLvl=82, Req=40 with 1 implicit + 2 explicit -> was Rare + Junk!
                new ParserCase {
                    Name = "FlamingSapphireRing_Magic_iLvl82_Req40",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "STASH", "FLAMING SAPPHIRE RING OF THE WALRUS", "RING: ITEM LEVEL 82", "REQUIRES: LEVEL 40", "TO COLD RESISTANCE", "ADDS 13(12-13) TO 19(18-20) FIRE DAMAGE TO ATTACKS", "+28(26-30)% TO COLD RESISTANCE" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 82, ExpReqLevel = 40, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1391: Magic Jewel iLvl=80 with OCR typo "PREFIW" -> was Rare + Junk!
                new ParserCase {
                    Name = "RancorousEmerald_Magic_iLvl80_PREFIW",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIW", "RANCOROUS EMERALD", "JEWEL: ITEM LEVEL 80", "17(12-18)% INCREASED MAGNITUDE OF DAMAGING AILMENTS YOU INFLICT WITH CRITICAL HITS" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 80, ExpReqLevel = null, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "PREFIW"
                },
                // Exact log line 1511: White Amber Amulet iLvl=55, Req=8 -> was Unique IMPLICIT! Must be Normal + Junk (low iLvl 55 < 75)!
                new ParserCase {
                    Name = "AmberAmulet_Normal_iLvl55_LowIlvl",
                    HeaderRarity = ItemRarity.Unique,
                    Lines = new[] { "IMPLICIT", "AMBER AMULET", "AMULET: ITEM LEVEL 55", "REQUIRES: LEVEL 8", "+10(10-15) TO STRENGTH" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 55, ExpReqLevel = 8, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1515: White Amber Amulet iLvl=60, Req=8 -> Normal + Junk (iLvl 60 < 75)
                new ParserCase {
                    Name = "AmberAmulet_Normal_iLvl60_LowIlvl",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "STASH", "IMPLICIT", "AMBER AM ULET", "AMULET: ITEM LEVEL 60", "REQUIRES: LEVEL 8", "+11(10-15) TO STRENGTH" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 60, ExpReqLevel = 8, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1546: White Topaz Ring iLvl=55 -> Normal + Junk
                new ParserCase {
                    Name = "TopazRing_Normal_iLvl55_LowIlvl",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "TOPAZ RING", "RING: ITEM LEVEL 55", "REQUIRES: LEVEL 16", "TO LIGHTNING RESISTANCE" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 55, ExpReqLevel = 16, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1555: White Gold Amulet iLvl=58 -> Normal + Junk
                new ParserCase {
                    Name = "GoldAmulet_Normal_iLvl58_LowIlvl",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "STASH", "GOLD AMULET", "AMULET: ITEM LEVEL 58", "REQUIRES: LEVEL 35", "12(12-20)% INCREASED RARITY OF ITEMS FOUND" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 58, ExpReqLevel = 35, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Exact log line 1537: Magic Gold Amulet iLvl=72, Req=43 -> Junk (iLvl 72 < 75)
                new ParserCase {
                    Name = "VirileGoldAmulet_Magic_iLvl72_LowIlvl",
                    HeaderRarity = ItemRarity.Magic,
                    Lines = new[] { "IMPLICIT", "PREFIX", "VIRILE GOLD AMULET", "AMULET: ITEM LEVEL 72", "REQUIRES: LEVEL 43", "13(12-20)% INCREASED RARITY OF ITEMS FOUND", "+131(120-139) TO MAXIMUM LIFE" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 72, ExpReqLevel = 43, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Critical iLvl vs Req test: Low iLvl (68) with HIGH Req (65) MUST be Junk because ItemLevel takes strict precedence over RequiresLevel!
                new ParserCase {
                    Name = "LowIlvl68_HighReq65_StrictIlvlPrecedence",
                    HeaderRarity = ItemRarity.Normal,
                    Lines = new[] { "ANCESTRAL TIARA", "HELMET: ITEM LEVEL 68", "ENERGY SHIELD: 109", "REQUIRES: LEVEL 65, 115 INT" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 68, ExpReqLevel = 65, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Critical iLvl vs Req test: High iLvl (81) Equip with LOW Req (60) MUST be Craft!
                new ParserCase {
                    Name = "HighIlvl81_LowReq60_Equip_MustCraft",
                    HeaderRarity = ItemRarity.Rare, // simulate noisy gold header on white helmet with implicit
                    Lines = new[] { "IMPLICIT", "EXPERT HELMET", "HELMET: ITEM LEVEL 81", "ARMOUR: 250", "REQUIRES: LEVEL 60, 100 STR", "+20 TO MAXIMUM LIFE" },
                    ExpRarity = ItemRarity.Normal, ExpItemLevel = 81, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "IMPLICIT"
                },
                // Genuine Rare Jewel (3 mods, 2-line title) -> must stay Rare!
                new ParserCase {
                    Name = "SpiritJoy_RareJewel_3Mods",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", ", UFFIX", "SPIRIT JOY", "EMERALD", "JEWEL: ITEM LEVEL 81", "8(8-12)% INCREASED PROJECTILE DAMAGE", "11(8-12)% INCREASED LIGHTNING DAMAGE", "8(6-9)% INCREASED DURATION OF IGNITE, SHOCK AND CHILL ON ENEM" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 81, ExpReqLevel = null, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // Genuine Rare Amulet (log line 1487) -> must stay Rare + Check (and score 48% inc max ES!)
                new ParserCase {
                    Name = "DamnationIdol_RareAmulet_iLvl83",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "DAMNATION IDOL", "AMBER AMULET", "AMULET: ITEM LEVEL 83", "REQUIRES: LEVEL 64", "+12(10-15) TO STRENGTH", "48(45-50)% INCREASED MAXIMUM ENERGY SHIELD", "+8(8-14) TO MAXIMUM ENERGY SHIELD", "+35(31-35)% TO LIGHTNING RESISTANCE", "12.1(9.1-13) LIFE REGENERATION PER SECOND", "+17(17-18)% TO ALL ELEMENTAL RESISTANCES", "TIO" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 83, ExpReqLevel = 64, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT"
                },
                // Genuine Rare Ring (log line 1424) -> must stay Rare + Check!
                new ParserCase {
                    Name = "FateEye_RareRing_iLvl81_Req60",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "FATE EYE", "AMETHYST RING", "RING: ITEM LEVEL 81", "REQUIRES: LEVEL 60", "+7(7-13)% TO CHAOS RESISTANCE", "ADDS 28(25-29) TO 40(37-45) FIRE DAMAGE TO ATTACKS", "LEECH 7.68(7-7.9)% OF PHYSICAL ATTACK DAMAGE AS LIFE", "+25(21-25)% TO COLD RESISTANCE", "+24(21-24) TO STRENGTH" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 81, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT"
                },
                // === NEW MARKET AUDIT (3.4) + DELIRIUM + JUNK REVIEW REGRESSION CASES ===
                // 1) BEHEMOTH BAND (from real logs: 1 weak T3 flat + Life + low Res -> MUST be Junk, NOT S-Tier!)
                new ParserCase {
                    Name = "Audit_BehemothBand_Ring_MustBeJunk",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "BEHEMOTH BAND", "AMETHYST RING", "RING: ITEM LEVEL 80", "REQUIRES: LEVEL 60", "+10% TO CHAOS RESISTANCE", "ADDS 2 TO 33 LIGHTNING DAMAGE TO ATTACKS", "+133 TO MAXIMUM LIFE", "16% INCREASED RARITY OF ITEMS FOUND", "+14% TO ALL ELEMENTAL RESISTANCES", "+27 TO INTELLIGENCE", "+23% TO LIGHTNING RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 80, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // 2) ONSLAUGHT SPIKER (from real logs: low 200 pDPS 2H Sword with "Break 73% increased Armour" -> MUST be Junk, regex anchored!)
                new ParserCase {
                    Name = "Audit_OnslaughtSpiker_BreakArmour_Junk",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "ONSLAUGHT SPIKER", "GREATSWORD", "TWO HAND SWORD: ITEM LEVEL 79", "PHYSICAL DAMAGE: 140-260", "ATTACKS PER SECOND: 1.00", "REQUIRES: LEVEL 70", "BREAK 73% INCREASED ARMOUR", "ADDS 18 TO 32 PHYSICAL DAMAGE", "23% INCREASED ATTACK SPEED" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 79, ExpReqLevel = 70, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "PREFIX"
                },
                // 3) IRON RING Split Identity (Cast Speed + Flat Phys to Attacks -> MUST be Junk!)
                new ParserCase {
                    Name = "Audit_SplitIdentity_Ring_Junk",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "DOOM LOOP", "IRON RING", "RING: ITEM LEVEL 79", "REQUIRES: LEVEL 55", "+120 TO MAXIMUM MANA", "ADDS 9 TO 20 PHYSICAL DAMAGE TO ATTACKS", "19% INCREASED CAST SPEED", "+7 TO STRENGTH" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 79, ExpReqLevel = 55, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "PREFIX"
                },
                // 4) Boots without Movement Speed (even with T1 Life + Double T1 Res -> MUST be Junk!)
                new ParserCase {
                    Name = "Audit_Boots_NoMoveSpeed_Junk",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "STORM TREAD", "BASTION SABATONS", "BOOTS: ITEM LEVEL 82", "ARMOUR: 320", "REQUIRES: LEVEL 70", "+130 TO MAXIMUM LIFE", "+40% TO FIRE RESISTANCE", "+39% TO COLD RESISTANCE", "+25% TO CHAOS RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 70, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "PREFIX"
                },
                // 5) Bloodforged 2H Greatsword (Apocalypse Slicer: 562 pDPS + Vampiric Sand Disks + Blood Pool + +3 Attack Skills -> MUST be Check/S-Tier!)
                new ParserCase {
                    Name = "Audit_ApocalypseSlicer_CoW_STier",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "APOCALYPSE SLICER", "GREATSWORD", "TWO HAND SWORD: ITEM LEVEL 79", "QUALITY: +20%", "PHYSICAL DAMAGE: 340-785", "ATTACKS PER SECOND: 1.00", "REQUIRES: LEVEL 73", "155% INCREASED PHYSICAL DAMAGE", "ADDS 22 TO 48 PHYSICAL DAMAGE", "YOUR SAND DISKS ARE VAMPIRIC — UNSCALABLE VALUE", "TRIGGER BLOOD POOL WHEN YOUR SAND DISKS EXPIRE — UNSCALABLE VALUE", "+29 TO STRENGTH", "+3 TO LEVEL OF ALL ATTACK SKILLS" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 79, ExpReqLevel = 73, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "PREFIX"
                },
                // 6) Delirium Potent Ferocity + Concentrated Isolation Jewel -> MUST be Check/S-Tier!
                new ParserCase {
                    Name = "Audit_Delirium_PotentJewel_STier",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "BRAIN HEART", "RUBY", "JEWEL: ITEM LEVEL 81", "55% INCREASED EFFECT OF SUFFIXES", "+1% TO MAXIMUM FIRE RESISTANCE", "+16% TO CRITICAL DAMAGE BONUS", "15% INCREASED MAXIMUM ENERGY SHIELD" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 81, ExpReqLevel = null, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "PREFIX"
                },
                // 7) Storm Mitts Gloves (+2 Melee Skills T1 + T1 Life -> MUST be Check/A-Tier!)
                new ParserCase {
                    Name = "Audit_StormMitts_Gloves_MeleeSkills",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "STORM MITTS", "RUNEFORGED HARDENED BRACERS", "GLOVES: ITEM LEVEL 58", "QUALITY: +20%", "EVASION RATING: 149", "RUNIC WARD: 37", "REQUIRES: LEVEL 54, 67 DEX", "+82 TO MAXIMUM MANA", "+124 TO MAXIMUM LIFE", "ADDS 1 TO 6 LIGHTNING DAMAGE TO ATTACKS", "GAIN 8 LIFE PER ENEMY KILLED", "+19% TO FIRE RESISTANCE", "+2 TO LEVEL OF ALL MELEE SKILLS" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 58, ExpReqLevel = 54, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "PREFIX"
                },
                // 8) Polcirkeln clipped header from live logs (line 110 & 115: "UNIQUE" Alt marker + "RING: ITEM LEVEI") -> MUST be Unique + Check!
                new ParserCase {
                    Name = "Polcirkeln_ClippedHeader_UniqueMarker",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "2", "3", "4", "Trade", "IMPLICIT", "UNIQUE", "RING: ITEM LEVEI", "REQUIRES: LEVEL 12", "+22(20-30)% TO COLD RESISTANCE", "22(20-30)% INCREASED COLD DAMAGE", "+41(40-60) TO MAXIMUM MANA", "+10(10-15) TO STRENGTH", "ENEMIES CHILLED BY YOUR HITS CAN BE SHATTERED AS THOUGH FROZEN" },
                    ExpRarity = ItemRarity.Unique, ExpItemLevel = null, ExpReqLevel = 12, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "UNIQUE"
                },
                // 9) Defensive / Resistance Ring WITHOUT Cast Speed or Flat Attack -> MUST be Check (NOT penalized for missing Cast Speed!)
                new ParserCase {
                    Name = "Ring_Defensive_NoCastSpeed_MustCheck",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "AEGIS COIL", "AMETHYST RING", "RING: ITEM LEVEL 82", "REQUIRES: LEVEL 60", "+12% TO CHAOS RESISTANCE", "+132 TO MAXIMUM LIFE", "+24% TO CHAOS RESISTANCE", "+39% TO FIRE RESISTANCE", "+38% TO COLD RESISTANCE", "+35% TO LIGHTNING RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT"
                },
                // 10) Crit + All Attributes + Life Amulet WITHOUT +Skills/Spirit/%ES -> MUST be Check (NOT crushed to Junk!)
                new ParserCase {
                    Name = "Amulet_CritAllAttr_NoSkills_MustCheck",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "GALE TALISMAN", "GOLD AMULET", "AMULET: ITEM LEVEL 82", "REQUIRES: LEVEL 64", "18% INCREASED RARITY OF ITEMS FOUND", "+126 TO MAXIMUM LIFE", "+34% TO CRITICAL DAMAGE BONUS", "+18 TO ALL ATTRIBUTES", "+36% TO LIGHTNING RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 64, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT", ExpBuildFit = BuildFitGrade.BiS
                },
                // 11) Eviscerate Build Fit: BiS Melee Gloves (+2 Melee + Flat Phys + Life + Mana Leech) -> BiS!
                new ParserCase {
                    Name = "Build_Eviscerate_BiS_Gloves",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "DIRE GRIP", "RUNEFORGED BRACERS", "GLOVES: ITEM LEVEL 82", "ARMOUR: 220", "EVASION RATING: 190", "REQUIRES: LEVEL 65", "+2 TO LEVEL OF ALL MELEE SKILLS", "ADDS 14 TO 24 PHYSICAL DAMAGE TO ATTACKS", "+122 TO MAXIMUM LIFE", "LEECH 7.1% OF PHYSICAL ATTACK DAMAGE AS MANA" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 65, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "PREFIX", ExpBuildFit = BuildFitGrade.BiS
                },
                // 12) Eviscerate Build Fit: Pure ES Body Armour -> OFF-BUILD (Iron Reflexes needs AR/EV)!
                new ParserCase {
                    Name = "Build_Eviscerate_PureESChest_OffBuild",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "SOUL SHROUD", "VILE ROBE", "BODY ARMOUR: ITEM LEVEL 82", "ENERGY SHIELD: 820", "REQUIRES: LEVEL 70", "+120 TO MAXIMUM ENERGY SHIELD", "110% INCREASED ENERGY SHIELD", "+38% TO FIRE RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 70, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "PREFIX", ExpBuildFit = BuildFitGrade.OffBuild
                },
                // 13) Eviscerate Build Fit: Rage + Attack Speed + Melee Damage Ruby Jewel -> BiS!
                new ParserCase {
                    Name = "Build_Eviscerate_RubyJewel_BiS",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "CARRION CUT", "RUBY", "JEWEL: ITEM LEVEL 81", "GAIN 2 RAGE ON MELEE HIT", "5% INCREASED ATTACK SPEED", "12% INCREASED MELEE DAMAGE", "11% INCREASED GLOBAL PHYSICAL DAMAGE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 81, ExpReqLevel = null, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "RUBY", ExpBuildFit = BuildFitGrade.BiS
                },
                // 14) Eviscerate Build Fit: Minion/Spell Sapphire Jewel -> OFF-BUILD + Craft!
                new ParserCase {
                    Name = "Build_Eviscerate_MinionJewel_OffBuild",
                    HeaderRarity = ItemRarity.Magic,
                    Lines = new[] { "SUFFIX", "SAPPHIRE OF ORCHESTRATION", "JEWEL: ITEM LEVEL 81", "MINIONS HAVE 3% INCREASED ATTACK AND CAST SPEED" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 81, ExpReqLevel = null, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "SUFFIX", ExpBuildFit = BuildFitGrade.OffBuild
                },
                // 15) Live log bug (line 4338): Stash tab bar 'Delirium | Flask | Expedition' leaked above 'JEWEL: ITEM LEVEL 81' -> MUST be JEWEL + Craft!
                new ParserCase {
                    Name = "LogBug_StashTabLeak_Flask_OnRubyJewel",
                    HeaderRarity = ItemRarity.Magic,
                    Lines = new[] { "Delirium", "Flask", "Expedition", "PREFIX", "SUFFIX", "EXPLOITING RUBY OF THUMPING", "JEWEL: ITEM LEVEL 81", "20(16-24)% INCREASED DAMAGE AGAINST ENEMIES WITH FULLY BROKEN ARMOUR" },
                    ExpRarity = ItemRarity.Magic, ExpItemLevel = 81, ExpReqLevel = null, ExpVerdict = EvalVerdict.Craft, ExpTitleNotEq = "FLASK", ExpBuildFit = BuildFitGrade.Good
                },
                // 16) Live log bug (line 4383): OCR misread 'JEWEL:' as 'LEWEL: ITEM LEVEL 80' -> MUST still parse as JEWEL + score Bleed/Armour!
                new ParserCase {
                    Name = "LogBug_LewelTypo_OnRubyJewel",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "PHOENIX ESSENCE", "RUBY", "LEWEL: ITEM LEVEL 80", "17(12-18)% INCREASED ARMOUR", "11(8-12)% INCREASED MAGNITUDE OF BLEEDING YOU INFLICT", "14(12-18)% INCREASED FLAMMABILITY MAGNITUDE", "PLACE INTO AN ALLOCATED JEWEL SOCKET ON THE PASSIVE SKILL TREE." },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 80, ExpReqLevel = null, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "LEWEL", ExpBuildFit = BuildFitGrade.Good
                },
                // 17) Live log bug (line 4490): Rare Ruby Jewel miscolored as Unique despite PREFIX|SUFFIX + OCR '12(9-12)96 INCREASED DAMAGE WITH SWORDS' -> MUST be Rare + Check + BiS!
                new ParserCase {
                    Name = "LogBug_RareJewel_MiscoloredAsUnique",
                    HeaderRarity = ItemRarity.Unique,
                    Lines = new[] { "PREFIX", "SUFFIX", "BEHEMOTH CUT", "RUBY", "JEWEL: ITEM LEVEL 80", "12(9-12)96 INCREASED DAMAGE WITH SWORDS", "DAMAGE PENETRATES 7(6-9)% FIRE RESISTANCE", "GAIN 1 RAGE ON MELEE HIT", "11(9-12)% INCREASED STUN THRESHOLD" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 80, ExpReqLevel = null, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "RUBY", ExpBuildFit = BuildFitGrade.BiS
                },
                // 18) Multi-build Eviscerate meta: Holy Longsword + High pDPS + Attack Speed + Bleed + +3 Attack Skills -> BiS!
                new ParserCase {
                    Name = "Build_Eviscerate_HolyLongsword_Bleed",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "BLOOD EDGE", "HOLY LONGSWORD", "TWO HAND SWORD: ITEM LEVEL 82", "QUALITY: +20%", "PHYSICAL DAMAGE: 310-650", "ATTACKS PER SECOND: 1.40", "REQUIRES: LEVEL 75", "158% INCREASED PHYSICAL DAMAGE", "ADDS 30 TO 52 PHYSICAL DAMAGE", "21% INCREASED ATTACK SPEED", "18% INCREASED MAGNITUDE OF BLEEDING YOU INFLICT", "+3 TO LEVEL OF ALL ATTACK SKILLS" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 75, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "PREFIX", ExpBuildFit = BuildFitGrade.BiS
                },
                // 19) Multi-build Eviscerate meta: Daresso's Defiance Unique Body Armour -> Build-Unique BiS!
                new ParserCase {
                    Name = "Build_Eviscerate_DaressosDefiance_Unique",
                    HeaderRarity = ItemRarity.Unique,
                    Lines = new[] { "UNIQUE", "DARESSO'S DEFIANCE", "WARLORD CUIRASS", "BODY ARMOUR: ITEM LEVEL 80", "ARMOUR: 1420", "REQUIRES: LEVEL 68", "+120 TO MAXIMUM LIFE", "180% INCREASED ARMOUR" },
                    ExpRarity = ItemRarity.Unique, ExpItemLevel = 80, ExpReqLevel = 68, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "UNIQUE", ExpBuildFit = BuildFitGrade.BiS
                },
                // 20) Brood Gyre Iron Ring (real user bug: Triple % Ele Damage 33% Fire + 36% Cold + 40% Lightning + Cold Res + Dex -> MUST be Check, NOT Junk!)
                new ParserCase {
                    Name = "BroodGyre_TripleElePct_Ring_MustCheck",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "BROOD GYRE", "IRON RING", "RING: ITEM LEVEL 81", "REQUIRES: LEVEL 60", "ADDS 1 TO 4 PHYSICAL DAMAGE TO ATTACKS", "33% INCREASED FIRE DAMAGE", "36% INCREASED COLD DAMAGE", "40% INCREASED LIGHTNING DAMAGE", "+26 TO DEXTERITY", "+29% TO COLD RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 81, ExpReqLevel = 60, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT"
                },
                // 21) Single weak % Ele Damage Ring (only 1x 22% Fire + low Cold Res -> MUST stay Junk!)
                new ParserCase {
                    Name = "SingleWeakElePct_Ring_MustStayJunk",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "DUSK LOOP", "IRON RING", "RING: ITEM LEVEL 79", "REQUIRES: LEVEL 52", "22% INCREASED FIRE DAMAGE", "+18% TO COLD RESISTANCE", "10% INCREASED LIGHT RADIUS" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 79, ExpReqLevel = 52, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "IMPLICIT"
                },
                // 22) Grim Barb 2H Sword (combined ELEMENTAL DAMAGE: 98-169, 4-95 + +3 Melee Skills, low total DPS < 450 -> MUST stay Junk!)
                new ParserCase {
                    Name = "GrimBarb_CombinedEleDmg_LowDps_Junk",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "PREFIX", "SUFFIX", "GRIM BARB", "FLAMBERGE", "TWO HAND SWORD: ITEM LEVEL 79", "PHYSICAL DAMAGE: 110-185", "ELEMENTAL DAMAGE: 98-169, 4-95", "ATTACKS PER SECOND: 1.00", "REQUIRES: LEVEL 68", "ADDS 98 TO 169 FIRE DAMAGE", "ADDS 4 TO 95 LIGHTNING DAMAGE", "+3 TO LEVEL OF ALL MELEE SKILLS" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 79, ExpReqLevel = 68, ExpVerdict = EvalVerdict.Junk, ExpTitleNotEq = "PREFIX"
                },
                // 23) +3 to Level of all Trap Skills Amulet -> MUST be Check (Amulet anchor recognized!)
                new ParserCase {
                    Name = "TrapSkills_Amulet_Check",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "VIPER NOOSE", "GOLD AMULET", "AMULET: ITEM LEVEL 81", "REQUIRES: LEVEL 64", "+3 TO LEVEL OF ALL TRAP SKILLS", "+115 TO MAXIMUM LIFE", "+34% TO FIRE RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 81, ExpReqLevel = 64, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT"
                },
                // 24) +2 to Level of all Skills Amulet -> MUST be Check (S-Tier global anchor!)
                new ParserCase {
                    Name = "AllSkills_Amulet_Check",
                    HeaderRarity = ItemRarity.Rare,
                    Lines = new[] { "IMPLICIT", "PREFIX", "SUFFIX", "SOLAR PENDANT", "STELLAR AMULET", "AMULET: ITEM LEVEL 82", "REQUIRES: LEVEL 64", "+2 TO LEVEL OF ALL SKILLS", "+48 TO SPIRIT", "+36% TO COLD RESISTANCE" },
                    ExpRarity = ItemRarity.Rare, ExpItemLevel = 82, ExpReqLevel = 64, ExpVerdict = EvalVerdict.Check, ExpTitleNotEq = "IMPLICIT"
                }
            };

            // Verify Smart Price-Check filter builder (Alt+W): ignores useless/dead/filler mods, collapses Ele Res & Life!
            var smartTestLines = new List<string> {
                "PREFIX", "SUFFIX", "STORM MITTS", "RUNEFORGED HARDENED BRACERS", "GLOVES: ITEM LEVEL 80",
                "REQUIRES: LEVEL 65", "+124 TO MAXIMUM LIFE", "+38% TO FIRE RESISTANCE", "+36% TO COLD RESISTANCE",
                "+2 TO LEVEL OF ALL MELEE SKILLS", "GAIN 8 LIFE PER ENEMY KILLED", "15% INCREASED LIGHT RADIUS"
            };
            var smartParsed = ItemParser.Parse(smartTestLines, ItemRarity.Rare);
            var smartMat = statMatrix.Assess(smartParsed);
            var smartPlan = TradeService.BuildSmartFilterPlan(smartParsed, smartMat);
            bool hasMeleeSkill = false, hasPseudoEle = false, hasPseudoLife = false, hasDeadLightOrKill = false;
            foreach (var sm in smartPlan.SelectedMods) {
                if (sm.TradeStatId == "explicit.stat_9187492") hasMeleeSkill = true;
                if (sm.TradeStatId == "pseudo.pseudo_total_elemental_resistance") hasPseudoEle = true;
                if (sm.TradeStatId == "pseudo.pseudo_total_life") hasPseudoLife = true;
                if (sm.Name.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0 || sm.Name.IndexOf("Killed", StringComparison.OrdinalIgnoreCase) >= 0) hasDeadLightOrKill = true;
            }
            if (!hasMeleeSkill || !hasPseudoEle || !hasPseudoLife || hasDeadLightOrKill || smartPlan.IgnoredModCount < 2) {
                Console.WriteLine(string.Format("[FAIL] SmartPriceCheck_FilterPlan | melee={0} ele={1} life={2} dead={3} ignored={4}",
                    hasMeleeSkill, hasPseudoEle, hasPseudoLife, hasDeadLightOrKill, smartPlan.IgnoredModCount));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] SmartPriceCheck_FilterPlan               | selected={0} (Melee+PseudoLife+PseudoEleRes), ignored={1} useless mods",
                smartPlan.SelectedMods.Count, smartPlan.IgnoredModCount));

            // Verify PricingConfig min price conversion for Exalted / Chaos / Divine
            var testRates = new LeagueCurrencyRates { ChaosPerDivine = 30.0, ExaltedPerChaos = 10.0, ChaosPerExalted = 0.1 };
            var pEx = new PricingConfig { MinPriceValue = 5, MinPriceCurrency = "exalted" };
            var pCh = new PricingConfig { MinPriceValue = 2, MinPriceCurrency = "chaos" };
            var pDiv = new PricingConfig { MinPriceValue = 1.5, MinPriceCurrency = "divine" };
            if (Math.Abs(pEx.GetEffectiveMinChaos(testRates) - 0.5) > 0.001 || pEx.FormatThresholdShort() != "5ex" ||
                Math.Abs(pCh.GetEffectiveMinChaos(testRates) - 2.0) > 0.001 || pCh.FormatThresholdShort() != "2c" ||
                Math.Abs(pDiv.GetEffectiveMinChaos(testRates) - 45.0) > 0.001 || pDiv.FormatThresholdShort() != "1.5 div") {
                Console.WriteLine("[FAIL] PricingConfig_CurrencyConversion");
                return 1;
            }
            Console.WriteLine("[PASS] PricingConfig_CurrencyConversion         | 5ex=0.5c, 2c=2c, 1.5div=45c");

            // Also verify Brood Gyre Triple Ele% Ring selects Fire/Cold/Lightning % Damage in SmartPriceCheck!
            var broodLines = new List<string> {
                "IMPLICIT", "PREFIX", "SUFFIX", "BROOD GYRE", "IRON RING", "RING: ITEM LEVEL 81",
                "REQUIRES: LEVEL 60", "ADDS 1 TO 4 PHYSICAL DAMAGE TO ATTACKS",
                "33% INCREASED FIRE DAMAGE", "36% INCREASED COLD DAMAGE", "40% INCREASED LIGHTNING DAMAGE",
                "+26 TO DEXTERITY", "+29% TO COLD RESISTANCE"
            };
            var broodParsed = ItemParser.Parse(broodLines, ItemRarity.Rare);
            var broodMat = statMatrix.Assess(broodParsed);
            var broodPlan = TradeService.BuildSmartFilterPlan(broodParsed, broodMat);
            int eleSelected = 0;
            foreach (var sm in broodPlan.SelectedMods) {
                if (sm.TradeStatId == "explicit.stat_2231156303" || sm.TradeStatId == "explicit.stat_3291658075" || sm.TradeStatId == "explicit.stat_3962278098") eleSelected++;
            }
            if (broodMat.Grade == "JUNK" || eleSelected < 2) {
                Console.WriteLine(string.Format("[FAIL] BroodGyre_SmartFilterPlan | grade={0} score={1:0} eleSelected={2}",
                    broodMat.Grade, broodMat.TotalScore, eleSelected));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] BroodGyre_SmartFilterPlan                | grade={0} ({1:0}pts), eleDmgSelected={2}/3",
                broodMat.Grade, broodMat.TotalScore, eleSelected));

            // Also verify combined ELEMENTAL DAMAGE: 98-169, 4-95 DPS parsing on Grim Barb!
            var grimParsed = ItemParser.Parse(new List<string> {
                "GRIM BARB", "FLAMBERGE", "TWO HAND SWORD: ITEM LEVEL 79",
                "PHYSICAL DAMAGE: 110-185", "ELEMENTAL DAMAGE: 98-169, 4-95", "ATTACKS PER SECOND: 1.00", "REQUIRES: LEVEL 68"
            }, ItemRarity.Rare);
            if (grimParsed.TotalDps < 320 || grimParsed.TotalDps > 340 || grimParsed.PhysicalDps < 140) {
                Console.WriteLine(string.Format("[FAIL] GrimBarb_CombinedEleDmg_DPS | totalDps={0} pdps={1}", grimParsed.TotalDps, grimParsed.PhysicalDps));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] GrimBarb_CombinedEleDmg_DPS              | pDPS={0:0.#}, totalDPS={1:0.#} (parsed both 98-169 & 4-95)",
                grimParsed.PhysicalDps, grimParsed.TotalDps));

            // Verify Hybrid + Pure % Physical Damage summing on Demon Skewer (69% + 121% = 190%, NOT 121%!)
            var demonParsed = ItemParser.Parse(new List<string> {
                "PREFIX", "SUFFIX", "DEMON SKEWER", "GREATSWORD", "TWO HAND SWORD: ITEM LEVEL 79",
                "QUALITY: +20%", "PHYSICAL DAMAGE: 380-843", "ATTACKS PER SECOND: 1.00", "REQUIRES: LEVEL 73, 171 STR, 62 DEX",
                "69(65-74)% INCREASED PHYSICAL DAMAGE", "+174(150-174) TO ACCURACY RATING",
                "ADDS 15(10-16) TO 23(18-28) PHYSICAL DAMAGE", "121(110-134)% INCREASED PHYSICAL DAMAGE",
                "TRIGGER FLESH CHUNKS ON KILL — UNSCALABLE VALUE", "+3 TO LEVEL OF ALL ATTACK SKILLS"
            }, ItemRarity.Rare);
            var demonMat = statMatrix.Assess(demonParsed);
            double physPctSum = 0;
            foreach (var sm in demonMat.ScoredMods) {
                if (sm.TradeStatId == "explicit.stat_1509134228") physPctSum = sm.RolledValue;
            }
            var demonPlan = TradeService.BuildSmartFilterPlan(demonParsed, demonMat);
            if (Math.Abs(physPctSum - 190.0) > 0.1 || !demonPlan.IncludePdps || demonPlan.EffPdps < 600) {
                Console.WriteLine(string.Format("[FAIL] DemonSkewer_HybridPhysSum | physPct={0} (exp 190) includePdps={1} pdps={2}",
                    physPctSum, demonPlan.IncludePdps, demonPlan.EffPdps));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] DemonSkewer_HybridPhysSum                | Phys%={0:0}% (69+121), pDPS={1:0.#} (IncludePdps=True)",
                physPctSum, demonPlan.EffPdps));

            // Verify Apocalypse Slicer Greatsword: POOVWHEN OCR typo matches Trigger Blood Pool, % Phys is kept in SmartFilterPlan,
            // exact base Greatsword is recognized, and ComputeEquipTolerance is unified!
            var apocParsed = ItemParser.Parse(new List<string> {
                "PREFIX", "SUFFIX", "APOCALYPSE SLICER", "GREATSWORD", "TWO HAND SWORD: ITEM LEVEL 79",
                "QUALITY: +20%", "PHYSICAL DAMAGE: 340-785", "LIGHTNING DAMAGE: 2-102", "ATTACKS PER SECOND: 1.00",
                "REQUIRES: LEVEL 73, 171 STR, 62 DEX",
                "155(155-169)% INCREASED PHYSICAL DAMAGE", "ADDS 2(1-6) TO 102(85-112) LIGHTNING DAMAGE",
                "ADDS 22(21-32) TO 48(36-54) PHYSICAL DAMAGE",
                "YOUR SAND DISKS ARE VAMPIRIC — UNSCALABLE VALUE",
                "TRIGGER BLOOD POOVWHEN YOUR SAND DISKS EXPIRE — UNSCALABLE VALUE",
                "+29(28-30) TO STRENGTH", "+3 TO LEVEL OF ALL ATTACK SKILLS"
            }, ItemRarity.Rare);
            var apocMat = statMatrix.Assess(apocParsed);
            var apocPlan = TradeService.BuildSmartFilterPlan(apocParsed, apocMat);
            bool hasVamp = false, hasBloodPool = false, hasPhysPct = false, hasAtkSkills = false, hasStrFiller = false;
            foreach (var sm in apocPlan.SelectedMods) {
                if (sm.TradeStatId == "explicit.stat_2092597503") hasVamp = true;
                if (sm.TradeStatId == "explicit.stat_4084872391") hasBloodPool = true;
                if (sm.TradeStatId == "explicit.stat_1509134228") hasPhysPct = true;
                if (sm.TradeStatId == "explicit.stat_3035140377") hasAtkSkills = true;
                if (sm.TradeStatId == "explicit.stat_4080418644") hasStrFiller = true;
            }
            bool exactGreatsword = TradeService.ShouldUseExactBaseType("weapon.twosword", "Greatsword");
            double eqTolCheck = TradeService.ComputeEquipTolerance(0.85);
            if (!hasVamp || !hasBloodPool || !hasPhysPct || !hasAtkSkills || hasStrFiller || !exactGreatsword || Math.Abs(eqTolCheck - 0.90) > 0.001) {
                Console.WriteLine(string.Format("[FAIL] ApocalypseSlicer_SmartFilterPlan | vamp={0} pool={1} phys={2} atk={3} str={4} base={5} eqTol={6:0.00}",
                    hasVamp, hasBloodPool, hasPhysPct, hasAtkSkills, hasStrFiller, exactGreatsword, eqTolCheck));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] ApocalypseSlicer_SmartFilterPlan         | Vampiric+BloodPool(POOVWHEN)+Phys%(155)+AtkSkills(3), Str dropped, Base=Greatsword, eqTol={0:0.00}",
                eqTolCheck));

            // Verify Brood Mantle Body Armour: split-line EVASION RATING: | 1257 -> EvasionQ20=1508, Local Evasion% uses official
            // Local tradeStatId explicit.stat_124859000 (118+30=148%), Total Ele Res=89% -> MUST be Check + include EV>=1357 + Local EV% + EleRes!
            var broodChestParsed = ItemParser.Parse(new List<string> {
                "PREFIX", "SUFFIX", "BROOD MANTLE", "EXQUISITE VEST", "BODY ARMOUR: ITEM LEVEL 86",
                "EVASION RATING:", "1257", "REQUIRES: LEVEL 65, 105 DEX",
                "IGNORE ALL MOVEMENT PENALTIES FROM ARMOUR",
                "GAIN DEFLECTION RATING EQUAL TO 18% OF EVASION RATING",
                "+82 TO EVASION RATING", "118% INCREASED EVASION RATING",
                "+44% TO FIRE RESISTANCE", "+45% TO LIGHTNING RESISTANCE",
                "30% INCREASED EVASION RATING", "+31 TO MAXIMUM LIFE"
            }, ItemRarity.Rare);
            var broodChestMat = statMatrix.Assess(broodChestParsed);
            var broodChestPlan = TradeService.BuildSmartFilterPlan(broodChestParsed, broodChestMat);
            bool hasLocalEvPct = false, hasChestEleRes = false, hasDefl = false;
            double evPctSum = 0;
            foreach (var sm in broodChestPlan.SelectedMods) {
                if (sm.TradeStatId == "explicit.stat_124859000") { hasLocalEvPct = true; evPctSum = sm.RolledValue; }
                if (sm.TradeStatId == "pseudo.pseudo_total_elemental_resistance") hasChestEleRes = true;
                if (sm.TradeStatId == "explicit.stat_3033371881") hasDefl = true;
            }
            if (broodChestParsed.Evasion != 1257 || broodChestParsed.EvasionQ20 < 1500 || !broodChestPlan.IncludeDefenses ||
                !hasLocalEvPct || Math.Abs(evPctSum - 148.0) > 0.1 || !hasChestEleRes || !hasDefl || broodChestMat.Grade == "JUNK") {
                Console.WriteLine(string.Format("[FAIL] BroodMantle_EvasionChest_SmartFilter | ev={0} evQ20={1} incDef={2} localEvPct={3}({4}) eleRes={5} defl={6} grade={7}",
                    broodChestParsed.Evasion, broodChestParsed.EvasionQ20, broodChestPlan.IncludeDefenses, hasLocalEvPct, evPctSum, hasChestEleRes, hasDefl, broodChestMat.Grade));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] BroodMantle_EvasionChest_SmartFilter     | EV={0}(Q20={1}), LocalEV%={2:0}% (stat_124859000), EleRes={3:0}%, Deflection=18%, Grade={4}",
                broodChestParsed.Evasion, broodChestParsed.EvasionQ20, evPctSum, broodChestMat.PseudoTotalEleRes, broodChestMat.Grade));

            // Verify Waystones (Maps): Magic T15 -> Craft, Juicy Rare T15 -> Check, Low-juice Rare T15 -> Junk, T16 -> Check, T11 -> Junk
            var wsMagicT15 = ItemParser.Parse(new List<string> {
                "PENETRATING WAYSTONE (TIER 15) OF EVASION", "MONSTER LEVEL: 79", "REVIVES AVAILABLE: 4",
                "ITEM RARITY: +16%", "PACK SIZE: +6%", "WAYSTONE DROP CHANCE: +35%",
                "MONSTERS ARE EVASIVE", "MONSTER DAMAGE PENETRATES 14% ELEMENTAL RESISTANCES",
                "CAN BE USED IN A MAP DEVICE, ALLOWING YOU TO ENTER A MAP. WAYSTONES CAN ONLY BE USED ONCE."
            }, ItemRarity.Magic);
            var wsMagicEval = ItemParser.EvaluateItem(wsMagicT15, rules, config, null, statMatrix, "Inventory", 4, 0, 1, 1, Rectangle.Empty, null);
            var wsJuicyT15 = ItemParser.Parse(new List<string> {
                "BREEDING CARVING", "WAYSTONE(TIER 1 5)", "MONSTER LEVEL:", "79", "REVIVES AVAILABLE: O",
                "ITEM RARITY:", "+68%", "PACK SIZE:", "+24%", "MONSTER RARITY:", "+61%", "MONSTER EFFECTIVENESS: +29%",
                "WAYSTONE DROP CHANCE:", "+90%", "19% INCREASED MONSTER DAMAGE"
            }, ItemRarity.Rare);
            var wsJuicyEval = ItemParser.EvaluateItem(wsJuicyT15, rules, config, null, statMatrix, "Inventory", 1, 1, 1, 1, Rectangle.Empty, null);
            var wsWeakT15 = ItemParser.Parse(new List<string> {
                "DULL STONE", "WAYSTONE (TIER 15)", "MONSTER LEVEL: 79", "REVIVES AVAILABLE: 2",
                "ITEM RARITY: +12%", "PACK SIZE: +4%", "WAYSTONE DROP CHANCE: +30%",
                "MONSTERS ARE ARMOURED", "MONSTERS ARE EVASIVE", "MONSTERS DEAL 17% OF DAMAGE AS EXTRA FIRE", "19% INCREASED MONSTER DAMAGE"
            }, ItemRarity.Rare);
            var wsWeakEval = ItemParser.EvaluateItem(wsWeakT15, rules, config, null, statMatrix, "Inventory", 1, 2, 1, 1, Rectangle.Empty, null);
            var wsT16 = ItemParser.Parse(new List<string> {
                "VAAL CARVING", "WAYSTONE (TIER 16)", "MONSTER LEVEL: 80", "REVIVES AVAILABLE: 1",
                "ITEM RARITY: +40%", "PACK SIZE: +12%", "CORRUPTED"
            }, ItemRarity.Rare);
            var wsT16Eval = ItemParser.EvaluateItem(wsT16, rules, config, null, statMatrix, "Inventory", 1, 3, 1, 1, Rectangle.Empty, null);
            var wsT11 = ItemParser.Parse(new List<string> {
                "WAYSTONE (TIER 11)", "MONSTER LEVEL: 75", "REVIVES AVAILABLE: 6"
            }, ItemRarity.Normal);
            var wsT11Eval = ItemParser.EvaluateItem(wsT11, rules, config, null, statMatrix, "Inventory", 1, 4, 1, 1, Rectangle.Empty, null);
            if (wsMagicT15.Category != "WAYSTONE" || wsMagicT15.WaystoneTier != 15 || wsMagicEval.Verdict != EvalVerdict.Craft ||
                wsJuicyT15.WaystoneTier != 15 || wsJuicyT15.MapRevives != 0 || wsJuicyEval.Verdict != EvalVerdict.Check ||
                wsWeakEval.Verdict != EvalVerdict.Junk || wsT16Eval.Verdict != EvalVerdict.Check || wsT11Eval.Verdict != EvalVerdict.Junk) {
                Console.WriteLine(string.Format("[FAIL] Waystone_Evaluation | magicT15={0}/{1} juicy={2} weak={3} t16={4} t11={5}",
                    wsMagicT15.Category, wsMagicEval.Verdict, wsJuicyEval.Verdict, wsWeakEval.Verdict, wsT16Eval.Verdict, wsT11Eval.Verdict));
                return 1;
            }
            Console.WriteLine("[PASS] Waystone_Evaluation                      | T15 Magic=Craft, T15 Juicy=Check(Rev=0), T15 Weak=Junk, T16=Check, T11=Junk");

            // Verify Tablets (ALL 8 types + steep uses-remaining decay!)
            var tabIrr10 = ItemParser.Parse(new List<string> {
                "IRRADIATED TABLET", "TABLET", "ADDS IRRADIATED TO A MAP", "10 USES REMAINING",
                "CAN BE USED IN A PERSONAL MAP DEVICE TO ADD MODIFIERS TO A MAP."
            }, ItemRarity.Normal);
            var tabIrr10Eval = ItemParser.EvaluateItem(tabIrr10, rules, config, null, statMatrix, "FreeSlot", -1, -1, 1, 1, Rectangle.Empty, null);
            var tabIrr3 = ItemParser.Parse(new List<string> {
                "IRRADIATED TABLET", "TABLET", "ADDS IRRADIATED TO A MAP", "3 USES REMAINING"
            }, ItemRarity.Normal);
            var tabIrr3Eval = ItemParser.EvaluateItem(tabIrr3, rules, config, null, statMatrix, "FreeSlot", -1, -1, 1, 1, Rectangle.Empty, null);

            var tabBreach10 = ItemParser.Parse(new List<string> {
                "BOUNTIFUL BREACH TABLET OF SPLINTERS", "TABLET", "ADDS AN OTHERWORLDY BREACH TO A MAP", "10 USES REMAINING",
                "7% INCREASED QUANTITY OF ITEMS FOUND IN MAP", "18% INCREASED QUANTITY OF BREACH SPLINTERS DROPPED BY BREACH MONSTERS IN AREA"
            }, ItemRarity.Rare);
            var tabBreach10Eval = ItemParser.EvaluateItem(tabBreach10, rules, config, null, statMatrix, "FreeSlot", -1, -1, 1, 1, Rectangle.Empty, null);

            // SAME great mods on Breach Tablet, but ONLY 2 uses remaining -> steep value decay -> MUST be Junk!
            var tabBreach2 = ItemParser.Parse(new List<string> {
                "BOUNTIFUL BREACH TABLET OF SPLINTERS", "TABLET", "ADDS AN OTHERWORLDY BREACH TO A MAP", "2 USES REMAINING",
                "7% INCREASED QUANTITY OF ITEMS FOUND IN MAP", "18% INCREASED QUANTITY OF BREACH SPLINTERS DROPPED BY BREACH MONSTERS IN AREA"
            }, ItemRarity.Rare);
            var tabBreach2Eval = ItemParser.EvaluateItem(tabBreach2, rules, config, null, statMatrix, "FreeSlot", -1, -1, 1, 1, Rectangle.Empty, null);

            // Verify ALL 8 Tablet BaseTypes infer accurately across all mechanics
            var all8Check = new Tuple<string, string>[] {
                Tuple.Create("Adds Irradiated to a Map", "Irradiated Tablet"),
                Tuple.Create("Adds an Otherworldy Breach to a Map", "Breach Tablet"),
                Tuple.Create("Adds a Mirror of Delirium to a Map", "Delirium Tablet"),
                Tuple.Create("Adds a Kalguuran Expedition to a Map", "Expedition Tablet"),
                Tuple.Create("Adds Ritual Altars to a Map", "Ritual Tablet"),
                Tuple.Create("Adds Abysses to a Map", "Abyss Tablet"),
                Tuple.Create("Empowers the Map Boss of a Map", "Overseer Tablet"),
                Tuple.Create("Adds Vaal Beacons to a Map", "Temple Tablet")
            };
            bool all8Ok = true;
            foreach (var t8 in all8Check) {
                if (ItemParser.InferTabletBaseType(t8.Item1) != t8.Item2) all8Ok = false;
            }
            if (tabIrr10.Category != "TABLET" || tabIrr10.TabletUsesRemaining != 10 || tabIrr10Eval.Verdict != EvalVerdict.Craft ||
                tabIrr3Eval.Verdict != EvalVerdict.Junk ||
                tabBreach10.BaseType != "Breach Tablet" || tabBreach10Eval.Verdict != EvalVerdict.Check ||
                tabBreach2Eval.Verdict != EvalVerdict.Junk || !all8Ok) {
                Console.WriteLine(string.Format("[FAIL] Tablet_Evaluation | irr10={0}({1}u) irr3={2} breach10={3}/{4} breach2={5} all8={6}",
                    tabIrr10Eval.Verdict, tabIrr10.TabletUsesRemaining, tabIrr3Eval.Verdict, tabBreach10.BaseType, tabBreach10Eval.Verdict, tabBreach2Eval.Verdict, all8Ok));
                return 1;
            }
            Console.WriteLine(string.Format("[PASS] Tablet_Evaluation                        | All 8 types OK, Irr(10u)=Craft, Irr(3u)=Junk, Breach(10u)={0}, Breach(2u)=Junk",
                tabBreach10Eval.Matrix != null ? tabBreach10Eval.Matrix.Grade : "?"));

            // Verify real log Unique recovery bugs: Gatecrasher (3-line shifted header) & Decree of Flight (OCR noise)
            var gateParsed = ItemParser.Parse(new List<string> {
                "Reforgugt8erich", "UNIQUE", "INVENTORY", "COSMETICS", "GATECRASHER", "STURDY CROSSBOW",
                "EZOMYTE CROSSBOW: ITEM LEVEL 80", "PHYSICAL DAMAGE: 12-60", "ATTACKS PER SECOND: 1.45",
                "REQUIRES: LEVEL 10, 20 STR, 20 DEX", "ADDS 1 TO 35 PHYSICAL DAMAGE"
            }, ItemRarity.Unique);
            var decreeParsed = ItemParser.Parse(new List<string> {
                "UNIQUE", "INSPECT", "DECREE OF FLIG+Rcy", "ANCIENT LEGGIN)CMS", "BOOTS: ITEM LEVEL 84",
                "ARMOUR: 399", "ENERGY SHIELD: 110", "REQUIRES: LEVEL 65, 56 STR, 56 INT", "30% INCREASED MOVEMENT SPEED"
            }, ItemRarity.Unique);
            if (tradeService != null) {
                tradeService.EnsureUniqueCatalogLoaded();
                if (tradeService.UniqueCatalogCount > 100) {
                    string gMatch, dMatch;
                    bool gOk = tradeService.TryMatchOfficialUniqueFromItem(gateParsed, out gMatch);
                    bool dOk = tradeService.TryMatchOfficialUniqueFromItem(decreeParsed, out dMatch);
                    if (!gOk || gMatch != "Gatecrasher" || !dOk || dMatch != "Decree of Flight") {
                        Console.WriteLine(string.Format("[FAIL] Unique_CatalogRecovery | gate={0}('{1}') decree={2}('{3}')", gOk, gMatch, dOk, dMatch));
                        return 1;
                    }
                    Console.WriteLine(string.Format("[PASS] Unique_CatalogRecovery                   | Gatecrasher='{0}', DecreeOfFlight='{1}' (catalog={2} entries)",
                        gMatch, dMatch, tradeService.UniqueCatalogCount));
                }
            }

            // Verify Russian PoE 2 Clipboard parsing + StatMatrix bilingual matching + SmartPriceCheck filter plan!
            var ruClipboardTests = new Tuple<string, string, ItemRarity, string, EvalVerdict>[] {
                Tuple.Create("RU_Clip_BroodGyre_TripleElePct_Ring",
@"Класс предмета: Кольца
Редкость: Редкий
Виток выводка
Железное кольцо
--------
Требования:
Уровень: 60
--------
Уровень предмета: 81
--------
Добавляет от 1 до 4 физического урона к атакам (собственное)
--------
33% увеличение урона от огня
36% увеличение урона от холода
40% увеличение урона от молнии
+26 к ловкости
+29% к сопротивлению холоду", ItemRarity.Rare, "RING", EvalVerdict.Check),

                Tuple.Create("RU_Clip_Magic_Amulet_iLvl81_Craft",
@"Класс предмета: Амулеты
Редкость: Волшебный
Звёздный амулет
--------
Требования:
Уровень: 48
--------
Уровень предмета: 81
--------
+10 ко всем характеристикам (собственное)
--------
+118 к максимуму здоровья", ItemRarity.Magic, "AMULET", EvalVerdict.Craft),

                Tuple.Create("RU_Clip_Boots_NoMoveSpeed_Junk",
@"Класс предмета: Сапоги
Редкость: Редкий
Штормовые сапоги
Боевые сапоги
--------
Броня: 310
--------
Требования:
Уровень: 68
--------
Уровень предмета: 82
--------
+132 к максимуму здоровья
+39% к сопротивлению огню
+38% к сопротивлению холоду
+24% к сопротивлению хаосу", ItemRarity.Rare, "BOOTS", EvalVerdict.Junk),

                Tuple.Create("RU_Clip_LowDps_2HSword_EleMultiRange_Junk",
@"Класс предмета: Двуручные мечи
Редкость: Редкий
Мрачное жало
Фламберг
--------
Физический урон: 110-185
Урон от стихий: 98-169, 4-95
Атак в секунду: 1.00
--------
Требования:
Уровень: 68
--------
Уровень предмета: 79
--------
+3 к уровню всех камней умений ближнего боя", ItemRarity.Rare, "TWO HAND SWORD", EvalVerdict.Junk),

                Tuple.Create("RU_Clip_CoW_ApocalypseSlicer_STier",
@"Класс предмета: Двуручные мечи
Редкость: Редкий
Рассекатель апокалипсиса
Большой меч
--------
Качество: +20% (усилено)
Физический урон: 340-785 (усилено)
Атак в секунду: 1.00
--------
Требования:
Уровень: 73
--------
Уровень предмета: 79
--------
155% увеличение физического урона
Добавляет от 22 до 48 физического урона
Ваши песчаные диски становятся вампирскими — Неизменяемое значение
Вызывает срабатывание Лужи крови при истечении длительности ваших песчаных дисков — Неизменяемое значение
+3 к уровню всех умений атак", ItemRarity.Rare, "TWO HAND SWORD", EvalVerdict.Check),

                Tuple.Create("RU_Clip_Gloves_MeleeLifeRes_Check",
@"Класс предмета: Перчатки
Редкость: Редкий
Хватка бури
Укреплённые наручи
--------
Требования:
Уровень: 65
--------
Уровень предмета: 82
--------
+2 к уровню всех камней умений ближнего боя
+126 к максимуму здоровья
+38% к сопротивлению огню
+36% к сопротивлению холоду
15% увеличение радиуса обзора", ItemRarity.Rare, "GLOVES", EvalVerdict.Check),

                Tuple.Create("RU_Clip_AuraSpirit_Sceptre_Check",
@"Класс предмета: Скипетры
Редкость: Редкий
Моровый давитель
Скипетр стоика
--------
Требования:
Уровень: 48
--------
Уровень предмета: 82
--------
Союзники в вашем присутствии наносят от 17 до 30 дополнительного урона от огня атаками
29% увеличение духа
+34 к максимуму маны
52% увеличение духа
54% повышение скорости регенерации маны
34% увеличение дополнительного критического урона союзников в вашем присутствии
Союзники в вашем присутствии имеют 27% увеличение шанса критического удара", ItemRarity.Rare, "SCEPTRE", EvalVerdict.Check),

                Tuple.Create("RU_Clip_Amulet_CritDmgGlobal_Check",
@"Класс предмета: Амулеты
Редкость: Редкий
Нежелающий шнурок
Золотой амулет
--------
Требования:
Уровень: 43
--------
Уровень предмета: 81
--------
17% повышение редкости найденных предметов (собственное)
--------
38% увеличение уклонения
+4 ко всем характеристикам
27% увеличение бонуса к критическому урону
+1 к уровню всех камней умений чар", ItemRarity.Rare, "AMULET", EvalVerdict.Check)
            };

            foreach (var rt in ruClipboardTests) {
                var rp = ClipboardItemParser.ParseClipboardText(rt.Item2);
                var re = ItemParser.EvaluateItem(rp, rules, config, null, statMatrix, "StashNormal", 0, 0, 1, 1, Rectangle.Empty, null);
                bool rOk = rp.IsRussian && rp.Rarity == rt.Item3 && rp.Category == rt.Item4 && re.Verdict == rt.Item5;
                if (rt.Item1 == "RU_Clip_AuraSpirit_Sceptre_Check" && (re.UsefulModCount < 4 || re.Matrix == null || re.Matrix.ScoredMods.Count < 4)) {
                    rOk = false;
                }
                if (rt.Item1 == "RU_Clip_Amulet_CritDmgGlobal_Check" && re.Reason.IndexOf("(Jewel)", StringComparison.OrdinalIgnoreCase) >= 0) {
                    rOk = false;
                }
                if (!rOk) {
                    Console.WriteLine(string.Format("[FAIL] {0} | ru={1} rarity={2}!={3} cat={4}!={5} verdict={6}!={7} useful={8} reason={9}",
                        rt.Item1, rp.IsRussian, rp.Rarity, rt.Item3, rp.Category, rt.Item4, re.Verdict, rt.Item5, re.UsefulModCount, re.Reason));
                    return 1;
                }
                Console.WriteLine(string.Format("[PASS] {0,-42} | RU {1,-6} {2,-14} iLvl={3} -> {4,-6} ({5})",
                    rt.Item1, rp.Rarity, rp.Category, rp.ItemLevel, re.Verdict, re.Reason));
            }

            // Verify Magic prefixed/suffixed official base extraction (fixes Craft base HTTP 400 on 'Большой меч полудня')
            if (tradeService != null) {
                string ruBase, enBase;
                bool okRuBase = tradeService.TryMatchOfficialBaseType("Большой меч полудня", true, out ruBase);
                bool okEnBase = tradeService.TryMatchOfficialBaseType("Unassailable Amber Amulet of Immortality", false, out enBase);
                if (!okRuBase || ruBase != "Большой меч" || !okEnBase || enBase != "Amber Amulet") {
                    Console.WriteLine(string.Format("[FAIL] MagicBase_Extraction | ru={0}('{1}') en={2}('{3}')", okRuBase, ruBase, okEnBase, enBase));
                    return 1;
                }
                Console.WriteLine(string.Format("[PASS] MagicBase_Extraction                     | RU='{0}', EN='{1}' (no HTTP 400)", ruBase, enBase));
            }

            int spW, spH, scW, scH;
            ItemParser.GetCategorySlotSize("SPEAR", out spW, out spH);
            ItemParser.GetCategorySlotSize("SCEPTRE", out scW, out scH);
            if (spW != 1 || spH != 4 || scW != 2 || scH != 3) {
                Console.WriteLine(string.Format("[FAIL] CategorySlotSize_SpearSceptre | spear={0}x{1} sceptre={2}x{3}", spW, spH, scW, scH));
                return 1;
            }
            Console.WriteLine("[PASS] CategorySlotSize_SpearSceptre            | SPEAR=1x4, SCEPTRE=2x3");

            // Verify FOE MARCH (15 div Boots): SmartFilterPlan MUST keep ALL 5 value drivers (Life + Armour->Ele + MS=30 exact + Chaos Res + Total Ele Res)
            // and NEVER let Flat Armour steal a filter slot from Chaos Res / Fire Res!
            var foeParsed = ItemParser.Parse(new List<string> {
                "PREFIX", "SUFFIX", "FOE MARCH", "TOTEMIC GREAVES", "BOOTS: ITEM LEVEL 80",
                "ARMOUR:", "REQUIRES: LEVEL 61, 81 STR",
                "18% INCREASED ARMOUR, EVASION AND ENERGY SHIELD",
                "+150(140-159) TO MAXIMUM LIFE", "+146(128-159) TO ARMOUR",
                "30% INCREASED MOVEMENT SPEED", "+42(38-43)% OF ARMOUR ALSO APPLIES TO ELEMENTAL DAMAGE",
                "+20(20-23)% TO CHAOS RESISTANCE", "+32(31-35)% TO FIRE RESISTANCE"
            }, ItemRarity.Rare);
            var foeMat = statMatrix.Assess(foeParsed);
            var foePlan = TradeService.BuildSmartFilterPlan(foeParsed, foeMat);
            bool foeLife = false, foeArmEle = false, foeMs30 = false, foeChaos = false, foeEleRes = false, foeFlatAr = false;
            foreach (var sm in foePlan.SelectedMods) {
                if (sm.TradeStatId == "pseudo.pseudo_total_life") foeLife = true;
                if (sm.TradeStatId == "explicit.stat_3362812763") foeArmEle = true;
                if (sm.TradeStatId == "explicit.stat_2250533757" && sm.ExactRoll && Math.Abs(sm.RolledValue - 30) < 0.1) foeMs30 = true;
                if (sm.TradeStatId == "explicit.stat_2923486259") foeChaos = true;
                if (sm.TradeStatId == "pseudo.pseudo_total_elemental_resistance") foeEleRes = true;
                if (sm.TradeStatId == "explicit.stat_3484657501") foeFlatAr = true;
            }
            if (!foeLife || !foeArmEle || !foeMs30 || !foeChaos || !foeEleRes || foeFlatAr) {
                Console.WriteLine(string.Format("[FAIL] FoeMarch_Boots_SmartFilterPlan | life={0} armEle={1} ms30={2} chaos={3} eleRes={4} flatAr={5}",
                    foeLife, foeArmEle, foeMs30, foeChaos, foeEleRes, foeFlatAr));
                return 1;
            }
            Console.WriteLine("[PASS] FoeMarch_Boots_SmartFilterPlan           | 5 stats: Life+ArmEle+MS(30 exact)+ChaosRes+TotalEleRes (FlatArmour evicted)");

            // Verify CHIMERIC PACE (50 div Boots with "QUALITY:" line): MUST NOT be hijacked into Unique 'Duality' when tradeService catalog is active!
            var chimParsed = ItemParser.Parse(new List<string> {
                "ER's", "PREFIX", "SUFFIX", "CHIMERIC PACE", "TASALIAN GREAVES", "BOOTS: ITEM LEVEL 81",
                "QUALITY:", "+20%", "ARMOUR: 1151", "REQUIRES: LEVEL 80, 108 STR",
                "18% INCREASED ARMOUR, EVASION AND ENERGY SHIELD",
                "87(80-91)% INCREASED ARMOUR", "+188(160-190) TO ARMOUR",
                "30% INCREASED MOVEMENT SPEED", "+27(24-27)% TO CHAOS RESISTANCE",
                "+41(38-43)% OF ARMOUR ALSO APPLIES TO ELEMENTAL DAMAGE",
                "+33(31-35)% TO FIRE RESISTANCE"
            }, ItemRarity.Rare);
            var chimEval = ItemParser.EvaluateItem(chimParsed, rules, config, tradeService, statMatrix, "Inventory", 4, 2, 2, 2, Rectangle.Empty, buildProfile);
            var chimPlan = TradeService.BuildSmartFilterPlan(chimParsed, chimEval.Matrix);
            bool chimArmEle = false, chimChaos = false, chimEleRes = false, chimMs30 = false, chimLocalArPct = false;
            foreach (var sm in chimPlan.SelectedMods) {
                if (sm.TradeStatId == "explicit.stat_3362812763") chimArmEle = true;
                if (sm.TradeStatId == "explicit.stat_2923486259") chimChaos = true;
                if (sm.TradeStatId == "pseudo.pseudo_total_elemental_resistance") chimEleRes = true;
                if (sm.TradeStatId == "explicit.stat_2250533757" && sm.ExactRoll && Math.Abs(sm.RolledValue - 30) < 0.1) chimMs30 = true;
                if (sm.TradeStatId == "explicit.stat_1062208444") chimLocalArPct = true;
            }
            if (chimParsed.Rarity != ItemRarity.Rare || chimParsed.Title != "CHIMERIC PACE" || chimEval.Verdict != EvalVerdict.Check ||
                !chimPlan.IncludeDefenses || !chimArmEle || !chimChaos || !chimEleRes || !chimMs30 || chimLocalArPct) {
                Console.WriteLine(string.Format("[FAIL] ChimericPace_NoDualityHijack | rarity={0} title='{1}' verdict={2} incDef={3} armEle={4} chaos={5} eleRes={6} ms30={7} localArPct={8}",
                    chimParsed.Rarity, chimParsed.Title, chimEval.Verdict, chimPlan.IncludeDefenses, chimArmEle, chimChaos, chimEleRes, chimMs30, chimLocalArPct));
                return 1;
            }
            Console.WriteLine("[PASS] ChimericPace_NoDualityHijack             | Rare 'CHIMERIC PACE' -> Check (AR=1151+MS30+ArmEle+Chaos+EleRes, no Duality!)");

            // Verify 1-mod Magic Delirium Tablet with noisy Rare header -> Craft (not Junk!)
            var delTabParsed = ItemParser.Parse(new List<string> {
                "IMPLICIT", "PREFIX", "STASH", "BREEDING DELIRIUM TABLET", "TABLET: ITEM LEVEL 81",
                "ADDS A MIRROR OF DELIRIUM TO A MAP", "10 USES REMAINING", "7(5-7)% INCREASED PACK SIZE IN MAP"
            }, ItemRarity.Rare);
            var delTabEval = ItemParser.EvaluateItem(delTabParsed, rules, config, null, statMatrix, "StashQuad", 1, 9, 1, 1, Rectangle.Empty, null);
            if (delTabParsed.Rarity != ItemRarity.Magic || delTabEval.Verdict != EvalVerdict.Craft) {
                Console.WriteLine(string.Format("[FAIL] BreedingDeliriumTablet_Magic10Uses | rarity={0} verdict={1}", delTabParsed.Rarity, delTabEval.Verdict));
                return 1;
            }
            Console.WriteLine("[PASS] BreedingDeliriumTablet_Magic10Uses       | Magic Delirium Tablet (10u, 7% Pack) -> Craft");

            int passed = 0, failed = 0;
            Console.WriteLine("=== PARSER, CRAFTING & BUILD-FIT REGRESSION SUITE (" + cases.Length + " REAL LOG CASES) ===");
            foreach (var tc in cases) {
                var parsed = ItemParser.Parse(new List<string>(tc.Lines), tc.HeaderRarity);
                // Pass null tradeService so test runs offline instantaneously with zero API calls
                var eval = ItemParser.EvaluateItem(parsed, rules, config, null, statMatrix, "StashNormal", 0, 0, 1, 1, Rectangle.Empty, buildProfile);
                string err = "";
                if (parsed.Rarity != tc.ExpRarity) err += string.Format("RARITY({0}!={1}) ", parsed.Rarity, tc.ExpRarity);
                if (parsed.ItemLevel != tc.ExpItemLevel) err += string.Format("ILVL({0}!={1}) ", parsed.ItemLevel, tc.ExpItemLevel);
                if (parsed.RequiresLevel != tc.ExpReqLevel) err += string.Format("REQ({0}!={1}) ", parsed.RequiresLevel, tc.ExpReqLevel);
                if (eval.Verdict != tc.ExpVerdict) err += string.Format("VERDICT({0}!={1}) ", eval.Verdict, tc.ExpVerdict);
                if (!string.IsNullOrEmpty(tc.ExpTitleNotEq) && string.Equals(parsed.Title, tc.ExpTitleNotEq, StringComparison.OrdinalIgnoreCase)) {
                    err += "BAD_TITLE(" + parsed.Title + ") ";
                }
                if (buildProfile != null && buildProfile.Enabled && tc.ExpBuildFit.HasValue &&
                    (eval.BuildFit == null || eval.BuildFit.Grade != tc.ExpBuildFit.Value)) {
                    err += string.Format("BUILD({0}!={1}) ", eval.BuildFit != null ? eval.BuildFit.Grade.ToString() : "null", tc.ExpBuildFit.Value);
                }
                bool ok = string.IsNullOrEmpty(err);
                if (ok) passed++; else failed++;
                Console.WriteLine(string.Format("[{0}] {1,-42} | {2,-6} iLvl={3,-2} req={4,-2} Title='{5}' -> {6,-7} ({7}) {8}",
                    ok ? "PASS" : "FAIL", tc.Name, parsed.Rarity,
                    parsed.ItemLevel.HasValue ? parsed.ItemLevel.Value.ToString() : "-",
                    parsed.RequiresLevel.HasValue ? parsed.RequiresLevel.Value.ToString() : "-",
                    parsed.Title, eval.Verdict, eval.Reason, err));
            }
            Console.WriteLine(string.Format("=== PARSER REGRESSION SUMMARY: {0} PASSED / {1} FAILED (Total {2}) ===", passed, failed, passed + failed));
            return failed == 0 ? 0 : 1;
        }

        private static int RunLiveSmartPriceCheckTest(TradeService tradeService, StatMatrix statMatrix, List<DecodedTradeRule> rules) {
            string league = (rules != null && rules.Count > 0 && !string.IsNullOrEmpty(rules[0].League))
                ? rules[0].League
                : "Conquerors of Wraeclast";
            tradeService.FetchLiveCurrencyRates(league);
            Console.WriteLine("=== LIVE SMART PRICE CHECK TEST (Alt+W engine, League=" + league + ") ===");

            var testItems = new Tuple<string, ItemRarity, string[]>[] {
                Tuple.Create("Rare Gloves (+2 Melee + Life + Dual Res + 2 Junk Mods)", ItemRarity.Rare, new[] {
                    "PREFIX", "SUFFIX", "STORM MITTS", "RUNEFORGED HARDENED BRACERS", "GLOVES: ITEM LEVEL 80",
                    "REQUIRES: LEVEL 65", "+124 TO MAXIMUM LIFE", "+38% TO FIRE RESISTANCE", "+36% TO COLD RESISTANCE",
                    "+2 TO LEVEL OF ALL MELEE SKILLS", "GAIN 8 LIFE PER ENEMY KILLED", "15% INCREASED LIGHT RADIUS"
                }),
                Tuple.Create("Rare Ruby Jewel (Rage + 12% Sword Dmg + 2 Junk Mods)", ItemRarity.Rare, new[] {
                    "PREFIX", "SUFFIX", "BEHEMOTH CUT", "RUBY", "JEWEL: ITEM LEVEL 80",
                    "12% INCREASED DAMAGE WITH SWORDS", "DAMAGE PENETRATES 7% FIRE RESISTANCE",
                    "GAIN 1 RAGE ON MELEE HIT", "11% INCREASED STUN THRESHOLD"
                }),
                Tuple.Create("Apocalypse Slicer Greatsword (Base=Greatsword + pDPS + Phys% + CoW + +3 Attack)", ItemRarity.Rare, new[] {
                    "PREFIX", "SUFFIX", "APOCALYPSE SLICER", "GREATSWORD", "TWO HAND SWORD: ITEM LEVEL 79",
                    "QUALITY: +20%", "PHYSICAL DAMAGE: 340-785", "LIGHTNING DAMAGE: 2-102", "ATTACKS PER SECOND: 1.00",
                    "REQUIRES: LEVEL 73, 171 STR, 62 DEX",
                    "155(155-169)% INCREASED PHYSICAL DAMAGE", "ADDS 2(1-6) TO 102(85-112) LIGHTNING DAMAGE",
                    "ADDS 22(21-32) TO 48(36-54) PHYSICAL DAMAGE",
                    "YOUR SAND DISKS ARE VAMPIRIC — UNSCALABLE VALUE",
                    "TRIGGER BLOOD POOVWHEN YOUR SAND DISKS EXPIRE — UNSCALABLE VALUE",
                    "+29(28-30) TO STRENGTH", "+3 TO LEVEL OF ALL ATTACK SKILLS"
                }),
                Tuple.Create("Brood Mantle Evasion Chest (EV=1257 Q20=1508 + Local EV% 148 + 89% EleRes + 18% Defl)", ItemRarity.Rare, new[] {
                    "PREFIX", "SUFFIX", "BROOD MANTLE", "EXQUISITE VEST", "BODY ARMOUR: ITEM LEVEL 86",
                    "EVASION RATING:", "1257", "REQUIRES: LEVEL 65, 105 DEX",
                    "IGNORE ALL MOVEMENT PENALTIES FROM ARMOUR",
                    "GAIN DEFLECTION RATING EQUAL TO 18% OF EVASION RATING",
                    "+82 TO EVASION RATING", "118% INCREASED EVASION RATING",
                    "+44% TO FIRE RESISTANCE", "+45% TO LIGHTNING RESISTANCE",
                    "30% INCREASED EVASION RATING", "+31 TO MAXIMUM LIFE"
                })
            };

            int ok = 0;
            foreach (var ti in testItems) {
                var parsed = ItemParser.Parse(new List<string>(ti.Item3), ti.Item2);
                var mat = statMatrix.Assess(parsed);
                var snap = tradeService.SmartPriceCheckItem(parsed, mat, league);
                string flts = snap.AppliedFilters != null ? string.Join(", ", snap.AppliedFilters.ToArray()) : "";
                var samplePrices = new List<string>();
                if (snap.Samples != null) {
                    foreach (var s in snap.Samples) samplePrices.Add(string.Format("{0:0.#} {1}", s.Amount, s.Currency));
                }
                bool pass = snap != null && (snap.Samples.Count > 0 || snap.CooldownSec > 0) && !string.IsNullOrEmpty(snap.TradeUrl);
                if (pass) ok++;
                Console.WriteLine(string.Format("[{0}] {1}\n  Lots={2} | Floor={3:0.#} Med={4:0.#} {5} | Step={6} Tol={7:0%} Ignored={8}\n  Filters=[{9}]\n  Prices=[{10}]\n  URL={11}\n  Err={12}",
                    pass ? "PASS" : "FAIL", ti.Item1, snap.TotalListings, snap.FloorPrice, snap.MedianPrice, snap.Currency ?? "",
                    snap.RelaxationStep, snap.ToleranceUsed, snap.IgnoredModCount, flts,
                    string.Join(", ", samplePrices.ToArray()), snap.TradeUrl ?? "", snap.Error ?? ""));
            }

            // Live RU Trade API verification (ru.pathofexile.com): Russian Rare Gloves from clipboard!
            string ruGlovesClip = @"Класс предмета: Перчатки
Редкость: Редкий
Хватка бури
Укреплённые наручи
--------
Требования:
Уровень: 65
--------
Уровень предмета: 82
--------
+2 к уровню всех камней умений ближнего боя
+124 к максимуму здоровья
+38% к сопротивлению огню
+36% к сопротивлению холоду
15% увеличение радиуса обзора";
            var ruParsed = ClipboardItemParser.ParseClipboardText(ruGlovesClip);
            var ruMat = statMatrix.Assess(ruParsed);
            var ruSnap = tradeService.SmartPriceCheckItem(ruParsed, ruMat, league);
            bool ruPass = ruSnap != null && (ruSnap.Samples.Count > 0 || ruSnap.CooldownSec > 0) &&
                          !string.IsNullOrEmpty(ruSnap.TradeUrl) && ruSnap.TradeUrl.StartsWith("https://ru.pathofexile.com/");
            if (ruPass) ok++;
            Console.WriteLine(string.Format("[{0}] RU Clipboard Gloves -> ru.pathofexile.com\n  Lots={1} | Floor={2:0.#} {3} Med={4:0.#} {5} | URL={6}",
                ruPass ? "PASS" : "FAIL", ruSnap.TotalListings, ruSnap.FloorPrice, ruSnap.FloorCurrency ?? ruSnap.Currency ?? "",
                ruSnap.MedianPrice, ruSnap.Currency ?? "", ruSnap.TradeUrl ?? ""));
            return ok == testItems.Length + 1 ? 0 : 1;
        }

        private static int RunTimingBenchmark(AppConfig config, OcrEngineWrapper ocr, StatMatrix statMatrix, List<DecodedTradeRule> rules) {
            var cases = GetAllRegressionCases();
            int rw = config.ReferenceResolution.Width, rh = config.ReferenceResolution.Height;
            int screenW = Screen.PrimaryScreen.Bounds.Width, screenH = Screen.PrimaryScreen.Bounds.Height;

            // Measure real live CopyFromScreen latency (5 runs after 1 warmup; fallback to 22ms estimate if run in headless shell)
            double singleCapMs = 22.0;
            bool measuredRealCap = false;
            try {
                using (var wBmp = ocr.CaptureFullScreen(screenW, screenH)) { }
                double capSum = 0;
                const int capRuns = 5;
                for (int r = 0; r < capRuns; r++) {
                    var swCap = System.Diagnostics.Stopwatch.StartNew();
                    using (var b = ocr.CaptureFullScreen(screenW, screenH)) { }
                    capSum += swCap.Elapsed.TotalMilliseconds;
                }
                singleCapMs = capSum / capRuns;
                measuredRealCap = true;
            } catch {
                measuredRealCap = false;
            }
            int altWaitMs = (config.Overlay != null && config.Overlay.GfnAltHoldMs > 0) ? config.Overlay.GfnAltHoldMs : 140;
            double oldF2CaptureStageMs = 25.0 + singleCapMs + altWaitMs + singleCapMs; // Hide + Cap1 + AltWait + Cap2
            double newF2CaptureStageMs = 25.0 + altWaitMs + singleCapMs;               // Hide + AltWait + 1 single Cap

            // Preload all available bitmaps as pure in-memory 32bppArgb (identical to live CaptureFullScreen!)
            var loaded = new List<Tuple<RegCase, Bitmap>>();
            foreach (var tc in cases) {
                if (!File.Exists(tc.Path) || tc.ExpCat == null || tc.ExpCat == "NONE") continue;
                using (var rawBmp = new Bitmap(tc.Path)) {
                    var memBmp = new Bitmap(rawBmp.Width, rawBmp.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(memBmp)) g.DrawImageUnscaled(rawBmp, 0, 0);
                    loaded.Add(Tuple.Create(tc, memBmp));
                }
            }

            // Full JIT warmup of ALL stages (Grid, OCR, Parse, StatMatrix, EvaluateItem) BEFORE timing so Pass A & B have ZERO JIT bias!
            if (loaded.Count > 0) {
                var wRect = new Rectangle(loaded[0].Item1.Cx - 18, loaded[0].Item1.Cy - 18, 36, 36);
                var wo1 = ocr.RecognizeFromFullBitmap(loaded[0].Item2, wRect, true, null, false);
                var wp1 = ItemParser.Parse(wo1.Lines, wo1.DetectedRarity);
                ItemParser.EvaluateItem(wp1, rules, config, null, statMatrix, "StashQuad", 0, 0, 1, 1, Rectangle.Empty);
                var wo2 = ocr.RecognizeFromFullBitmap(loaded[0].Item2, wRect, true, null, true);
                var wp2 = ItemParser.Parse(wo2.LineInfos, wo2.DetectedRarity);
                ItemParser.EvaluateItem(wp2, rules, config, null, statMatrix, "StashQuad", 0, 0, 1, 1, Rectangle.Empty);
            }

            Console.WriteLine("====================================================================================");
            Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "BENCHMARK: {0} REAL SCREENSHOTS | CopyFromScreen({1}x{2}) = {3:F1}ms ({4}) | AltWait = {5}ms",
                loaded.Count, screenW, screenH, singleCapMs, measuredRealCap ? "measured" : "headless-est", altWaitMs));
            Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "F2 Capture Stage (2.1-2.2): OLD (2 shots) = {0:F1}ms -> NEW (1 shot) = {1:F1}ms ({2:+0.0;-0.0;0.0}ms)",
                oldF2CaptureStageMs, newF2CaptureStageMs, newF2CaptureStageMs - oldF2CaptureStageMs));
            Console.WriteLine("====================================================================================");

            double[] baseTotals = new double[7]; // grid, box, pre, up, ocr, parse, eval
            double[] newTotals = new double[8];  // grid, box, pre, up, ocr, tag, parse, eval
            int baseCatOk = 0, newCatOk = 0;
            int totalFlavorTrimmed = 0, totalRunesSeparated = 0, totalSpecialFlags = 0;

            const int repeats = 3;
            Console.WriteLine(string.Format("{0,-28} | {1,7} | {2,7} | {3,7} | {4,-38} | {5}",
                "Screenshot", "OLD ms", "NEW ms", "Delta%", "NEW Nested (grid/box/pre/up/ocr/tag/p/e)", "Accuracy / Flags"));
            Console.WriteLine(new string('-', 128));

            foreach (var item in loaded) {
                var tc = item.Item1;
                var bmp = item.Item2;
                var cursor = new Point(tc.Cx, tc.Cy);
                bool isInv = tc.ExpectedGrid == "Inventory";
                bool isEq = tc.ExpectedGrid == "Equipped";
                bool isLeft = !isInv && !isEq;

                double bGrid = 0, bBox = 0, bPre = 0, bUp = 0, bOcr = 0, bParse = 0, bEval = 0;
                double nGrid = 0, nBox = 0, nPre = 0, nUp = 0, nOcr = 0, nTag = 0, nParse = 0, nEval = 0;
                ParsedItem lastBaseP = null, lastNewP = null;
                TooltipOcrResult lastNewOcr = null;

                for (int rep = 0; rep < repeats; rep++) {
                    // --- PASS A: BASELINE (ColorSegmentation = OFF) ---
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    int c0 = -1, r0 = -1, w = 1, h = 1;
                    Rectangle itemRect = Rectangle.Empty;
                    if (isInv) { bool d; ocr.TryDetectGreenHoverBox(bmp, config.Inventory, rw, rh, cursor, false, null, out c0, out r0, out w, out h, out itemRect, out d); }
                    else if (!isEq) { bool? q = ocr.DetectStashIsQuad(bmp, config.StashQuad, rw, rh); bool iq; ocr.TryDetectGreenHoverBox(bmp, config.StashQuad, rw, rh, cursor, true, q, out c0, out r0, out w, out h, out itemRect, out iq); }
                    bGrid += sw.Elapsed.TotalMilliseconds;

                    Rectangle cellForOcr = !itemRect.IsEmpty ? itemRect : new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                    var oBase = ocr.RecognizeFromFullBitmap(bmp, cellForOcr, isLeft, null, false);
                    bBox += oBase.TooltipBoxMs; bPre += oBase.PreCropMs; bUp += oBase.UpscaleMs; bOcr += oBase.WinRtOcrMs;

                    sw.Restart();
                    var pBase = ItemParser.Parse(oBase.Lines, oBase.DetectedRarity);
                    bParse += sw.Elapsed.TotalMilliseconds;
                    lastBaseP = pBase;

                    sw.Restart();
                    ItemParser.EvaluateItem(pBase, rules, config, null, statMatrix, tc.ExpectedGrid, c0, r0, pBase.SlotWidth, pBase.SlotHeight, itemRect);
                    bEval += sw.Elapsed.TotalMilliseconds;

                    // --- PASS B: NEW (ColorSegmentation = ON) ---
                    sw.Restart();
                    c0 = -1; r0 = -1; w = 1; h = 1; itemRect = Rectangle.Empty;
                    if (isInv) { bool d; ocr.TryDetectGreenHoverBox(bmp, config.Inventory, rw, rh, cursor, false, null, out c0, out r0, out w, out h, out itemRect, out d); }
                    else if (!isEq) { bool? q = ocr.DetectStashIsQuad(bmp, config.StashQuad, rw, rh); bool iq; ocr.TryDetectGreenHoverBox(bmp, config.StashQuad, rw, rh, cursor, true, q, out c0, out r0, out w, out h, out itemRect, out iq); }
                    nGrid += sw.Elapsed.TotalMilliseconds;

                    cellForOcr = !itemRect.IsEmpty ? itemRect : new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                    var oNew = ocr.RecognizeFromFullBitmap(bmp, cellForOcr, isLeft, null, true);
                    nBox += oNew.TooltipBoxMs; nPre += oNew.PreCropMs; nUp += oNew.UpscaleMs; nOcr += oNew.WinRtOcrMs; nTag += oNew.ColorTagMs;
                    lastNewOcr = oNew;

                    sw.Restart();
                    var pNew = ItemParser.Parse(oNew.LineInfos, oNew.DetectedRarity);
                    nParse += sw.Elapsed.TotalMilliseconds;
                    lastNewP = pNew;

                    sw.Restart();
                    ItemParser.EvaluateItem(pNew, rules, config, null, statMatrix, tc.ExpectedGrid, c0, r0, pNew.SlotWidth, pNew.SlotHeight, itemRect);
                    nEval += sw.Elapsed.TotalMilliseconds;
                }

                bGrid /= repeats; bBox /= repeats; bPre /= repeats; bUp /= repeats; bOcr /= repeats; bParse /= repeats; bEval /= repeats;
                nGrid /= repeats; nBox /= repeats; nPre /= repeats; nUp /= repeats; nOcr /= repeats; nTag /= repeats; nParse /= repeats; nEval /= repeats;

                double oldProc = bGrid + bBox + bPre + bUp + bOcr + bParse + bEval;
                double newProc = nGrid + nBox + nPre + nUp + nOcr + nTag + nParse + nEval;
                double pct = oldProc > 0 ? ((newProc - oldProc) / oldProc) * 100.0 : 0;

                baseTotals[0] += bGrid; baseTotals[1] += bBox; baseTotals[2] += bPre; baseTotals[3] += bUp; baseTotals[4] += bOcr; baseTotals[5] += bParse; baseTotals[6] += bEval;
                newTotals[0] += nGrid; newTotals[1] += nBox; newTotals[2] += nPre; newTotals[3] += nUp; newTotals[4] += nOcr; newTotals[5] += nTag; newTotals[6] += nParse; newTotals[7] += nEval;

                if (lastBaseP != null && string.Equals(lastBaseP.Category, tc.ExpCat, StringComparison.OrdinalIgnoreCase)) baseCatOk++;
                if (lastNewP != null && string.Equals(lastNewP.Category, tc.ExpCat, StringComparison.OrdinalIgnoreCase)) newCatOk++;
                if (lastNewOcr != null && lastNewOcr.FlavorTrimmed) totalFlavorTrimmed++;
                if (lastNewP != null) {
                    totalRunesSeparated += lastNewP.RuneLines.Count;
                    if (lastNewP.HasDesecratedMod || lastNewP.HasCraftedMod || lastNewP.HasForgemarkedMod) totalSpecialFlags++;
                }

                string flags = string.Format("rune={0} des={1} crft={2} cow={3}{4}",
                    lastNewP != null ? lastNewP.RuneLines.Count : 0,
                    lastNewP != null && lastNewP.HasDesecratedMod ? 1 : 0,
                    lastNewP != null && lastNewP.HasCraftedMod ? 1 : 0,
                    lastNewP != null && lastNewP.HasForgemarkedMod ? 1 : 0,
                    lastNewOcr != null && lastNewOcr.FlavorTrimmed ? (" trim=" + lastNewOcr.TrimmedPixelsY + "px") : "");

                string nested = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0:F1}/{1:F1}/{2:F1}/{3:F1}/{4:F1}/{5:F1}/{6:F1}/{7:F1}",
                    nGrid, nBox, nPre, nUp, nOcr, nTag, nParse, nEval);
                string pctStr = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:+0.0;-0.0;0.0}%", pct);
                Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0,-28} | {1,6:F1} | {2,6:F1} | {3,7} | {4,-40} | {5}",
                    tc.Name.Length > 28 ? tc.Name.Substring(0, 28) : tc.Name, oldProc, newProc, pctStr, nested, flags));
            }

            foreach (var item in loaded) item.Item2.Dispose();

            int n = Math.Max(1, loaded.Count);
            double avgOldProc = (baseTotals[0] + baseTotals[1] + baseTotals[2] + baseTotals[3] + baseTotals[4] + baseTotals[5] + baseTotals[6]) / n;
            double avgNewProc = (newTotals[0] + newTotals[1] + newTotals[2] + newTotals[3] + newTotals[4] + newTotals[5] + newTotals[6] + newTotals[7]) / n;
            double avgOldF2 = oldF2CaptureStageMs + avgOldProc;
            double avgNewF2 = newF2CaptureStageMs + avgNewProc;
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            Console.WriteLine("====================================================================================");
            Console.WriteLine("AVERAGE PER-STAGE TIMING (ms per F2 request):");
            Console.WriteLine(string.Format(inv, "  1. Capture + Alt Hold : OLD={0,6:F1}ms (2 shots) | NEW={1,6:F1}ms (1 shot)  | Delta={2:+0.0;-0.0;0.0}%",
                oldF2CaptureStageMs, newF2CaptureStageMs, ((newF2CaptureStageMs - oldF2CaptureStageMs) / oldF2CaptureStageMs) * 100.0));
            Console.WriteLine(string.Format(inv, "  2. Grid + Green Box   : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[0] / n, newTotals[0] / n));
            Console.WriteLine(string.Format(inv, "  3a. Tooltip Bounds    : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[1] / n, newTotals[1] / n));
            Console.WriteLine(string.Format(inv, "  3b. Header+Color+Trim : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[2] / n, newTotals[2] / n));
            Console.WriteLine(string.Format(inv, "  3c. Upscale 2x+Enh    : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[3] / n, newTotals[3] / n));
            Console.WriteLine(string.Format(inv, "  3d. WinRT OCR         : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[4] / n, newTotals[4] / n));
            Console.WriteLine(string.Format(inv, "  3e. Color Line Tagging: OLD={0,6:F1}ms           | NEW={1,6:F1}ms", 0.0, newTotals[5] / n));
            Console.WriteLine(string.Format(inv, "  4. ItemParser.Parse   : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[5] / n, newTotals[6] / n));
            Console.WriteLine(string.Format(inv, "  5. StatMatrix + Eval  : OLD={0,6:F1}ms           | NEW={1,6:F1}ms", baseTotals[6] / n, newTotals[7] / n));
            Console.WriteLine("------------------------------------------------------------------------------------");
            Console.WriteLine(string.Format(inv, "  LOCAL PIPELINE ONLY   : OLD={0,6:F1}ms | NEW={1,6:F1}ms | Delta={2:+0.0;-0.0;0.0}%",
                avgOldProc, avgNewProc, ((avgNewProc - avgOldProc) / avgOldProc) * 100.0));
            Console.WriteLine(string.Format(inv, "  FULL F2 END-TO-END    : OLD={0,6:F1}ms | NEW={1,6:F1}ms | Delta={2:+0.0;-0.0;0.0}%",
                avgOldF2, avgNewF2, ((avgNewF2 - avgOldF2) / avgOldF2) * 100.0));
            Console.WriteLine(string.Format(inv, "  ACCURACY & FEATURES   : CatOK OLD={0}/{2} vs NEW={1}/{2} | FlavorTrimmed={3} | RunesSeparated={4} | SpecialModItems={5}",
                baseCatOk, newCatOk, n, totalFlavorTrimmed, totalRunesSeparated, totalSpecialFlags));
            Console.WriteLine("====================================================================================");
            return 0;
        }

        private static int RunOfflineDebugReplay(string baseDir, AppConfig config, OcrEngineWrapper ocr, StatMatrix statMatrix, BuildProfile buildProfile, List<DecodedTradeRule> rules, string[] args) {
            string imgPath = args[1];
            int cx = int.Parse(args[2]);
            int cy = int.Parse(args[3]);
            bool? forceLeft = null;
            if (args.Length >= 5 && (args[4] == "left" || args[4] == "right")) forceLeft = (args[4] == "left");

            if (!File.Exists(imgPath)) {
                Console.WriteLine(Json.Serialize(new Dictionary<string, object> { { "ok", false }, { "error", "Image not found: " + imgPath } }));
                return 1;
            }

            var swTotal = System.Diagnostics.Stopwatch.StartNew();
            var timings = new OcrStageTimings();
            var ocrTrace = new OcrDebugTrace();
            var greenTrace = new GreenHoverDebugTrace();
            var bridge = new DebugBridge(baseDir, null, 0);

            using (var rawBmp = new Bitmap(imgPath)) {
                var bmp = new Bitmap(rawBmp.Width, rawBmp.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp)) g.DrawImageUnscaled(rawBmp, 0, 0);

                int sw = bmp.Width, sh = bmp.Height;
                int rw = config.ReferenceResolution.Width, rh = config.ReferenceResolution.Height;
                var cursor = new Point(cx, cy);
                bool isLeftPanel = forceLeft.HasValue ? forceLeft.Value : (cursor.X < sw / 2);

                var swBg = System.Diagnostics.Stopwatch.StartNew();
                GridConfig activeGrid = null;
                int startCol = -1, startRow = -1, spanW = 1, spanH = 1;
                Rectangle itemRect = Rectangle.Empty;
                Rectangle cellRect = new Rectangle(cursor.X - 18, cursor.Y - 18, 36, 36);
                bool greenDetected = false;
                bool usedQuad = true;

                Rectangle invBounds = config.Inventory != null && config.Inventory.Enabled ? config.Inventory.GetScaledBounds(sw, sh, rw, rh) : Rectangle.Empty;
                Rectangle stashBounds = config.StashQuad != null ? config.StashQuad.GetScaledBounds(sw, sh, rw, rh) : Rectangle.Empty;

                if (!invBounds.IsEmpty && invBounds.Contains(cursor)) {
                    activeGrid = config.Inventory;
                    isLeftPanel = false;
                    bool dummyQ;
                    greenDetected = ocr.TryDetectGreenHoverBox(bmp, config.Inventory, rw, rh, cursor, false, null,
                        out startCol, out startRow, out spanW, out spanH, out itemRect, out dummyQ, greenTrace);
                    if (greenDetected) cellRect = itemRect;
                    else { Rectangle tmp; if (config.Inventory.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmp)) cellRect = tmp; }
                } else if (!stashBounds.IsEmpty && stashBounds.Contains(cursor)) {
                    isLeftPanel = true;
                    bool? detQ = ocr.DetectStashIsQuad(bmp, config.StashQuad, rw, rh);
                    bool infQ;
                    greenDetected = ocr.TryDetectGreenHoverBox(bmp, config.StashQuad, rw, rh, cursor, true, detQ,
                        out startCol, out startRow, out spanW, out spanH, out itemRect, out infQ, greenTrace);
                    if (greenDetected) {
                        usedQuad = infQ;
                        activeGrid = usedQuad ? config.StashQuad : config.StashNormal;
                        cellRect = itemRect;
                    } else {
                        usedQuad = detQ.HasValue ? detQ.Value : true;
                        activeGrid = usedQuad ? config.StashQuad : config.StashNormal;
                        Rectangle tmp;
                        if (activeGrid.TryGetCell(cursor, sw, sh, rw, rh, out startCol, out startRow, out tmp)) cellRect = tmp;
                    }
                }
                timings.GridDetectMs = swBg.Elapsed.TotalMilliseconds;

                var ocrRes = ocr.RecognizeFromFullBitmap(bmp, cellRect, isLeftPanel, null, true, ocrTrace);
                timings.TooltipBoxMs = ocrRes.TooltipBoxMs;
                timings.PreCropMs = ocrRes.PreCropMs;
                timings.UpscaleMs = ocrRes.UpscaleMs;
                timings.WinRtOcrMs = ocrRes.WinRtOcrMs;
                timings.ColorTagMs = ocrRes.ColorTagMs;

                ParsedItem parsed = null;
                CellEvalResult eval = null;
                string status = "OK";
                string msg = null;

                if (!ocrRes.HasTooltip) {
                    status = "NO_TOOLTIP";
                    msg = ocrRes.SkipReason;
                } else {
                    swBg.Restart();
                    parsed = (ocrRes.LineInfos != null && ocrRes.LineInfos.Count > 0)
                        ? ItemParser.Parse(ocrRes.LineInfos, ocrRes.DetectedRarity)
                        : ItemParser.Parse(ocrRes.Lines, ocrRes.DetectedRarity);
                    timings.ParseMs = swBg.Elapsed.TotalMilliseconds;

                    if (string.IsNullOrEmpty(parsed.Category) || !parsed.HasItemBodyIndicators) {
                        status = "REJECTED_NON_ITEM";
                        msg = "Category=" + (parsed.Category ?? "NONE") + " bodyOk=" + parsed.HasItemBodyIndicators;
                    } else {
                        if (activeGrid != null && greenDetected && isLeftPanel) {
                            OcrEngineWrapper.RefineStashGridWithCategory(parsed.Category, ref usedQuad, ref startCol, ref startRow, ref spanW, ref spanH);
                            activeGrid = usedQuad ? config.StashQuad : config.StashNormal;
                            parsed.SlotWidth = spanW;
                            parsed.SlotHeight = spanH;
                        }
                        swBg.Restart();
                        eval = ItemParser.EvaluateItem(parsed, rules, config, null, statMatrix,
                            activeGrid != null ? activeGrid.Name : "OutsideGrid", startCol, startRow, parsed.SlotWidth, parsed.SlotHeight, itemRect, buildProfile);
                        timings.EvalMs = swBg.Elapsed.TotalMilliseconds;
                        msg = eval.Reason;
                    }
                }
                timings.TotalMs = swTotal.Elapsed.TotalMilliseconds;

                var rec = new DebugCaptureRecord {
                    Source = "OFFLINE_REPLAY",
                    Status = status,
                    Message = msg,
                    ScreenW = sw, ScreenH = sh,
                    CursorX = cursor.X, CursorY = cursor.Y,
                    IsLeftPanel = isLeftPanel,
                    GridName = activeGrid != null ? activeGrid.Name : "OutsideGrid",
                    UseQuadStash = usedQuad,
                    GreenDetected = greenDetected,
                    Col = startCol, Row = startRow, SpanW = spanW, SpanH = spanH,
                    ItemRect = DebugBridge.FormatRect(itemRect),
                    CellRect = DebugBridge.FormatRect(cellRect),
                    TooltipBox = DebugBridge.FormatRect(ocrRes.TooltipBoxScreen),
                    DetectedRarity = ocrRes.DetectedRarity.ToString(),
                    FlavorTrimmed = ocrRes.FlavorTrimmed,
                    TrimmedPixelsY = ocrRes.TrimmedPixelsY,
                    Parsed = DebugBridge.BuildParsedDict(parsed),
                    Evaluation = DebugBridge.BuildEvalDict(eval),
                    Timings = DebugBridge.BuildTimingsDict(timings)
                };
                if (ocrRes.LineInfos != null) {
                    foreach (var li in ocrRes.LineInfos) {
                        rec.OcrLines.Add(new Dictionary<string, object> {
                            { "text", li.Text }, { "textColor", li.TextColor.ToString() },
                            { "badgeColor", li.BadgeColor.ToString() }, { "centerY", li.CenterY }
                        });
                    }
                }
                rec = bridge.RecordCapture(rec, bmp, ocrTrace, greenTrace);
                Console.WriteLine(Json.Serialize(new Dictionary<string, object> { { "ok", true }, { "capture", rec } }));
                return 0;
            }
        }

        internal static AppConfig LoadConfig(string path) {
            string raw = File.ReadAllText(path, Encoding.UTF8);
            var root = Json.DeserializeObject(raw) as Dictionary<string, object>;
            var cfg = new AppConfig();
            if (root == null) return cfg;

            if (root.ContainsKey("gameLanguage")) {
                string gl = Convert.ToString(root["gameLanguage"]);
                if (!string.IsNullOrEmpty(gl)) cfg.GameLanguage = gl.Trim().ToLowerInvariant();
            }
            if (root.ContainsKey("updateRepo")) {
                string ur = Convert.ToString(root["updateRepo"]);
                if (!string.IsNullOrEmpty(ur)) cfg.UpdateRepo = ur.Trim();
            }

            if (root.ContainsKey("hotkeys")) {
                var hk = root["hotkeys"] as Dictionary<string, object>;
                if (hk != null) {
                    if (hk.ContainsKey("checkItemOcr")) cfg.Hotkeys.CheckItemOcr = Convert.ToString(hk["checkItemOcr"]);
                    if (hk.ContainsKey("checkItemClipboard")) cfg.Hotkeys.CheckItemClipboard = Convert.ToString(hk["checkItemClipboard"]);
                    if (hk.ContainsKey("smartPriceCheck")) cfg.Hotkeys.SmartPriceCheck = Convert.ToString(hk["smartPriceCheck"]);
                    if (hk.ContainsKey("openTradeInBrowser")) cfg.Hotkeys.OpenTradeInBrowser = Convert.ToString(hk["openTradeInBrowser"]);
                    if (hk.ContainsKey("toggleScanAndRefresh")) cfg.Hotkeys.ToggleScanAndRefresh = Convert.ToString(hk["toggleScanAndRefresh"]);
                    if (hk.ContainsKey("clearHighlights")) cfg.Hotkeys.ClearHighlights = Convert.ToString(hk["clearHighlights"]);
                    if (hk.ContainsKey("toggleStashGrid")) cfg.Hotkeys.ToggleStashGrid = Convert.ToString(hk["toggleStashGrid"]);
                    if (hk.ContainsKey("openSettings")) cfg.Hotkeys.OpenSettings = Convert.ToString(hk["openSettings"]);
                    if (hk.ContainsKey("exit")) cfg.Hotkeys.Exit = Convert.ToString(hk["exit"]);
                }
            }

            if (root.ContainsKey("overlay")) {
                var ov = root["overlay"] as Dictionary<string, object>;
                if (ov != null) {
                    if (ov.ContainsKey("excludeFromCapture")) cfg.Overlay.ExcludeFromCapture = Convert.ToBoolean(ov["excludeFromCapture"]);
                    if (ov.ContainsKey("hideDuringOcrCapture")) cfg.Overlay.HideDuringOcrCapture = Convert.ToBoolean(ov["hideDuringOcrCapture"]);
                    if (ov.ContainsKey("showInTaskbar")) cfg.Overlay.ShowInTaskbar = Convert.ToBoolean(ov["showInTaskbar"]);
                    if (ov.ContainsKey("autoDetectStashGrid")) cfg.Overlay.AutoDetectStashGrid = Convert.ToBoolean(ov["autoDetectStashGrid"]);
                    if (ov.ContainsKey("gfnOcrFallback")) cfg.Overlay.GfnOcrFallback = Convert.ToBoolean(ov["gfnOcrFallback"]);
                    if (ov.ContainsKey("gfnFallbackWaitMs")) cfg.Overlay.GfnFallbackWaitMs = Convert.ToInt32(ov["gfnFallbackWaitMs"]);
                    if (ov.ContainsKey("autoHoldAltOnF2")) cfg.Overlay.AutoHoldAltOnF2 = Convert.ToBoolean(ov["autoHoldAltOnF2"]);
                    if (ov.ContainsKey("gfnAltHoldMs")) cfg.Overlay.GfnAltHoldMs = Convert.ToInt32(ov["gfnAltHoldMs"]);
                    if (ov.ContainsKey("keepTopMost")) cfg.Overlay.KeepTopMost = Convert.ToBoolean(ov["keepTopMost"]);
                }
            }

            if (root.ContainsKey("logging")) {
                var lg = root["logging"] as Dictionary<string, object>;
                if (lg != null) {
                    if (lg.ContainsKey("enabled")) cfg.Logging.Enabled = Convert.ToBoolean(lg["enabled"]);
                    if (lg.ContainsKey("saveDebugCrops")) cfg.Logging.SaveDebugCrops = Convert.ToBoolean(lg["saveDebugCrops"]);
                    if (lg.ContainsKey("enableDebugBridge")) cfg.Logging.EnableDebugBridge = Convert.ToBoolean(lg["enableDebugBridge"]);
                }
            }

            if (root.ContainsKey("scan")) {
                var sc = root["scan"] as Dictionary<string, object>;
                if (sc != null) {
                    if (sc.ContainsKey("pollIntervalMs")) cfg.Scan.PollIntervalMs = Convert.ToInt32(sc["pollIntervalMs"]);
                    if (sc.ContainsKey("hoverDwellMs")) cfg.Scan.HoverDwellMs = Convert.ToInt32(sc["hoverDwellMs"]);
                    if (sc.ContainsKey("refreshSnapshotOnToggle")) cfg.Scan.RefreshSnapshotOnToggle = Convert.ToBoolean(sc["refreshSnapshotOnToggle"]);
                }
            }

            if (root.ContainsKey("pricing")) {
                var pr = root["pricing"] as Dictionary<string, object>;
                if (pr != null) {
                    if (pr.ContainsKey("minPriceChaos")) cfg.Pricing.MinPriceChaos = Convert.ToDouble(pr["minPriceChaos"]);
                    if (pr.ContainsKey("minPriceValue")) {
                        cfg.Pricing.MinPriceValue = Convert.ToDouble(pr["minPriceValue"]);
                    } else {
                        cfg.Pricing.MinPriceValue = cfg.Pricing.MinPriceChaos > 0 ? cfg.Pricing.MinPriceChaos : 1.0;
                    }
                    if (pr.ContainsKey("minPriceCurrency")) {
                        cfg.Pricing.MinPriceCurrency = PricingConfig.NormalizeCurrency(Convert.ToString(pr["minPriceCurrency"]));
                    } else {
                        cfg.Pricing.MinPriceCurrency = "chaos";
                    }
                    if (pr.ContainsKey("lookupUniquePricesLive")) cfg.Pricing.LookupUniquePricesLive = Convert.ToBoolean(pr["lookupUniquePricesLive"]);
                }
            }

            if (root.ContainsKey("crafting")) {
                var cr = root["crafting"] as Dictionary<string, object>;
                if (cr != null) {
                    if (cr.ContainsKey("enabled")) cfg.Crafting.Enabled = Convert.ToBoolean(cr["enabled"]);
                    if (cr.ContainsKey("minItemLevelEquip")) cfg.Crafting.MinItemLevelEquip = Convert.ToInt32(cr["minItemLevelEquip"]);
                    if (cr.ContainsKey("minRequiresLevelEquip")) cfg.Crafting.MinRequiresLevelEquip = Convert.ToInt32(cr["minRequiresLevelEquip"]);
                    if (cr.ContainsKey("minItemLevelJewelry")) cfg.Crafting.MinItemLevelJewelry = Convert.ToInt32(cr["minItemLevelJewelry"]);
                    if (cr.ContainsKey("minRequiresLevelJewelry")) cfg.Crafting.MinRequiresLevelJewelry = Convert.ToInt32(cr["minRequiresLevelJewelry"]);
                    if (cr.ContainsKey("highValueBases")) {
                        var arr = cr["highValueBases"] as object[];
                        if (arr != null) {
                            foreach (object b in arr) cfg.Crafting.HighValueBases.Add(Convert.ToString(b));
                        }
                    }
                }
            }

            if (root.ContainsKey("rareJunkFilter")) {
                var rj = root["rareJunkFilter"] as Dictionary<string, object>;
                if (rj != null && rj.ContainsKey("minUsefulModsForCheck")) {
                    cfg.RareJunk.MinUsefulModsForCheck = Convert.ToInt32(rj["minUsefulModsForCheck"]);
                }
            }

            if (root.ContainsKey("referenceResolution")) {
                var rr = root["referenceResolution"] as Dictionary<string, object>;
                if (rr != null) {
                    cfg.ReferenceResolution.Width = Convert.ToInt32(rr["width"]);
                    cfg.ReferenceResolution.Height = Convert.ToInt32(rr["height"]);
                }
            }

            if (root.ContainsKey("grids")) {
                var grids = root["grids"] as Dictionary<string, object>;
                if (grids != null) {
                    cfg.Inventory = ParseGrid("Inventory", grids.ContainsKey("inventory") ? grids["inventory"] as Dictionary<string, object> : null);
                    cfg.StashQuad = ParseGrid("StashQuad", grids.ContainsKey("stashQuad") ? grids["stashQuad"] as Dictionary<string, object> : null);
                    cfg.StashNormal = ParseGrid("StashNormal", grids.ContainsKey("stashNormal") ? grids["stashNormal"] as Dictionary<string, object> : null);
                }
            }

            if (root.ContainsKey("rules")) {
                var rArr = root["rules"] as object[];
                if (rArr != null) {
                    foreach (object rObj in rArr) {
                        var rd = rObj as Dictionary<string, object>;
                        if (rd == null) continue;
                        cfg.Rules.Add(new RuleConfig {
                            Name = rd.ContainsKey("name") ? Convert.ToString(rd["name"]) : "Rule",
                            TradeUrl = rd.ContainsKey("tradeUrl") ? Convert.ToString(rd["tradeUrl"]) : "",
                            MinMatchedForCheck = rd.ContainsKey("minMatchedForCheck") ? Convert.ToInt32(rd["minMatchedForCheck"]) : 2
                        });
                    }
                }
            }

            return cfg;
        }

        internal static void SaveUserSettings(string configPath, AppConfig cfg) {
            try {
                Dictionary<string, object> root = null;
                if (File.Exists(configPath)) {
                    root = Json.DeserializeObject(File.ReadAllText(configPath, Encoding.UTF8)) as Dictionary<string, object>;
                }
                if (root == null) root = new Dictionary<string, object>();

                root["gameLanguage"] = string.IsNullOrEmpty(cfg.GameLanguage) ? "en" : cfg.GameLanguage.ToLowerInvariant();
                if (!string.IsNullOrEmpty(cfg.UpdateRepo)) root["updateRepo"] = cfg.UpdateRepo.Trim();
                root["hotkeys"] = new Dictionary<string, object> {
                    { "checkItemOcr", cfg.Hotkeys.CheckItemOcr ?? "F2" },
                    { "checkItemClipboard", cfg.Hotkeys.CheckItemClipboard ?? "Alt+D" },
                    { "smartPriceCheck", cfg.Hotkeys.SmartPriceCheck ?? "Alt+W" },
                    { "openTradeInBrowser", cfg.Hotkeys.OpenTradeInBrowser ?? "Alt+E" },
                    { "toggleScanAndRefresh", cfg.Hotkeys.ToggleScanAndRefresh ?? "Alt+Q" },
                    { "clearHighlights", cfg.Hotkeys.ClearHighlights ?? "Alt+C" },
                    { "toggleStashGrid", cfg.Hotkeys.ToggleStashGrid ?? "Alt+T" },
                    { "openSettings", cfg.Hotkeys.OpenSettings ?? "Alt+S" },
                    { "exit", cfg.Hotkeys.Exit ?? "Alt+X" }
                };

                var ov = root.ContainsKey("overlay") ? root["overlay"] as Dictionary<string, object> : null;
                if (ov == null) { ov = new Dictionary<string, object>(); root["overlay"] = ov; }
                ov["gfnOcrFallback"] = cfg.Overlay.GfnOcrFallback;

                var pr = root.ContainsKey("pricing") ? root["pricing"] as Dictionary<string, object> : null;
                if (pr == null) { pr = new Dictionary<string, object>(); root["pricing"] = pr; }
                pr["minPriceValue"] = Math.Round(cfg.Pricing.MinPriceValue > 0 ? cfg.Pricing.MinPriceValue : 1.0, 2);
                pr["minPriceCurrency"] = PricingConfig.NormalizeCurrency(cfg.Pricing.MinPriceCurrency);
                pr["minPriceChaos"] = Math.Round(cfg.Pricing.MinPriceChaos, 2);

                string rawJson = Json.Serialize(root);
                File.WriteAllText(configPath, PrettyFormatJson(rawJson) + Environment.NewLine, new UTF8Encoding(false));
                Logger.Info("Saved user settings to " + configPath);
            } catch (Exception ex) {
                Logger.Error("Failed to save config.json: " + ex.Message);
            }
        }

        private static string PrettyFormatJson(string json) {
            var sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = 0; i < json.Length; i++) {
                char c = json[i];
                if (inString) {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') {
                    inString = true;
                    sb.Append(c);
                } else if (c == '{' || c == '[') {
                    sb.Append(c);
                    if (i + 1 < json.Length && ((c == '{' && json[i + 1] == '}') || (c == '[' && json[i + 1] == ']'))) {
                        sb.Append(json[++i]);
                    } else {
                        indent++;
                        sb.Append('\n').Append(' ', indent * 2);
                    }
                } else if (c == '}' || c == ']') {
                    indent = Math.Max(0, indent - 1);
                    sb.Append('\n').Append(' ', indent * 2).Append(c);
                } else if (c == ',') {
                    sb.Append(",\n").Append(' ', indent * 2);
                } else if (c == ':') {
                    sb.Append(": ");
                } else if (!char.IsWhiteSpace(c)) {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static GridConfig ParseGrid(string name, Dictionary<string, object> d) {
            if (d == null) return null;
            return new GridConfig {
                Name = name,
                Enabled = d.ContainsKey("enabled") && Convert.ToBoolean(d["enabled"]),
                X = Convert.ToInt32(d["x"]),
                Y = Convert.ToInt32(d["y"]),
                Width = Convert.ToInt32(d["width"]),
                Height = Convert.ToInt32(d["height"]),
                Cols = Convert.ToInt32(d["cols"]),
                Rows = Convert.ToInt32(d["rows"])
            };
        }
    }
}
