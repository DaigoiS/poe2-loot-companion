using System;
using System.Collections.Generic;
using System.Drawing;

namespace Poe2LootCompanion {
    public class AppConfig {
        public string GameLanguage { get; set; }
        public string UpdateRepo { get; set; }
        public HotkeyConfig Hotkeys { get; set; }
        public OverlayConfig Overlay { get; set; }
        public LoggingConfig Logging { get; set; }
        public ScanConfig Scan { get; set; }
        public PricingConfig Pricing { get; set; }
        public CraftingConfig Crafting { get; set; }
        public RareJunkConfig RareJunk { get; set; }
        public ResolutionConfig ReferenceResolution { get; set; }
        public GridConfig Inventory { get; set; }
        public GridConfig StashQuad { get; set; }
        public GridConfig StashNormal { get; set; }
        public List<RuleConfig> Rules { get; set; }

        public AppConfig() {
            GameLanguage = "en";
            Hotkeys = new HotkeyConfig();
            Overlay = new OverlayConfig();
            Logging = new LoggingConfig();
            Scan = new ScanConfig();
            Pricing = new PricingConfig { MinPriceChaos = 1.0, MinPriceValue = 1.0, MinPriceCurrency = "chaos", LookupUniquePricesLive = true };
            Crafting = new CraftingConfig();
            RareJunk = new RareJunkConfig { MinUsefulModsForCheck = 3 };
            ReferenceResolution = new ResolutionConfig { Width = 1920, Height = 1080 };
            Rules = new List<RuleConfig>();
        }
    }

    public class OverlayConfig {
        public bool ExcludeFromCapture { get; set; }
        public bool HideDuringOcrCapture { get; set; }
        public bool ShowInTaskbar { get; set; }
        public bool AutoDetectStashGrid { get; set; }
        public bool GfnOcrFallback { get; set; }
        public int GfnFallbackWaitMs { get; set; }
        public bool AutoHoldAltOnF2 { get; set; }
        public int GfnAltHoldMs { get; set; }
        public bool KeepTopMost { get; set; }

        public OverlayConfig() {
            ExcludeFromCapture = false;
            HideDuringOcrCapture = true;
            ShowInTaskbar = false;
            AutoDetectStashGrid = true;
            GfnOcrFallback = true;
            GfnFallbackWaitMs = 180;
            AutoHoldAltOnF2 = true;
            GfnAltHoldMs = 140;
            KeepTopMost = true;
        }
    }

    public class LoggingConfig {
        public bool Enabled { get; set; }
        public bool SaveDebugCrops { get; set; }
        public bool EnableDebugBridge { get; set; }

        public LoggingConfig() {
            Enabled = true;
            SaveDebugCrops = false;
            EnableDebugBridge = false;
        }
    }

    public class HotkeyConfig {
        public string CheckItemOcr { get; set; }
        public string CheckItemClipboard { get; set; }
        public string SmartPriceCheck { get; set; }
        public string OpenTradeInBrowser { get; set; }
        public string ToggleScanAndRefresh { get; set; }
        public string ClearHighlights { get; set; }
        public string ToggleStashGrid { get; set; }
        public string OpenSettings { get; set; }
        public string Exit { get; set; }

        public HotkeyConfig() {
            CheckItemOcr = "F2";
            CheckItemClipboard = "Alt+D";
            SmartPriceCheck = "Alt+W";
            OpenTradeInBrowser = "Alt+E";
            ToggleScanAndRefresh = "Alt+Q";
            ClearHighlights = "Alt+C";
            ToggleStashGrid = "Alt+T";
            OpenSettings = "Alt+S";
            Exit = "Alt+X";
        }
    }

    public class HotkeyBinding {
        public int VkCode { get; set; }
        public bool Alt { get; set; }
        public bool Ctrl { get; set; }
        public bool Shift { get; set; }
        public string Display { get; set; }
        public bool IsValid { get { return VkCode > 0; } }

        public uint Win32Modifiers {
            get {
                uint m = 0x4000; // MOD_NOREPEAT
                if (Alt) m |= 0x0001;
                if (Ctrl) m |= 0x0002;
                if (Shift) m |= 0x0004;
                return m;
            }
        }

        public bool Matches(int vk, bool alt, bool ctrl, bool shift) {
            return IsValid && VkCode == vk && Alt == alt && Ctrl == ctrl && Shift == shift;
        }

        public static HotkeyBinding Parse(string spec, string fallbackSpec) {
            var b = TryParse(spec);
            if (b != null && b.IsValid) return b;
            return TryParse(fallbackSpec) ?? new HotkeyBinding { Display = fallbackSpec ?? "" };
        }

        public static HotkeyBinding TryParse(string spec) {
            if (string.IsNullOrEmpty(spec)) return null;
            string[] parts = spec.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            bool alt = false, ctrl = false, shift = false;
            string keyToken = null;
            foreach (string raw in parts) {
                string p = raw.Trim();
                if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) alt = true;
                else if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) ctrl = true;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
                else keyToken = p;
            }
            if (string.IsNullOrEmpty(keyToken)) return null;
            int vk = ParseKeyToken(keyToken);
            if (vk <= 0) return null;
            return new HotkeyBinding {
                VkCode = vk,
                Alt = alt,
                Ctrl = ctrl,
                Shift = shift,
                Display = FormatDisplay(vk, alt, ctrl, shift)
            };
        }

        public static int ParseKeyToken(string token) {
            if (string.IsNullOrEmpty(token)) return 0;
            string up = token.Trim().ToUpperInvariant();
            if (up.Length == 1 && up[0] >= 'A' && up[0] <= 'Z') return (int)up[0];
            if (up.Length == 1 && up[0] >= '0' && up[0] <= '9') return (int)up[0];
            if (up.StartsWith("F") && up.Length >= 2 && up.Length <= 3) {
                int fn;
                if (int.TryParse(up.Substring(1), out fn) && fn >= 1 && fn <= 12) return 0x70 + (fn - 1);
            }
            if (up == "TAB") return 0x09;
            if (up == "SPACE") return 0x20;
            if (up == "INSERT" || up == "INS") return 0x2D;
            if (up == "DELETE" || up == "DEL") return 0x2E;
            if (up == "HOME") return 0x24;
            if (up == "END") return 0x23;
            if (up == "PAGEUP" || up == "PGUP") return 0x21;
            if (up == "PAGEDOWN" || up == "PGDN") return 0x22;
            if (up == "OEM3" || up == "~" || up == "`") return 0xC0;
            return 0;
        }

        public static string FormatKeyName(int vk) {
            if (vk >= 'A' && vk <= 'Z') return ((char)vk).ToString();
            if (vk >= '0' && vk <= '9') return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x70 + 1);
            if (vk == 0x09) return "Tab";
            if (vk == 0x20) return "Space";
            if (vk == 0x2D) return "Insert";
            if (vk == 0x2E) return "Delete";
            if (vk == 0x24) return "Home";
            if (vk == 0x23) return "End";
            if (vk == 0x21) return "PgUp";
            if (vk == 0x22) return "PgDn";
            if (vk == 0xC0) return "~";
            return "";
        }

        public static string FormatDisplay(int vk, bool alt, bool ctrl, bool shift) {
            string kn = FormatKeyName(vk);
            if (string.IsNullOrEmpty(kn)) return "";
            var parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            parts.Add(kn);
            return string.Join("+", parts.ToArray());
        }
    }

    public class ScanConfig {
        public int PollIntervalMs { get; set; }
        public int HoverDwellMs { get; set; }
        public bool RefreshSnapshotOnToggle { get; set; }
    }

    public class PricingConfig {
        public double MinPriceChaos { get; set; }
        public double MinPriceValue { get; set; }
        public string MinPriceCurrency { get; set; }
        public bool LookupUniquePricesLive { get; set; }

        public PricingConfig() {
            MinPriceChaos = 1.0;
            MinPriceValue = 1.0;
            MinPriceCurrency = "chaos";
            LookupUniquePricesLive = true;
        }

        public static string NormalizeCurrency(string raw) {
            if (string.IsNullOrEmpty(raw)) return "chaos";
            string c = raw.Trim().ToLowerInvariant();
            if (c.StartsWith("ex")) return "exalted";
            if (c.StartsWith("div")) return "divine";
            return "chaos";
        }

        public double GetEffectiveMinChaos(LeagueCurrencyRates rates) {
            string curr = NormalizeCurrency(MinPriceCurrency);
            double val = MinPriceValue > 0 ? MinPriceValue : (MinPriceChaos > 0 ? MinPriceChaos : 1.0);
            var r = rates ?? new LeagueCurrencyRates();
            return r.ToChaos(val, curr);
        }

        public string FormatThresholdShort() {
            string curr = NormalizeCurrency(MinPriceCurrency);
            double val = MinPriceValue > 0 ? MinPriceValue : (MinPriceChaos > 0 ? MinPriceChaos : 1.0);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (curr == "divine") return string.Format(inv, "{0:0.##} div", val);
            if (curr == "exalted") return string.Format(inv, "{0:0.##}ex", val);
            return string.Format(inv, "{0:0.##}c", val);
        }
    }

    public class CraftingConfig {
        public bool Enabled { get; set; }
        public int MinItemLevelEquip { get; set; }
        public int MinRequiresLevelEquip { get; set; }
        public int MinItemLevelJewelry { get; set; }
        public int MinRequiresLevelJewelry { get; set; }
        public List<string> HighValueBases { get; set; }

        public CraftingConfig() {
            Enabled = true;
            MinItemLevelEquip = 78;
            MinRequiresLevelEquip = 62;
            MinItemLevelJewelry = 75;
            MinRequiresLevelJewelry = 45;
            HighValueBases = new List<string>();
        }
    }

    public class RareJunkConfig {
        public int MinUsefulModsForCheck { get; set; }
    }

    public class ResolutionConfig {
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public class GridConfig {
        public string Name { get; set; }
        public bool Enabled { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int Cols { get; set; }
        public int Rows { get; set; }

        public Rectangle GetScaledBounds(int screenW, int screenH, int refW, int refH) {
            double sx = (double)screenW / refW;
            double sy = (double)screenH / refH;
            return new Rectangle(
                (int)Math.Round(X * sx),
                (int)Math.Round(Y * sy),
                (int)Math.Round(Width * sx),
                (int)Math.Round(Height * sy)
            );
        }

        public Rectangle GetMultiCellRect(int startCol, int startRow, int spanW, int spanH, int screenW, int screenH, int refW, int refH) {
            Rectangle b = GetScaledBounds(screenW, screenH, refW, refH);
            double cw = (double)b.Width / Cols;
            double ch = (double)b.Height / Rows;
            int c0 = Math.Max(0, Math.Min(Cols - 1, startCol));
            int r0 = Math.Max(0, Math.Min(Rows - 1, startRow));
            int c1 = Math.Min(Cols, c0 + Math.Max(1, spanW));
            int r1 = Math.Min(Rows, r0 + Math.Max(1, spanH));
            return new Rectangle(
                b.X + (int)Math.Round(c0 * cw),
                b.Y + (int)Math.Round(r0 * ch),
                (int)Math.Round((c1 - c0) * cw),
                (int)Math.Round((r1 - r0) * ch)
            );
        }

        public bool TryGetCell(Point pt, int screenW, int screenH, int refW, int refH, out int col, out int row, out Rectangle cellRect) {
            Rectangle b = GetScaledBounds(screenW, screenH, refW, refH);
            if (!b.Contains(pt)) {
                col = -1;
                row = -1;
                cellRect = Rectangle.Empty;
                return false;
            }
            double cw = (double)b.Width / Cols;
            double ch = (double)b.Height / Rows;
            col = Math.Min(Cols - 1, Math.Max(0, (int)((pt.X - b.X) / cw)));
            row = Math.Min(Rows - 1, Math.Max(0, (int)((pt.Y - b.Y) / ch)));
            cellRect = new Rectangle(
                b.X + (int)Math.Round(col * cw),
                b.Y + (int)Math.Round(row * ch),
                (int)Math.Round(cw),
                (int)Math.Round(ch)
            );
            return true;
        }
    }

    public class RuleConfig {
        public string Name { get; set; }
        public string TradeUrl { get; set; }
        public int MinMatchedForCheck { get; set; }
    }

    public class StatFilterSpec {
        public string Id { get; set; }
        public string TemplateText { get; set; }
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }
        public bool Disabled { get; set; }
    }

    public class LeagueCurrencyRates {
        public string League { get; set; }
        public double ChaosPerDivine { get; set; }
        public double ChaosPerExalted { get; set; }
        public double ExaltedPerChaos { get; set; }
        public DateTime FetchedAt { get; set; }

        public LeagueCurrencyRates() {
            ChaosPerDivine = 30.0;
            ExaltedPerChaos = 15.0;
            ChaosPerExalted = 1.0 / 15.0;
        }

        public double ToChaos(double amount, string currency) {
            if (string.IsNullOrEmpty(currency)) return 0.0;
            string c = currency.ToLowerInvariant();
            if (c == "chaos") return amount;
            if (c == "divine" || c == "div") return amount * ChaosPerDivine;
            if (c == "exalted" || c == "ex") return amount * ChaosPerExalted;
            if (c == "mirror") return amount * ChaosPerDivine * 500.0;
            if (c == "annul") return amount * Math.Max(1.0, ChaosPerExalted * 4.0);
            return amount * 0.2;
        }

        public string ToShortSummary() {
            return string.Format("1 div={0:0.#}c | 1c={1:0.#}ex", ChaosPerDivine, ExaltedPerChaos);
        }
    }

    public class DecodedTradeRule {
        public string Name { get; set; }
        public string League { get; set; }
        public string CategoryOption { get; set; }
        public string RawQueryJson { get; set; }
        public int MinMatchedForCheck { get; set; }
        public List<StatFilterSpec> Filters { get; set; }
        public PriceSnapshot Snapshot { get; set; }

        public DecodedTradeRule() {
            Filters = new List<StatFilterSpec>();
        }
    }

    public class PriceListing {
        public string ItemName { get; set; }
        public string TypeLine { get; set; }
        public double Amount { get; set; }
        public string Currency { get; set; }
        public double ChaosValue { get; set; }
    }

    public class PriceSnapshot {
        public DateTime FetchedAt { get; set; }
        public int TotalListings { get; set; }
        public double FloorPrice { get; set; }
        public double MedianPrice { get; set; }
        public double FloorPriceChaos { get; set; }
        public double MedianPriceChaos { get; set; }
        public string FloorCurrency { get; set; }
        public string Currency { get; set; }
        public bool IsRollMatched { get; set; }
        public bool IsAboveMarketRoll { get; set; }
        public int MatchedFilterCount { get; set; }
        public double BaseFloorChaos { get; set; }
        public string BaseFloorText { get; set; }
        public string QueryId { get; set; }
        public string TradeUrl { get; set; }
        public List<string> AppliedFilters { get; set; }
        public int IgnoredModCount { get; set; }
        public int RelaxationStep { get; set; }
        public double ToleranceUsed { get; set; }
        public bool IsBaseCraftSearch { get; set; }
        public int CooldownSec { get; set; }
        public List<PriceListing> Samples { get; set; }
        public string Error { get; set; }

        public PriceSnapshot() {
            Samples = new List<PriceListing>();
        }

        public string ToShortSummary() {
            if (!string.IsNullOrEmpty(Error)) {
                return "Snapshot ERR: " + Error;
            }
            if (TotalListings == 0 || Samples.Count == 0) {
                return "0 lots (" + FetchedAt.ToString("HH:mm:ss") + ")";
            }
            string fCurr = !string.IsNullOrEmpty(FloorCurrency) ? FloorCurrency : Currency;
            return string.Format("{0} lots | min {1:0.##} {2} (~{3:0.#}c) | med {4:0.##} {5} ({6})",
                TotalListings, FloorPrice, fCurr, FloorPriceChaos, MedianPrice, Currency, FetchedAt.ToString("HH:mm:ss"));
        }
    }

    public enum ItemRarity {
        Unknown,
        Normal,
        Magic,
        Rare,
        Unique
    }

    public enum EvalVerdict {
        None,
        Junk,
        Craft,
        Check,
        SellNow
    }

    public enum OcrLineColorClass {
        Unknown,
        NeutralBase,     // #CFCEC5 gray/white base properties above Requires
        ExplicitBlue,    // #8078CE standard explicit / implicit / unique / augmented
        IceBlueCrafted,  // #B3CAD6..#B7CAD4 Runes/Delirium Enchants (below Requires) OR Crafted Explicit (Essence/Verisium/Liquid Emotion inside Prefix/Suffix)
        FracturedGold,   // #A29162..#A7A29B Fractured (Fracturing Orb OR CoW Forgemarked/Bloodforged)
        LightningYellow, // #D7C635 elemental lightning base damage
        CorruptedRed,    // #B4515C Corrupted / unmet requirements
        FlavorOrange     // #A65A23 Unique flavor lore text
    }

    public enum OcrBadgeColorClass {
        None,
        NeutralGray,     // Standard T1..T9 / I / U
        GreenDesecrated, // Abyss Desecrated T1..T9 (#86AB50 on green bar)
        RedCoW           // Conquerors of Wraeclast Forgemarked / Bloodforged (dark red bar)
    }

    public class OcrLineInfo {
        public string Text { get; set; }
        public OcrLineColorClass TextColor { get; set; }
        public OcrBadgeColorClass BadgeColor { get; set; }
        public int CenterY { get; set; }
    }

    public class OcrStageTimings {
        public double CaptureMs { get; set; }
        public double GridDetectMs { get; set; }
        public double TooltipBoxMs { get; set; }
        public double PreCropMs { get; set; }
        public double UpscaleMs { get; set; }
        public double WinRtOcrMs { get; set; }
        public double ColorTagMs { get; set; }
        public double ParseMs { get; set; }
        public double EvalMs { get; set; }
        public double TotalMs { get; set; }

        public string ToLogSummary() {
            return string.Format("total={0:0.0}ms (cap={1:0.0} grid={2:0.0} box={3:0.0} pre={4:0.0} up={5:0.0} ocr={6:0.0} tag={7:0.0} parse={8:0.0} eval={9:0.0})",
                TotalMs, CaptureMs, GridDetectMs, TooltipBoxMs, PreCropMs, UpscaleMs, WinRtOcrMs, ColorTagMs, ParseMs, EvalMs);
        }
    }

    public class ParsedItem {
        public bool IsRussian { get; set; }
        public string Title { get; set; }
        public string BaseType { get; set; }
        public string Category { get; set; }
        public ItemRarity Rarity { get; set; }
        public int? ItemLevel { get; set; }
        public int? RequiresLevel { get; set; }
        public int Quality { get; set; }
        public int Armour { get; set; }
        public int Evasion { get; set; }
        public int EnergyShield { get; set; }
        public int RunicWard { get; set; }
        public int ArmourQ20 { get; set; }
        public int EvasionQ20 { get; set; }
        public int EnergyShieldQ20 { get; set; }
        public int SocketCount { get; set; }
        public double PhysicalDps { get; set; }
        public double PhysicalDpsQ20 { get; set; }
        public double TotalDps { get; set; }
        public double TotalDpsQ20 { get; set; }
        public double AvgRollPercentile { get; set; }
        public int RollPercentileSamples { get; set; }
        public int ImplicitCount { get; set; }
        public int PrefixCount { get; set; }
        public int SuffixCount { get; set; }
        public int GameTier1Count { get; set; }
        public int GameTier2Count { get; set; }
        public int GameTier3Count { get; set; }
        public bool IsCorrupted { get; set; }
        public bool IsMirrored { get; set; }
        public bool HasDesecratedMod { get; set; }
        public bool HasCraftedMod { get; set; }
        public bool HasFracturedMod { get; set; }
        public bool HasForgemarkedMod { get; set; }
        public bool HasUniqueMarker { get; set; }
        public bool HasItemBodyIndicators { get; set; }
        public int WaystoneTier { get; set; }
        public int MonsterLevel { get; set; }
        public int MapItemRarity { get; set; }
        public int MapPackSize { get; set; }
        public int MapMonsterRarity { get; set; }
        public int MapMonsterEffectiveness { get; set; }
        public int MapWaystoneDropChance { get; set; }
        public int? MapRevives { get; set; }
        public int MapDeliriumPct { get; set; }
        public int? TabletUsesRemaining { get; set; }
        public int SlotWidth { get; set; }
        public int SlotHeight { get; set; }
        public List<string> RawLines { get; set; }
        public List<string> ModLines { get; set; }
        public List<string> RuneLines { get; set; }
        public List<string> EnchantLines { get; set; }

        public ParsedItem() {
            SlotWidth = 1;
            SlotHeight = 1;
            RawLines = new List<string>();
            ModLines = new List<string>();
            RuneLines = new List<string>();
            EnchantLines = new List<string>();
        }
    }

    public class CellEvalResult {
        public string GridName { get; set; }
        public int Col { get; set; }
        public int Row { get; set; }
        public int SpanCols { get; set; }
        public int SpanRows { get; set; }
        public Rectangle CellRect { get; set; }
        public EvalVerdict Verdict { get; set; }
        public string MatchedRuleName { get; set; }
        public int MatchedFilterCount { get; set; }
        public int TotalFilterCount { get; set; }
        public int UsefulModCount { get; set; }
        public MatrixAssessment Matrix { get; set; }
        public BuildFitAssessment BuildFit { get; set; }
        public PriceSnapshot LivePriceCheck { get; set; }
        public List<string> MatchedDetails { get; set; }
        public string PriceHint { get; set; }
        public string PriceBig { get; set; }
        public string PriceSub { get; set; }
        public string ShortSlotTag { get; set; }
        public string FriendlyTip { get; set; }
        public string JunkReview { get; set; }
        public string Reason { get; set; }
        public OcrStageTimings Timings { get; set; }
        public ParsedItem Item { get; set; }
        public DateTime EvaluatedAt { get; set; }

        public CellEvalResult() {
            SpanCols = 1;
            SpanRows = 1;
            MatchedDetails = new List<string>();
        }

        public string Key {
            get { return GridName + ":" + Col + "," + Row; }
        }
    }
}
