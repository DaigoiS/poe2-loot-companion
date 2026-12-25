using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2LootCompanion {
    public static class ItemParser {
        private static readonly string[] KnownCategories = new string[] {
            "BODY ARMOUR", "ONE HAND MACE", "TWO HAND MACE", "ONE HAND SWORD", "TWO HAND SWORD",
            "ONE HAND AXE", "TWO HAND AXE", "QUARTERSTAFF",
            "RING", "AMULET", "BELT", "HELMET", "GLOVES", "BOOTS",
            "SHIELD", "BUCKLER", "FOCUS", "QUIVER", "TALISMAN",
            "WAND", "STAFF", "WARSTAFF", "BOW", "CROSSBOW",
            "MACE", "SCEPTRE", "SPEAR", "FLAIL", "SWORD", "AXE", "DAGGER", "CLAW",
            "JEWEL", "CHARM", "WAYSTONE", "TABLET", "FLASK", "CURRENCY"
        };

        private static readonly HashSet<string> EquipCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "HELMET", "BODY ARMOUR", "GLOVES", "BOOTS", "SHIELD", "BUCKLER", "FOCUS", "QUIVER", "TALISMAN",
            "WAND", "STAFF", "WARSTAFF", "QUARTERSTAFF", "BOW", "CROSSBOW",
            "MACE", "ONE HAND MACE", "TWO HAND MACE", "ONE HAND SWORD", "TWO HAND SWORD",
            "ONE HAND AXE", "TWO HAND AXE", "SCEPTRE", "SPEAR", "FLAIL", "SWORD", "AXE", "DAGGER", "CLAW"
        };

        private static readonly HashSet<string> JewelryCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "RING", "AMULET", "BELT", "JEWEL"
        };

        private static readonly Regex RxItemLevel = new Regex(@"(?:ITEM|lTEM|1TEM)\s*(?:LEVE[LI]?|IEVEL)\s*[:\-]?\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxReqLevel = new Regex(@"REQUIRES\s*[:\-]?\s*LEVEL\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxQuality = new Regex(@"QUALITY\s*[:\-]?\s*\+?(\d+)%", RegexOptions.IgnoreCase);
        private static readonly Regex RxArmour = new Regex(@"ARMOUR\s*[:\-]?\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxEvasion = new Regex(@"EVASION\s*RATING\s*[:\-]?\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxEnergyShield = new Regex(@"ENERGY\s*SHIELD\s*[:\-]?\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxRunicWard = new Regex(@"RUNIC\s*WARD\s*[:\-]?\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxDmgRange = new Regex(@"(?:PHYSICAL|FIRE|COLD|LIGHTNING|CHAOS)\s+DAMAGE\s*[:\-]?\s*(\d+)\s*[\-–]\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxEleDmgLine = new Regex(@"^ELEMENTAL\s+DAMAGE\s*[:\-]?\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxInlineRange = new Regex(@"(\d+)\s*[\-–]\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxBareRange = new Regex(@"^(\d+)\s*[\-–]\s*(\d+)$", RegexOptions.Compiled);
        private static readonly Regex RxBarePercent = new Regex(@"^\+?(\d+)%$", RegexOptions.Compiled);
        private static readonly Regex RxBareInt = new Regex(@"^(\d{2,5})$", RegexOptions.Compiled);
        private static readonly Regex RxBareDecimal = new Regex(@"^(\d+\.\d{1,2})$", RegexOptions.Compiled);
        private static readonly Regex RxAps = new Regex(@"ATTACKS\s+PER\s+SECOND\s*[:\-]?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        private static readonly Regex RxRollRange = new Regex(@"(\d+(?:\.\d+)?)\(\s*(-?\d+(?:\.\d+)?)\s*-\s*(-?\d+(?:\.\d+)?)\s*\)", RegexOptions.Compiled);
        private static readonly Regex RxTrailingTier = new Regex(@"\s+T([1-9])$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxTrailingBadgeNoise = new Regex(@"\s+(?:COW|C0W|UNSCALABLE\s+VALUE)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxUnscalableDash = new Regex(@"\s*[—–\-]+\s*UNSCALABLE\s+VALUE\b.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxStandaloneTier = new Regex(@"^T([1-9])$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxOcrPercent96 = new Regex(@"([+-]?\d{1,3})96(?=\s+(?:INCREASED|REDUCED|MORE|LESS|TO\s+(?:ALL|FIRE|COLD|LIGHTNING|CHAOS)|OF\s+|CHANCE|ADDITIONAL|ELEMENTAL))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxLatencyNoise = new Regex(@"^(?:LATENCY|\d+\s*MS)$", RegexOptions.IgnoreCase);
        private static readonly Regex RxModLike = new Regex(@"([+-]?\d+(?:\.\d+)?%?\s+(?:TO|INCREASED|REDUCED|MORE|LESS|OF|ADDITIONAL)|ADDS\s+\d+\s+TO\s+\d+|\+\d+\s+CHARM\s+SLOTS|GRANTS\s+|HAS\s+\d+\s+CHARM\s+SLOTS|ALLOCATES\s+)", RegexOptions.IgnoreCase);
        private static readonly Regex RxUniqueSignature = new Regex(@"(?:CAN BE MODIFIED WHILE CORRUPTED|CHAOS RESISTANCE IS ZERO|CHARMS CANNOT BE USED|GRANTS WILDWOOD|100% OF .+ CONVERTED TO|CAN BE SHATTERED AS THOUGH FROZEN|ENEMIES CHILLED BY YOUR HITS CAN BE SHATTERED)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxWaystoneTierOcr = new Regex(@"WAYSTONE\s*\(?\s*T?IER\s*(\d[\s\d]{0,2})\)?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMonsterLevelOcr = new Regex(@"MONSTER\s+LEVEL\s*[:\-]?\s*(\d{2})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapRevivesOcr = new Regex(@"REVIVES\s+AVAILABLE\s*[:\-]?\s*([0-9O])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapIirOcr = new Regex(@"ITEM\s+RARITY\s*[:\-]?\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapPackOcr = new Regex(@"PACK\s+SIZE\s*[:\-]?\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapMonRarOcr = new Regex(@"MONSTER\s+RARITY\s*[:\-]?\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapMonEffOcr = new Regex(@"MONSTER\s+EFFECTIVENESS\s*[:\-]?\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapWaystoneDropOcr = new Regex(@"WAYSTONE\s+DROP\s+CHANCE\s*[:\-]?\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapDeliriumOcr = new Regex(@"(\d+)%\s+DELIRIOUS", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxTabletUsesOcr = new Regex(@"(\d{1,2})\s+USES?\s+REMAINING", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxDeadlyMapMod = new Regex(@"(?:PENETRATES\s+\d+%\s+ELEMENTAL|-\d+%\s+MAXIMUM\s+PLAYER\s+RESISTANCES|TEMPORAL\s+CHAINS|PLAYERS\s+HAVE\s+\d+%\s+LESS\s+RECOVERY\s+RATE|LESS\s+COOLDOWN\s+RECOVERY|NO\s+LIFE\s+OR\s+MANA\s+REGEN|пробивает\s+\d+%\s+сопротивления|Путы\s+времени)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string InferTabletBaseType(string text) {
            if (string.IsNullOrEmpty(text)) return null;
            string up = text.ToUpperInvariant().Replace('Ё', 'Е');
            if (up.Contains("IRRADIATED") || up.Contains("ЗАРАЖЕН") || up.Contains("ОБЛУЧ")) return "Irradiated Tablet";
            if (up.Contains("BREACH") || up.Contains("РАЗЛОМ")) return "Breach Tablet";
            if (up.Contains("DELIRIUM") || up.Contains("ДЕЛИРИУМ")) return "Delirium Tablet";
            if (up.Contains("EXPEDITION") || up.Contains("KALGUURAN") || up.Contains("ЭКСПЕДИЦ")) return "Expedition Tablet";
            if (up.Contains("RITUAL") || up.Contains("РИТУАЛ")) return "Ritual Tablet";
            if (up.Contains("ABYSS") || up.Contains("БЕЗДН")) return "Abyss Tablet";
            if (up.Contains("OVERSEER") || up.Contains("EMPOWERS THE MAP BOSS") || up.Contains("НАДЗИРАТ") || up.Contains("УСИЛИВАЕТ БОССА КАРТЫ")) return "Overseer Tablet";
            if (up.Contains("TEMPLE") || up.Contains("VAAL BEACON") || up.Contains("ХРАМ") || up.Contains("МАЯКИ ВААЛ")) return "Temple Tablet";
            return null;
        }

        public static void GetCategorySlotSize(string category, out int w, out int h) {
            w = 1; h = 1;
            if (string.IsNullOrEmpty(category)) return;
            switch (category.ToUpperInvariant()) {
                case "BELT": w = 2; h = 1; break;
                case "FLASK": w = 1; h = 2; break;
                case "WAND":
                case "DAGGER":
                case "CLAW": w = 1; h = 3; break;
                case "SPEAR": w = 1; h = 4; break;
                case "HELMET":
                case "GLOVES":
                case "BOOTS":
                case "TALISMAN":
                case "FOCUS":
                case "BUCKLER": w = 2; h = 2; break;
                case "BODY ARMOUR":
                case "SHIELD":
                case "QUIVER":
                case "SCEPTRE":
                case "ONE HAND MACE":
                case "ONE HAND SWORD":
                case "ONE HAND AXE":
                case "MACE":
                case "SWORD":
                case "AXE":
                case "FLAIL": w = 2; h = 3; break;
                case "BOW":
                case "CROSSBOW":
                case "STAFF":
                case "WARSTAFF":
                case "QUARTERSTAFF":
                case "TWO HAND MACE":
                case "TWO HAND SWORD":
                case "TWO HAND AXE": w = 2; h = 4; break;
                default: w = 1; h = 1; break;
            }
        }

        private static int TryReadSameRowInt(List<string> lines, List<OcrLineInfo> infos, int idx, int minIdx) {
            int cy = infos[idx].CenterY;
            bool synthetic = (infos[idx].TextColor == OcrLineColorClass.Unknown);
            if (idx + 1 < lines.Count && (synthetic || Math.Abs(infos[idx + 1].CenterY - cy) <= 10)) {
                var m = RxBareInt.Match(lines[idx + 1].Trim());
                int v;
                if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            if (!synthetic && idx - 1 >= minIdx && Math.Abs(infos[idx - 1].CenterY - cy) <= 10) {
                var m = RxBareInt.Match(lines[idx - 1].Trim());
                int v;
                if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            return -1;
        }

        private static int TryReadSameRowPercent(List<string> lines, List<OcrLineInfo> infos, int idx, int minIdx) {
            int cy = infos[idx].CenterY;
            bool synthetic = (infos[idx].TextColor == OcrLineColorClass.Unknown);
            if (idx + 1 < lines.Count && (synthetic || Math.Abs(infos[idx + 1].CenterY - cy) <= 10)) {
                var m = RxBarePercent.Match(lines[idx + 1].Trim());
                int v;
                if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            if (!synthetic && idx - 1 >= minIdx && Math.Abs(infos[idx - 1].CenterY - cy) <= 10) {
                var m = RxBarePercent.Match(lines[idx - 1].Trim());
                int v;
                if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            return 0;
        }

        private static int TryReadAdjacentInt(List<string> lines, int idx, int minIdx) {
            if (idx + 1 < lines.Count) {
                var m = RxBareInt.Match(lines[idx + 1].Trim());
                int v;
                if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            if (idx - 1 >= minIdx) {
                var m = RxBareInt.Match(lines[idx - 1].Trim());
                int v;
                if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            return 0;
        }

        private static double TryReadAdjacentDecimal(List<string> lines, int idx, int minIdx) {
            if (idx + 1 < lines.Count) {
                var m = RxBareDecimal.Match(lines[idx + 1].Trim());
                double v;
                if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            }
            if (idx - 1 >= minIdx) {
                var m = RxBareDecimal.Match(lines[idx - 1].Trim());
                double v;
                if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            }
            return 0;
        }

        public static ParsedItem Parse(List<string> ocrLines, ItemRarity detectedRarity) {
            if (ocrLines == null) return new ParsedItem { Rarity = detectedRarity };
            var infos = new List<OcrLineInfo>(ocrLines.Count);
            for (int i = 0; i < ocrLines.Count; i++) {
                infos.Add(new OcrLineInfo {
                    Text = ocrLines[i],
                    TextColor = OcrLineColorClass.Unknown,
                    BadgeColor = OcrBadgeColorClass.None,
                    CenterY = i * 20
                });
            }
            return Parse(infos, detectedRarity);
        }

        public static ParsedItem Parse(List<OcrLineInfo> ocrLineInfos, ItemRarity detectedRarity) {
            var item = new ParsedItem { Rarity = detectedRarity };
            if (ocrLineInfos == null || ocrLineInfos.Count == 0) return item;

            var clean = new List<string>();
            var cleanInfo = new List<OcrLineInfo>();
            int firstExplicitMarkerY = int.MaxValue;
            int uniqueMarkerY = -1;

            foreach (var rawInfo in ocrLineInfos) {
                if (rawInfo == null || string.IsNullOrEmpty(rawInfo.Text)) continue;
                string line = rawInfo.Text.Trim();
                if (line.Length < 2) continue;
                string up = line.ToUpperInvariant();

                // Skip Unique flavor lore detected by orange-brown color (#A65A23) immediately!
                if (rawInfo.TextColor == OcrLineColorClass.FlavorOrange && rawInfo.CenterY > 90) {
                    continue;
                }

                // Capture native PoE2 Alt-Inspect markers (IMPLICIT / PREFIX / SUFFIX / UNIQUE / T1..T9 / CoW)
                string alphaOnly = Regex.Replace(up, @"[^A-Z]", "");
                if (alphaOnly == "IMPLICIT" || alphaOnly == "IMPLIC" || alphaOnly == "MPLICIT" || alphaOnly == "IMPUCIT") {
                    item.ImplicitCount++;
                    if (rawInfo.CenterY < firstExplicitMarkerY) firstExplicitMarkerY = rawInfo.CenterY;
                    continue;
                }
                if (alphaOnly == "PREFIX" || alphaOnly == "PREFIW" || alphaOnly == "PREFLX" || alphaOnly == "PREFX" || up.Contains("EFIX")) {
                    item.PrefixCount++;
                    if (rawInfo.CenterY < firstExplicitMarkerY) firstExplicitMarkerY = rawInfo.CenterY;
                    continue;
                }
                if (alphaOnly == "SUFFIX" || alphaOnly == "SUFFW" || alphaOnly == "SUFFLX" || up.Contains("FFIX")) {
                    item.SuffixCount++;
                    if (rawInfo.CenterY < firstExplicitMarkerY) firstExplicitMarkerY = rawInfo.CenterY;
                    continue;
                }
                if (alphaOnly == "UNIQUE" || alphaOnly == "UNIOUE" || alphaOnly == "UNIQE") {
                    item.HasUniqueMarker = true;
                    item.Rarity = ItemRarity.Unique;
                    if (uniqueMarkerY < 0) uniqueMarkerY = rawInfo.CenterY;
                    if (rawInfo.CenterY < firstExplicitMarkerY) firstExplicitMarkerY = rawInfo.CenterY;
                    continue;
                }
                if (alphaOnly == "COW" || up == "C0W") {
                    item.HasFracturedMod = true;
                    item.HasForgemarkedMod = true;
                    continue;
                }
                var mTierOnly = RxStandaloneTier.Match(up);
                if (mTierOnly.Success) {
                    int tNum;
                    if (int.TryParse(mTierOnly.Groups[1].Value, out tNum)) {
                        if (tNum == 1) item.GameTier1Count++;
                        else if (tNum == 2) item.GameTier2Count++;
                        else if (tNum == 3) item.GameTier3Count++;
                    }
                    if (rawInfo.BadgeColor == OcrBadgeColorClass.GreenDesecrated) item.HasDesecratedMod = true;
                    continue;
                }

                if (up == "IMPLICIT" || up.Contains("MPLICIT") ||
                    up == "ALT INSPECT" || up == "SHIFT COMPARE" || up == "INSPECT" || up == "COMPARE" || up == "COM PA E" ||
                    up.Contains("QUICK MOVE") || up.Contains("QUTCX MOVE") ||
                    up.Contains("PRICE CHECK") || up.Contains("P C E CHECK") ||
                    up == "ALT" || up == "AIT" || up == "ATT" ||
                    up == "STASH" || up == "TASH" || up == "INVENTORY" || up == "COSMETICS" || up == "SALVAGE BENCH" ||
                    up.Contains("PLACE INTO") || up.Contains("SOCKET ON") || up.Contains("JEWEL SOCKET") ||
                    up.Contains("PASSIVE SKILL TREE") || up.Contains("RIGHT CLICK") || up.Contains("RIGHT CUCK") ||
                    up.Contains("FROM SOCKET") || up.Contains("FROM THE SOCKET") ||
                    up.Contains("CAN BE USED IN A") || up.Contains("ALLOWING YOU TO ENTER A MAP") ||
                    up.Contains("WAYSTONES CAN ONLY BE USED") || up.Contains("MODIFIERS TO A MAP") ||
                    RxLatencyNoise.IsMatch(up)) {
                    continue;
                }
                clean.Add(line);
                cleanInfo.Add(rawInfo);
                item.RawLines.Add(line);
            }

            if (clean.Count == 0) return item;

            // Find exact category line:
            // Pass 1A: Prefer Alt-Inspect lines that carry inline "ITEM LEVEL" (immune to Stash tab bar words like "Flask" or "Currency"!)
            // Pass 1B: Bare category lines (skipping Stash tab bar "FLASK"/"CURRENCY" when adjacent to tab names like Delirium/Expedition/Runes/Essence)
            bool hasStackSize = false;
            bool hasStashTabNeighbors = false;
            bool hasJewelSocketLine = false;
            foreach (var ri in ocrLineInfos) {
                if (ri == null || string.IsNullOrEmpty(ri.Text)) continue;
                string ru = ri.Text.ToUpperInvariant();
                if (ru.Contains("STACK SIZE")) hasStackSize = true;
                if (ru.Contains("JEWEL SOCKET") || ru.Contains("PASSIVE SKILL TREE")) hasJewelSocketLine = true;
                if (ru.Contains("DELIRIUM") || ru.Contains("EXPEDITION") || ru.Contains("ESSENCE") ||
                    ru.Contains("FRAGMENT") || ru.Contains("RUNES") || ru.Contains("RITUAL") || ru.Contains("BREACH")) {
                    hasStashTabNeighbors = true;
                }
            }

            int catIdx = -1;
            for (int pass = 0; pass < 2 && catIdx < 0; pass++) {
                bool requireInlineIlvl = (pass == 0);
                for (int i = 0; i < clean.Count; i++) {
                    string up = Regex.Replace(clean[i].ToUpperInvariant(), @"[^A-Z ]", "").Trim();
                    string catPart = up;
                    int ilvlPos = up.IndexOf(" ITEM LEV", StringComparison.Ordinal);
                    if (ilvlPos < 0) ilvlPos = up.IndexOf(" LTEM LEV", StringComparison.Ordinal);
                    if (ilvlPos < 0) ilvlPos = up.IndexOf(" ITEM IEVEL", StringComparison.Ordinal);
                    bool hasInlineIlvl = ilvlPos > 0;
                    if (requireInlineIlvl && !hasInlineIlvl) continue;
                    if (hasInlineIlvl) catPart = up.Substring(0, ilvlPos).Trim();

                    // Normalize common WinRT OCR typos for "JEWEL" ("LEWEL", "J EWEL", "IEWEL", "1EWEL")
                    if (catPart == "LEWEL" || catPart == "J EWEL" || catPart == "IEWEL" || catPart == "EWEL") {
                        catPart = "JEWEL";
                    }

                    foreach (string cat in KnownCategories) {
                        if (cat == "CURRENCY" && !hasStackSize) continue;
                        if (cat == "FLASK" && !hasInlineIlvl && hasStashTabNeighbors) continue;
                        if (catPart == cat) {
                            item.Category = cat;
                            catIdx = i;
                            var mInlineIlvl = RxItemLevel.Match(clean[i]);
                            if (mInlineIlvl.Success) {
                                int lv;
                                if (int.TryParse(mInlineIlvl.Groups[1].Value, out lv)) item.ItemLevel = lv;
                                item.HasItemBodyIndicators = true;
                            }
                            break;
                        }
                    }
                    if (catIdx >= 0) break;
                }
            }

            // Second pass: allow prefixed PoE2 category lines like "VAAL HELMET", "VAAL HELMET: ITEM LEVEL 80", "TOWER SHIELD"
            if (catIdx < 0) {
                for (int i = 0; i < Math.Min(clean.Count, 8); i++) {
                    string up = Regex.Replace(clean[i].ToUpperInvariant(), @"[^A-Z ]", "").Trim();
                    string catPart = up;
                    int ilvlPos = up.IndexOf(" ITEM LEV", StringComparison.Ordinal);
                    if (ilvlPos < 0) ilvlPos = up.IndexOf(" LTEM LEV", StringComparison.Ordinal);
                    if (ilvlPos < 0) ilvlPos = up.IndexOf(" ITEM IEVEL", StringComparison.Ordinal);
                    if (ilvlPos > 0) catPart = up.Substring(0, ilvlPos).Trim();

                    foreach (string cat in KnownCategories) {
                        if (cat == "CURRENCY" && !hasStackSize) continue;
                        if (catPart.EndsWith(" " + cat) && catPart.Length <= cat.Length + 16 &&
                            !catPart.Contains(" OF ") && !catPart.StartsWith("EXCEPTIONAL ") && !catPart.StartsWith("EXPERT ") &&
                            !catPart.StartsWith("ADVANCED ") && !catPart.StartsWith("GOLD ") && !catPart.StartsWith("RUBY ") &&
                            !catPart.StartsWith("SAPPHIRE ") && !catPart.StartsWith("TOPAZ ") && !catPart.StartsWith("AMETHYST ") &&
                            !catPart.StartsWith("PEARL ") && !catPart.StartsWith("PRISMATIC ") && !catPart.StartsWith("AMBER ")) {
                            item.Category = cat;
                            catIdx = i;
                            var mInlineIlvl = RxItemLevel.Match(clean[i]);
                            if (mInlineIlvl.Success) {
                                int lv;
                                if (int.TryParse(mInlineIlvl.Groups[1].Value, out lv)) item.ItemLevel = lv;
                                item.HasItemBodyIndicators = true;
                            }
                            break;
                        }
                    }
                    if (catIdx >= 0) break;
                }
            }

            // Special Waystone / Tablet header pass before generic fallback:
            // Waystones carry "(TIER 15)" inline in header/base with no bare "WAYSTONE" category line!
            if (catIdx < 0) {
                for (int i = 0; i < Math.Min(clean.Count, 16); i++) {
                    var mWt = RxWaystoneTierOcr.Match(clean[i]);
                    if (mWt.Success) {
                        item.Category = "WAYSTONE";
                        catIdx = i;
                        string digits = Regex.Replace(mWt.Groups[1].Value, @"\s+", "");
                        int tv;
                        if (int.TryParse(digits, out tv)) item.WaystoneTier = tv;
                        item.HasItemBodyIndicators = true;
                        break;
                    }
                }
            }

            // Third pass fallback if top header/category got clipped on a tall or edge tooltip
            if (catIdx < 0) {
                string allUp = string.Join("\n", clean.ToArray()).ToUpperInvariant();
                if (allUp.Contains("WAYSTONE DROP CHANCE") || (allUp.Contains("MONSTER LEVEL") && allUp.Contains("REVIVES AVAILABLE"))) {
                    item.Category = "WAYSTONE";
                    item.HasItemBodyIndicators = true;
                } else if (allUp.Contains("USES REMAINING") && (allUp.Contains("TO A MAP") || allUp.Contains("MAP BOSS") || allUp.Contains("TABLET"))) {
                    item.Category = "TABLET";
                    item.HasItemBodyIndicators = true;
                } else if (allUp.Contains("TWOHANDSWORD") || (allUp.Contains("TWO HAND") && allUp.Contains("ATTACKS PER")) ||
                    allUp.Contains("MELEE STRIKE RANGE WITH THIS WEAPON")) {
                    item.Category = "TWO HAND SWORD";
                } else if ((allUp.Contains("PHYSICAL DAMA") || allUp.Contains("PHYSICAL DAMAGE:")) && allUp.Contains("ATTACKS PER")) {
                    item.Category = allUp.Contains("STR") && allUp.Contains("DEX") ? "TWO HAND SWORD" : "WEAPON";
                } else if (hasJewelSocketLine) {
                    item.Category = "JEWEL";
                } else if (allUp.Contains("ARMOUR:") || allUp.Contains("EVASION RATING:") || allUp.Contains("ENERGY SHIELD:")) {
                    item.Category = "BODY ARMOUR";
                } else {
                    int modHits = 0;
                    foreach (string l in clean) {
                        string stripped = RxRollRange.Replace(l, "$1");
                        if (RxModLike.IsMatch(stripped)) modHits++;
                    }
                    if (modHits >= 3) {
                        item.Category = allUp.Contains("TO ATTACKS") || allUp.Contains("LIGHT RADIUS") ? "RING" : "ITEM";
                    }
                }
            }

            if (catIdx >= 1) {
                var hdr = new List<string>();
                // For Uniques where Alt-Inspect 'UNIQUE' marker was found, prefer header lines at/below that marker
                // so hideout/NPC world labels above the tooltip (e.g. 'Reforgugt8erich') never replace the Unique's real title!
                int minHdrY = (uniqueMarkerY > 0) ? (uniqueMarkerY - 8) : int.MinValue;
                for (int h = 0; h < catIdx; h++) {
                    if (cleanInfo[h].CenterY < minHdrY) continue;
                    string cleaned = CleanHeaderLine(clean[h]);
                    if (cleaned.Length >= 4 && !IsHeaderUiNoise(cleaned)) {
                        hdr.Add(cleaned);
                    }
                }
                if (hdr.Count == 0 && minHdrY > int.MinValue) {
                    for (int h = 0; h < catIdx; h++) {
                        string cleaned = CleanHeaderLine(clean[h]);
                        if (cleaned.Length >= 4 && !IsHeaderUiNoise(cleaned)) {
                            hdr.Add(cleaned);
                        }
                    }
                }
                if (hdr.Count >= 1) {
                    item.BaseType = hdr[hdr.Count - 1];
                    string baseUp = item.BaseType.ToUpperInvariant();
                    bool isMagicNamedBase = baseUp.Contains(" OF ");
                    bool isJewelBase = (baseUp == "RUBY" || baseUp == "EMERALD" || baseUp == "SAPPHIRE" || baseUp == "DIAMOND");
                    bool twoLineHeader = !isMagicNamedBase && (
                        detectedRarity == ItemRarity.Rare ||
                        detectedRarity == ItemRarity.Unique ||
                        item.HasUniqueMarker ||
                        (item.PrefixCount > 0 && item.SuffixCount > 0) ||
                        (isJewelBase && hdr.Count >= 2));
                    if (item.Category == "WAYSTONE") {
                        // On Rare Waystones, catIdx IS the base line ("WAYSTONE (TIER 16)"), so the title is hdr[hdr.Count - 1]!
                        item.Title = item.BaseType;
                    } else if (hdr.Count >= 2 && twoLineHeader) {
                        item.Title = hdr[hdr.Count - 2];
                    } else {
                        item.Title = item.BaseType;
                    }
                } else {
                    string fallback = CleanHeaderLine(clean[catIdx - 1]);
                    item.BaseType = IsHeaderUiNoise(fallback) ? item.Category : fallback;
                    item.Title = item.BaseType;
                }
            } else if (clean.Count >= 1) {
                item.Title = CleanHeaderLine(clean[0]);
                item.BaseType = clean.Count >= 2 ? CleanHeaderLine(clean[1]) : item.Title;
            }
            if (item.Category == "WAYSTONE" && catIdx >= 0) {
                // On Waystones, clean[catIdx] is either "PENETRATING WAYSTONE (TIER 15) OF EVASION" (Magic/Normal)
                // or "WAYSTONE (TIER 15)" (Rare, where title is above it)
                string catLineClean = CleanHeaderLine(clean[catIdx]);
                if (item.WaystoneTier > 0) {
                    item.BaseType = "Waystone (Tier " + item.WaystoneTier + ")";
                }
                if (string.IsNullOrEmpty(item.Title) || item.Title == item.Category || catLineClean.IndexOf(" OF ", StringComparison.OrdinalIgnoreCase) >= 0) {
                    item.Title = catLineClean;
                }
            } else if (item.Category == "TABLET") {
                string inferred = InferTabletBaseType((item.Title ?? "") + " " + (item.BaseType ?? ""));
                if (!string.IsNullOrEmpty(inferred)) item.BaseType = inferred;
            }

            if (string.IsNullOrEmpty(item.Category)) {
                return item;
            }

            // Fallback scan across all clean lines for Item Level in case category line fell back or was split
            if (!item.ItemLevel.HasValue) {
                foreach (string cl in clean) {
                    var mAnyIlvl = RxItemLevel.Match(cl);
                    if (mAnyIlvl.Success) {
                        int lv;
                        if (int.TryParse(mAnyIlvl.Groups[1].Value, out lv)) {
                            item.ItemLevel = lv;
                            item.HasItemBodyIndicators = true;
                            break;
                        }
                    }
                }
            }

            int sw, sh;
            GetCategorySlotSize(item.Category, out sw, out sh);
            item.SlotWidth = sw;
            item.SlotHeight = sh;

            int startMods = catIdx >= 0 ? catIdx + 1 : 1;
            double physAvgDmg = 0;
            double totalAvgDmg = 0;
            double aps = 0;
            double pctSum = 0;
            int pctCount = 0;
            bool seenRequires = false;
            bool inExplicitBlock = false;

            for (int i = startMods; i < clean.Count; i++) {
                string rawLine = clean[i];
                OcrLineInfo info = cleanInfo[i];

                // Track badge / fractured / desecrated metadata directly from color segmentation!
                if (info.BadgeColor == OcrBadgeColorClass.GreenDesecrated) item.HasDesecratedMod = true;
                if (info.BadgeColor == OcrBadgeColorClass.RedCoW) {
                    item.HasFracturedMod = true;
                    item.HasForgemarkedMod = true;
                }
                if (info.TextColor == OcrLineColorClass.FracturedGold && info.CenterY > 90) {
                    item.HasFracturedMod = true;
                }
                if (info.CenterY >= firstExplicitMarkerY - 6) {
                    inExplicitBlock = true;
                }

                // Strip "— Unscalable Value" and trailing CoW/tier badges before parsing
                rawLine = RxUnscalableDash.Replace(rawLine, "").Trim();
                rawLine = RxTrailingBadgeNoise.Replace(rawLine, "").Trim();

                // Extract inline trailing PoE2 tier marker (e.g. "12(8-12)% INCREASED COLD DAMAGE T1")
                var mTrailT = RxTrailingTier.Match(rawLine);
                if (mTrailT.Success) {
                    int tNum;
                    if (int.TryParse(mTrailT.Groups[1].Value, out tNum)) {
                        if (tNum == 1) item.GameTier1Count++;
                        else if (tNum == 2) item.GameTier2Count++;
                        else if (tNum == 3) item.GameTier3Count++;
                    }
                    rawLine = rawLine.Substring(0, mTrailT.Index).Trim();
                    inExplicitBlock = true;
                }

                // Extract (min-max) roll percentiles from PoE2 Alt-Inspect bounds before stripping ranges!
                foreach (Match rm in RxRollRange.Matches(rawLine)) {
                    double rolled, lo, hi;
                    if (double.TryParse(rm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out rolled) &&
                        double.TryParse(rm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out lo) &&
                        double.TryParse(rm.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out hi)) {
                        if (hi > lo) {
                            double pct = Math.Max(0.0, Math.Min(100.0, ((rolled - lo) / (hi - lo)) * 100.0));
                            pctSum += pct;
                            pctCount++;
                        }
                    }
                }

                string line = RxRollRange.Replace(rawLine, "$1");
                // Fix classic Windows OCR typo where '%' is read as '96' (e.g. '19096 INCREASED' -> '190% INCREASED')
                line = RxOcrPercent96.Replace(line, "$1%");
                string up = line.ToUpperInvariant();

                var mIlvl = RxItemLevel.Match(line);
                if (mIlvl.Success) {
                    int lv;
                    if (int.TryParse(mIlvl.Groups[1].Value, out lv)) item.ItemLevel = lv;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mReq = RxReqLevel.Match(line);
                if (mReq.Success) {
                    int lv;
                    if (int.TryParse(mReq.Groups[1].Value, out lv)) item.RequiresLevel = lv;
                    item.HasItemBodyIndicators = true;
                    seenRequires = true;
                    continue;
                }
                if (up.StartsWith("REQUIRES:")) {
                    item.HasItemBodyIndicators = true;
                    seenRequires = true;
                    continue;
                }
                if (up == "CORRUPTED" || (info.TextColor == OcrLineColorClass.CorruptedRed && up.Contains("CORRUPT"))) {
                    item.IsCorrupted = true;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                if (up == "MIRRORED") {
                    item.IsMirrored = true;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mQ = RxQuality.Match(line);
                if (mQ.Success) { int v; if (int.TryParse(mQ.Groups[1].Value, out v)) item.Quality = v; item.HasItemBodyIndicators = true; continue; }
                // Handle OCR splitting "QUALITY:" and "+20%" onto adjacent lines
                if (up == "QUALITY:" && i + 1 < clean.Count) {
                    var mp = RxBarePercent.Match(clean[i + 1].Trim());
                    if (mp.Success) { int v; if (int.TryParse(mp.Groups[1].Value, out v)) item.Quality = v; item.HasItemBodyIndicators = true; i++; continue; }
                }
                var mAr = RxArmour.Match(line);
                if (mAr.Success) { int v; if (int.TryParse(mAr.Groups[1].Value, out v)) item.Armour = v; item.HasItemBodyIndicators = true; continue; }
                if (up == "ARMOUR:" || up == "ARMOUR") {
                    int adjVal = TryReadAdjacentInt(clean, i, startMods);
                    if (adjVal > 0) item.Armour = adjVal;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mEv = RxEvasion.Match(line);
                if (mEv.Success) { int v; if (int.TryParse(mEv.Groups[1].Value, out v)) item.Evasion = v; item.HasItemBodyIndicators = true; continue; }
                if (up == "EVASION RATING:" || up == "EVASION RATING") {
                    int adjVal = TryReadAdjacentInt(clean, i, startMods);
                    if (adjVal > 0) item.Evasion = adjVal;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mEs = RxEnergyShield.Match(line);
                if (mEs.Success) { int v; if (int.TryParse(mEs.Groups[1].Value, out v)) item.EnergyShield = v; item.HasItemBodyIndicators = true; continue; }
                if (up == "ENERGY SHIELD:" || up == "ENERGY SHIELD") {
                    int adjVal = TryReadAdjacentInt(clean, i, startMods);
                    if (adjVal > 0) item.EnergyShield = adjVal;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mRw = RxRunicWard.Match(line);
                if (mRw.Success) { int v; if (int.TryParse(mRw.Groups[1].Value, out v)) item.RunicWard = v; item.HasItemBodyIndicators = true; continue; }
                if (up == "RUNIC WARD:" || up == "RUNIC WARD") {
                    int adjVal = TryReadAdjacentInt(clean, i, startMods);
                    if (adjVal > 0) item.RunicWard = adjVal;
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mEleDmg = RxEleDmgLine.Match(line);
                if (mEleDmg.Success) {
                    foreach (Match rm in RxInlineRange.Matches(mEleDmg.Groups[1].Value)) {
                        double a, b;
                        if (double.TryParse(rm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out a) &&
                            double.TryParse(rm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out b)) {
                            totalAvgDmg += (a + b) / 2.0;
                        }
                    }
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                var mDmg = RxDmgRange.Match(line);
                if (mDmg.Success) {
                    double a, b;
                    if (double.TryParse(mDmg.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out a) &&
                        double.TryParse(mDmg.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out b)) {
                        double avg = (a + b) / 2.0;
                        totalAvgDmg += avg;
                        if (up.Contains("PHYSICAL DAMAGE")) physAvgDmg += avg;
                    }
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                // Handle OCR splitting "380-843" and "PHYSICAL DAMAGE:" onto adjacent lines!
                var mBareRng = RxBareRange.Match(line);
                if (mBareRng.Success) {
                    string prevUp = i > startMods ? clean[i - 1].ToUpperInvariant() : "";
                    string nextUp = i + 1 < clean.Count ? clean[i + 1].ToUpperInvariant() : "";
                    if (prevUp.Contains("DAMAGE:") || nextUp.Contains("DAMAGE:")) {
                        double a, b;
                        if (double.TryParse(mBareRng.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out a) &&
                            double.TryParse(mBareRng.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out b)) {
                            double avg = (a + b) / 2.0;
                            totalAvgDmg += avg;
                            if (prevUp.Contains("PHYSICAL DAMAGE") || nextUp.Contains("PHYSICAL DAMAGE")) physAvgDmg += avg;
                        }
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                }
                var mAps = RxAps.Match(line);
                if (mAps.Success) {
                    double.TryParse(mAps.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out aps);
                    item.HasItemBodyIndicators = true;
                    continue;
                }
                if (up == "ATTACKS PER SECOND:" || up == "ATTACKS PER SECOND") {
                    double adjAps = TryReadAdjacentDecimal(clean, i, startMods);
                    if (adjAps > 0.3 && adjAps < 5.0) aps = adjAps;
                    item.HasItemBodyIndicators = true;
                    continue;
                }

                // Waystone & Tablet property lines (both inline and OCR split-line!)
                if (item.Category == "WAYSTONE" || item.Category == "TABLET") {
                    var mMl = RxMonsterLevelOcr.Match(line);
                    if (mMl.Success) {
                        int v;
                        if (int.TryParse(mMl.Groups[1].Value, out v)) {
                            item.MonsterLevel = v;
                            if (item.WaystoneTier <= 0 && v >= 65) item.WaystoneTier = v - 64;
                        }
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    if (up == "MONSTER LEVEL:" || up == "MONSTER LEVEL") {
                        int v = TryReadSameRowInt(clean, cleanInfo, i, startMods);
                        if (v >= 65 && v <= 90) { item.MonsterLevel = v; if (item.WaystoneTier <= 0) item.WaystoneTier = v - 64; }
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mRev = RxMapRevivesOcr.Match(line);
                    if (mRev.Success) {
                        string rv = mRev.Groups[1].Value.ToUpperInvariant() == "O" ? "0" : mRev.Groups[1].Value;
                        int v;
                        if (int.TryParse(rv, out v)) item.MapRevives = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    if (up == "REVIVES AVAILABLE:" || up == "REVIVES AVAILABLE") {
                        int v = TryReadSameRowInt(clean, cleanInfo, i, startMods);
                        if (v >= 0 && v <= 10) item.MapRevives = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mIir = RxMapIirOcr.Match(line);
                    if (mIir.Success) { int v; if (int.TryParse(mIir.Groups[1].Value, out v)) item.MapItemRarity = v; item.HasItemBodyIndicators = true; continue; }
                    if (up == "ITEM RARITY:" || up == "ITEM RARITY") {
                        int v = TryReadSameRowPercent(clean, cleanInfo, i, startMods);
                        if (v > 0) item.MapItemRarity = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mPs = RxMapPackOcr.Match(line);
                    if (mPs.Success) { int v; if (int.TryParse(mPs.Groups[1].Value, out v)) item.MapPackSize = v; item.HasItemBodyIndicators = true; continue; }
                    if (up == "PACK SIZE:" || up == "PACK SIZE") {
                        int v = TryReadSameRowPercent(clean, cleanInfo, i, startMods);
                        if (v > 0) item.MapPackSize = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mMr = RxMapMonRarOcr.Match(line);
                    if (mMr.Success) { int v; if (int.TryParse(mMr.Groups[1].Value, out v)) item.MapMonsterRarity = v; item.HasItemBodyIndicators = true; continue; }
                    if (up == "MONSTER RARITY:" || up == "MONSTER RARITY") {
                        int v = TryReadSameRowPercent(clean, cleanInfo, i, startMods);
                        if (v > 0) item.MapMonsterRarity = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mMe = RxMapMonEffOcr.Match(line);
                    if (mMe.Success) { int v; if (int.TryParse(mMe.Groups[1].Value, out v)) item.MapMonsterEffectiveness = v; item.HasItemBodyIndicators = true; continue; }
                    if (up == "MONSTER EFFECTIVENESS:" || up == "MONSTER EFFECTIVENESS") {
                        int v = TryReadSameRowPercent(clean, cleanInfo, i, startMods);
                        if (v > 0) item.MapMonsterEffectiveness = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mWd = RxMapWaystoneDropOcr.Match(line);
                    if (mWd.Success) { int v; if (int.TryParse(mWd.Groups[1].Value, out v)) item.MapWaystoneDropChance = v; item.HasItemBodyIndicators = true; continue; }
                    if (up == "WAYSTONE DROP CHANCE:" || up == "WAYSTONE DROP CHANCE") {
                        int v = TryReadSameRowPercent(clean, cleanInfo, i, startMods);
                        if (v > 0) item.MapWaystoneDropChance = v;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    var mDel = RxMapDeliriumOcr.Match(line);
                    if (mDel.Success) { int dv; if (int.TryParse(mDel.Groups[1].Value, out dv) && dv > item.MapDeliriumPct) item.MapDeliriumPct = dv; }
                    var mUses = RxTabletUsesOcr.Match(line);
                    if (mUses.Success) {
                        int uv;
                        if (int.TryParse(mUses.Groups[1].Value, out uv)) item.TabletUsesRemaining = uv;
                        item.HasItemBodyIndicators = true;
                        continue;
                    }
                    if (item.Category == "TABLET") {
                        string inferred = InferTabletBaseType(line);
                        if (!string.IsNullOrEmpty(inferred) &&
                            (string.IsNullOrEmpty(item.BaseType) || item.BaseType.Equals("TABLET", StringComparison.OrdinalIgnoreCase) || item.BaseType.IndexOf(" OF ", StringComparison.OrdinalIgnoreCase) >= 0)) {
                            item.BaseType = inferred;
                        }
                        if ((up.StartsWith("ADDS ") && up.EndsWith("TO A MAP")) || up.StartsWith("EMPOWERS THE MAP BOSS")) {
                            item.HasItemBodyIndicators = true;
                            continue;
                        }
                    }
                }
                if (RxBareInt.IsMatch(line) || RxBareDecimal.IsMatch(line)) {
                    continue;
                }
                if (up.StartsWith("QUALITY:") || up.StartsWith("ARMOUR:") || up.StartsWith("EVASION RATING:") ||
                    up.StartsWith("ENERGY SHIELD:") || up.StartsWith("RUNIC WARD:") || up.StartsWith("PHYSICAL DAMAGE:") ||
                    up.StartsWith("ELEMENTAL DAMAGE:") || up.StartsWith("FIRE DAMAGE:") || up.StartsWith("COLD DAMAGE:") ||
                    up.StartsWith("LIGHTNING DAMAGE:") || up.StartsWith("CHAOS DAMAGE:") ||
                    up.StartsWith("CRITICAL HIT CHANCE:") || up.StartsWith("ATTACKS PER SECOND:") ||
                    up.StartsWith("BLOCK CHANCE:") || up.StartsWith("SPIRIT:") ||
                    up.StartsWith("STACK SIZE:") || up == "UNIDENTIFIED" ||
                    RxBarePercent.IsMatch(line)) {
                    item.HasItemBodyIndicators = true;
                    continue;
                }

                // Transition to explicit block when hitting standard blue/fractured mod line below Requires
                if (info.TextColor == OcrLineColorClass.ExplicitBlue || info.TextColor == OcrLineColorClass.FracturedGold) {
                    inExplicitBlock = true;
                }

                bool looksLikeMod = RxModLike.IsMatch(line);
                if (!looksLikeMod && line.Length >= 8 && line.Length < 78 && !line.EndsWith(".") && !line.Contains("\"")) {
                    if (up.Contains("RESISTANCE") || up.Contains("DAMAGE") || up.Contains("LIFE") ||
                        up.Contains("MANA") || up.Contains("SPEED") || up.Contains("CRITICAL") ||
                        up.Contains("ATTRIBUTES") || up.Contains("STRENGTH") || up.Contains("DEXTERITY") ||
                        up.Contains("INTELLIGENCE") || up.Contains("ARMOUR") || up.Contains("EVASION") ||
                        up.Contains("ENERGY SHIELD") || up.Contains("RARITY") || up.Contains("CHARM") ||
                        up.Contains("SKILL") || up.Contains("CANNOT BE") || up.Contains("CONVERTED") ||
                        up.Contains("MODIFIED") || up.Contains("CRAFTED") || up.Contains("TRIGGER") ||
                        up.Contains("RECOUP") || up.Contains("LEECH") || up.Contains("MINION") ||
                        up.Contains("PROJECTILE") || up.Contains("AREA OF EFFECT") || up.Contains("ACCURACY") ||
                        up.Contains("SAND DISKS") || up.Contains("BLOOD POOL") || up.Contains("FLESH CHUNKS") ||
                        up.Contains("VAMPIRIC") || up.Contains("ALLOCATES") || up.Contains("DEFLECTION") ||
                        up.Contains("RESERVATION") || up.Contains("SPLASH") || up.Contains("UPGRADES RADIUS") ||
                        up.Contains("FRENZY CHARGE") || up.Contains("RAGE") || up.Contains("WARCRIES") ||
                        up.Contains("BANNER") || up.Contains("QUANTITY") || up.Contains("PACK SIZE") ||
                        up.Contains("BREACH") || up.Contains("DELIRIUM") || up.Contains("RITUAL") ||
                        up.Contains("EXPEDITION") || up.Contains("ABYSS") || up.Contains("LOGBOOK") ||
                        up.Contains("SPLINTER") || up.Contains("OMEN") || up.Contains("TRIBUTE") ||
                        up.Contains("REMNANT") || up.Contains("SHRINE") || up.Contains("STRONGBOX") ||
                        up.Contains("ESSENCE") || up.Contains("EXILE") || up.Contains("BEACON") ||
                        up.Contains("BOSS") || up.Contains("AZMERI") || up.Contains("EXPERIENCE") ||
                        up.Contains("GOLD") || up.Contains("WAYSTONE") || up.Contains("PENETRATES") ||
                        up.Contains("EVASIVE") || up.Contains("ARMOURED") || up.Contains("MONSTERS")) {
                        looksLikeMod = true;
                    }
                }

                if (looksLikeMod) {
                    item.HasItemBodyIndicators = true;
                    // PoE2 1.0 Position + Color Segmentation for Ice-Blue (#B5C9D4):
                    //   Zone A (below Requires, BEFORE Implicit/Prefix/Suffix/Unique):
                    //     - "Allocates ..." -> Delirium Enchant (keep in EnchantLines & score!)
                    //     - Everything else -> Socketed Rune / Soul Core / Augment (keep in RuneLines, DO NOT double-count in ModLines!)
                    //   Zone B (INSIDE Prefix/Suffix):
                    //     - Crafted Explicit (Essence / Expedition Verisium / Delirium Liquid Emotion on Jewel) -> keep in ModLines & set HasCraftedMod!
                    if (info.TextColor == OcrLineColorClass.IceBlueCrafted) {
                        if (seenRequires && !inExplicitBlock) {
                            if (up.StartsWith("ALLOCATES ")) {
                                item.EnchantLines.Add(line);
                            } else {
                                item.RuneLines.Add(line);
                            }
                            continue;
                        } else if (inExplicitBlock) {
                            item.HasCraftedMod = true;
                        }
                    }
                    item.ModLines.Add(line);
                }
            }

            if (pctCount > 0) {
                item.AvgRollPercentile = Math.Round(pctSum / pctCount, 1);
                item.RollPercentileSamples = pctCount;
            }

            // PoE2 Q20 normalization for GFN OCR items too!
            double qScale = (!item.IsCorrupted && item.Quality < 20)
                ? (1.20 / (1.0 + item.Quality / 100.0))
                : 1.0;
            item.ArmourQ20 = (int)Math.Round(item.Armour * qScale);
            item.EvasionQ20 = (int)Math.Round(item.Evasion * qScale);
            item.EnergyShieldQ20 = (int)Math.Round(item.EnergyShield * qScale);
            if (totalAvgDmg > 0 && aps > 0) {
                item.TotalDps = Math.Round(totalAvgDmg * aps, 1);
                item.PhysicalDps = Math.Round(physAvgDmg * aps, 1);
                double eleDps = Math.Max(0, item.TotalDps - item.PhysicalDps);
                item.PhysicalDpsQ20 = Math.Round(item.PhysicalDps * qScale, 1);
                item.TotalDpsQ20 = Math.Round(item.PhysicalDpsQ20 + eleDps, 1);
            }

            // Detect Unique-only modifier signatures even if header color looked gold/brown (e.g. Glimpse of Chaos Vaal Helmet!)
            if (item.Rarity != ItemRarity.Unique) {
                foreach (string ml in item.ModLines) {
                    if (RxUniqueSignature.IsMatch(ml)) {
                        item.Rarity = ItemRarity.Unique;
                        break;
                    }
                }
            }

            // Refine rarity using strict PoE2 structural rules:
            bool hasUniqueSig = item.HasUniqueMarker;
            foreach (string ml in item.ModLines) {
                if (RxUniqueSignature.IsMatch(ml)) { hasUniqueSig = true; item.HasUniqueMarker = true; break; }
            }
            if (hasUniqueSig) {
                item.Rarity = ItemRarity.Unique;
                return item;
            }
            string tUp = (item.Title ?? "").ToUpperInvariant();
            bool twoLine = TwoLineTitle(item);
            bool hasOfSuffix = tUp.Contains(" OF ");
            bool hasAltExplicit = (item.PrefixCount > 0 || item.SuffixCount > 0);
            bool hasAltOnlyImplicit = (item.ImplicitCount > 0 && item.PrefixCount == 0 && item.SuffixCount == 0);
            bool clippedHeader = (catIdx <= 0);

            // Waystone & Tablet structural rarity cleanup:
            if (item.Category == "TABLET") {
                if (item.ModLines.Count == 0 && !hasUniqueSig) {
                    item.Rarity = ItemRarity.Normal;
                    if (!string.IsNullOrEmpty(item.BaseType)) item.Title = item.BaseType;
                    return item;
                }
                if (tUp.Contains("FRAGMENTS") || tUp.Contains("TABLETS") || tUp.Contains("TRIALS")) {
                    if (!string.IsNullOrEmpty(item.BaseType)) item.Title = item.BaseType;
                }
            }
            if (item.Category == "WAYSTONE" && tUp.Contains("WAYSTONE") && tUp.Contains("TIER")) {
                // Single-line Waystone header ("PENETRATING WAYSTONE (TIER 15) OF EVASION" or "WAYSTONE (TIER 15)") -> Normal or Magic, NEVER Rare!
                item.Rarity = (item.ModLines.Count > 0 || tUp.Contains(" OF ")) ? ItemRarity.Magic : ItemRarity.Normal;
                return item;
            }

            // -1) PoE2 Alt-Inspect Golden Rule: Uniques show 'UNIQUE' (never PREFIX/SUFFIX)!
            //     If header color falsely looked orange/brown (e.g. Ruby Jewel / warm Stash background) but Alt-Inspect
            //     explicitly shows PREFIX/SUFFIX and NO UNIQUE marker/signature -> it is Rare or Magic, NEVER Unique!
            if (item.Rarity == ItemRarity.Unique && !hasUniqueSig && hasAltExplicit) {
                item.Rarity = (!hasOfSuffix && (twoLine || item.ModLines.Count >= 3)) ? ItemRarity.Rare : ItemRarity.Magic;
            }

            // 0) A 1-line header item with 0 mod lines CANNOT be Unique or Rare -> Normal (e.g. 'ANCESTRAL TIARA')
            if (!twoLine && !clippedHeader && item.ModLines.Count == 0) {
                item.Rarity = hasOfSuffix ? ItemRarity.Magic : ItemRarity.Normal;
            }
            // 1) Alt-Inspect proves ONLY IMPLICIT (0 Prefix, 0 Suffix) on a 1-line header -> Normal white crafting base!
            //    (Fixes white bases like AZURE AMULET / AMBER AMULET / RUBY RING / TOPAZ RING / GOLD AMULET miscolored as Rare/Unique!)
            else if (!twoLine && !clippedHeader && !hasUniqueSig && hasAltOnlyImplicit && !hasOfSuffix && item.ModLines.Count <= 2) {
                item.Rarity = ItemRarity.Normal;
            }
            // 2) A 1-line header with " OF " and <= 3 mods (e.g. implicit + prefix + suffix) is Magic, NOT Rare!
            else if (item.Rarity != ItemRarity.Unique && !twoLine && !clippedHeader && hasOfSuffix && item.ModLines.Count <= 3) {
                item.Rarity = ItemRarity.Magic;
            }
            // 3) A 1-line header with 1..2 mods (or 3 mods including implicit + <=1P/<=1S) CANNOT be Rare!
            else if (item.Rarity != ItemRarity.Unique && !twoLine && !clippedHeader &&
                     (item.ModLines.Count <= 2 || (item.ModLines.Count == 3 && item.ImplicitCount > 0 && item.PrefixCount <= 1 && item.SuffixCount <= 1))) {
                if (hasAltExplicit || hasOfSuffix || detectedRarity == ItemRarity.Magic || (item.ModLines.Count >= 2 && item.ImplicitCount == 0)) {
                    item.Rarity = ItemRarity.Magic;
                } else {
                    item.Rarity = ItemRarity.Normal;
                }
            }
            // 4) 4+ mods (even if header clipped) or 3+ mods with a genuine 2-line Rare title -> Rare!
            else if (item.Rarity != ItemRarity.Unique && item.ModLines.Count >= 4) {
                item.Rarity = ItemRarity.Rare;
            } else if (item.Rarity != ItemRarity.Unique && item.ModLines.Count >= 3 && twoLine) {
                item.Rarity = ItemRarity.Rare;
            } else if (item.Rarity == ItemRarity.Normal || item.Rarity == ItemRarity.Unknown) {
                if (hasOfSuffix) {
                    item.Rarity = ItemRarity.Magic;
                } else if (item.ModLines.Count >= 2 && item.ModLines.Count <= 3 && !twoLine) {
                    item.Rarity = ItemRarity.Magic;
                } else if (item.Rarity == ItemRarity.Unknown && item.ModLines.Count <= 1) {
                    item.Rarity = ItemRarity.Normal;
                }
            }

            return item;
        }

        private static bool IsHeaderUiNoise(string cleaned) {
            if (string.IsNullOrEmpty(cleaned)) return true;
            string upH = cleaned.ToUpperInvariant().Trim();
            string alpha = Regex.Replace(upH, @"[^A-Z]", "");
            if (alpha.Length < 4) return true;
            if (alpha == "TRADE" || alpha == "TRAC" || alpha == "RADE" ||
                alpha == "CURRENCY" || alpha == "URRENCY" || alpha == "TRADECURRENCY" ||
                alpha == "ABUS" || alpha == "STASH" || alpha == "TASH" || alpha == "INVENTORY" ||
                alpha == "EXPEDITION" || alpha == "FRAGMENT" || alpha == "RUNES" || alpha == "DELIRIUM" ||
                alpha == "ESSENCE" || alpha == "RITUAL" || alpha == "BREACH" || alpha == "FLASK" ||
                alpha == "TFLASK" || alpha == "FLASKS" || alpha == "MAPS" || alpha == "GEMS" ||
                alpha == "UNIQUES" || alpha == "COSMETICS" || alpha == "SALVAGEBENCH" ||
                alpha == "IMPLICIT" || alpha == "PREFIX" || alpha == "SUFFIX") {
                return true;
            }
            if (alpha.StartsWith("XPA") || upH.Contains("XPAHEH") || upH.Contains("XPAÆT") || upH.Contains("XPAET") ||
                upH.Contains("NIVV") || upH.Contains("TRADE ") || upH.EndsWith(" CURRENCY")) {
                return true;
            }
            return false;
        }

        private static string CleanHeaderLine(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            // Remove stray latency graph text like "LATENCY 40 MS" that may overlap top of tall tooltips
            string r = Regex.Replace(s, @"\bLATENCY\b|\b\d+\s*MS\b", "", RegexOptions.IgnoreCase).Trim();
            r = Regex.Replace(r, @"\s{2,}", " ").Trim();
            return r;
        }

        private static bool TwoLineTitle(ParsedItem item) {
            return !string.IsNullOrEmpty(item.Title) && !string.IsNullOrEmpty(item.BaseType) &&
                   !string.Equals(item.Title, item.BaseType, StringComparison.OrdinalIgnoreCase);
        }

        public static bool CategoryMatches(string itemCategory, string tradeCategoryOption) {
            if (string.IsNullOrEmpty(tradeCategoryOption)) return true;
            if (string.IsNullOrEmpty(itemCategory)) return false;

            string ic = itemCategory.ToUpperInvariant();
            string tc = tradeCategoryOption.ToLowerInvariant();
            if (tc == "accessory.ring") return ic == "RING";
            if (tc == "accessory.amulet") return ic == "AMULET";
            if (tc == "accessory.belt") return ic == "BELT";
            if (tc == "accessory") return ic == "RING" || ic == "AMULET" || ic == "BELT";
            if (tc.EndsWith("." + ic.ToLowerInvariant())) return true;
            return tc.Contains(ic.ToLowerInvariant());
        }

        public static bool TryMatchStatFilter(StatFilterSpec filter, List<string> modLines, out double matchedValue, out string matchedLine) {
            matchedValue = 0;
            matchedLine = null;
            if (string.IsNullOrEmpty(filter.TemplateText) || modLines == null) return false;

            string pattern = BuildRegexFromStatTemplate(filter.TemplateText);
            var rx = new Regex(pattern, RegexOptions.IgnoreCase);

            foreach (string line in modLines) {
                var m = rx.Match(line);
                if (!m.Success) continue;

                var nums = new List<double>();
                for (int g = 1; g < m.Groups.Count; g++) {
                    double v;
                    if (double.TryParse(m.Groups[g].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) {
                        nums.Add(v);
                    }
                }
                if (nums.Count == 0) continue;

                double val = nums.Count >= 2 ? (nums[0] + nums[1]) / 2.0 : nums[0];
                if (filter.MinValue.HasValue && val < filter.MinValue.Value) continue;
                if (filter.MaxValue.HasValue && val > filter.MaxValue.Value) continue;

                matchedValue = val;
                matchedLine = line;
                return true;
            }
            return false;
        }

        private static string BuildRegexFromStatTemplate(string template) {
            string escaped = Regex.Escape(template.Trim());
            string pattern = escaped.Replace("\\#", "[+-]?(\\d+(?:\\.\\d+)?)");
            pattern = Regex.Replace(pattern, @"\\ ", @"\s+");
            return pattern;
        }

        public static int CountUsefulMods(ParsedItem item, out List<string> usefulList) {
            usefulList = new List<string>();
            if (item == null || item.ModLines == null) return 0;

            foreach (string line in item.ModLines) {
                if (IsUsefulMod(line)) {
                    usefulList.Add(line);
                }
            }
            return usefulList.Count;
        }

        private static bool IsUsefulMod(string line) {
            if (string.IsNullOrEmpty(line)) return false;
            string up = line.ToUpperInvariant();

            var matches = Regex.Matches(up, @"\d+(?:\.\d+)?");
            double val = 0;
            if (matches.Count >= 2 && up.Contains(" TO ")) {
                double a = double.Parse(matches[0].Value, CultureInfo.InvariantCulture);
                double b = double.Parse(matches[1].Value, CultureInfo.InvariantCulture);
                val = (a + b) / 2.0;
            } else if (matches.Count >= 1) {
                val = double.Parse(matches[0].Value, CultureInfo.InvariantCulture);
            }

            if (up.Contains("TO LEVEL OF ALL") && up.Contains("SKILLS")) return true;
            if (up.Contains("MOVEMENT SPEED") && val >= 20) return true;
            if (up.Contains("TO SPIRIT") && val >= 30) return true;
            if (up.Contains("TO MAXIMUM LIFE") && val >= 70) return true;
            if (up.Contains("TO MAXIMUM ENERGY SHIELD") && val >= 40) return true;
            if (up.Contains("INCREASED MAXIMUM ENERGY SHIELD") && val >= 35) return true;
            if (up.Contains("INCREASED ENERGY SHIELD") && val >= 50) return true;
            if (up.Contains("INCREASED EVASION") && val >= 55) return true;
            if (up.Contains("INCREASED ARMOUR") && val >= 55) return true;
            if (up.Contains("TO ALL ELEMENTAL RESISTANCES") && val >= 10) return true;
            if (up.Contains("TO CHAOS RESISTANCE") && val >= 15) return true;
            if ((up.Contains("TO FIRE RESISTANCE") || up.Contains("TO COLD RESISTANCE") || up.Contains("TO LIGHTNING RESISTANCE")) && val >= 24) return true;
            if (up.Contains("INCREASED RARITY OF ITEMS FOUND") && val >= 15) return true;
            if ((up.Contains("INCREASED ATTACK SPEED") || up.Contains("INCREASED CAST SPEED")) && val >= 12) return true;
            if (up.Contains("CRITICAL HIT CHANCE") || up.Contains("CRITICAL DAMAGE BONUS")) return val >= 18;
            if (up.Contains("ADDS ") && up.Contains("DAMAGE") && val >= 16) return true;
            if (up.Contains("INCREASED PHYSICAL DAMAGE") && val >= 80) return true;
            if (up.Contains("INCREASED SPELL DAMAGE") && val >= 55) return true;
            if ((up.Contains("TO STRENGTH") || up.Contains("TO DEXTERITY") || up.Contains("TO INTELLIGENCE")) && val >= 22) return true;
            if (up.Contains("TO ALL ATTRIBUTES") && val >= 12) return true;
            if (up.Contains("MANA REGENERATION RATE") && val >= 35) return true;
            if (up.Contains("TO MAXIMUM MANA") && val >= 90) return true;
            if (up.Contains("HAS ") && up.Contains("CHARM SLOTS") && val >= 2) return true;

            return false;
        }

        private static string FormatShortSlotPrice(double amount, string currency) {
            if (amount <= 0) return "SELL";
            string c = (currency ?? "").ToLowerInvariant();
            if (c == "divine" || c == "div") return string.Format("{0:0.#}d", amount);
            if (c == "chaos" || c == "c") return string.Format("{0:0}c", Math.Round(amount));
            if (c == "exalted" || c == "ex") return string.Format("{0:0}ex", Math.Round(amount));
            if (c == "mirror") return string.Format("{0:0.#}mir", amount);
            return string.Format("{0:0.#}", amount);
        }

        private static string FormatBigPrice(string prefix, double amount, string currency) {
            string c = (currency ?? "").ToLowerInvariant();
            string unit = c == "divine" ? "div" : (c == "chaos" ? "c" : (c == "exalted" ? "ex" : currency));
            return string.Format("{0}{1:0.##} {2}", prefix, amount, unit);
        }

        public static CellEvalResult EvaluateItem(
            ParsedItem item,
            List<DecodedTradeRule> rules,
            AppConfig config,
            TradeService tradeService,
            StatMatrix statMatrix,
            string gridName,
            int col,
            int row,
            int spanCols,
            int spanRows,
            Rectangle cellRect,
            BuildProfile buildProfile = null) {

            var rates = tradeService != null ? tradeService.CurrentRates : null;
            double minPriceChaos = (config != null && config.Pricing != null)
                ? config.Pricing.GetEffectiveMinChaos(rates)
                : 1.0;
            string minPriceLabel = (config != null && config.Pricing != null)
                ? config.Pricing.FormatThresholdShort()
                : "1c";

            var best = new CellEvalResult {
                GridName = gridName,
                Col = col,
                Row = row,
                SpanCols = Math.Max(1, spanCols),
                SpanRows = Math.Max(1, spanRows),
                CellRect = cellRect,
                Item = item,
                Verdict = EvalVerdict.Junk,
                EvaluatedAt = DateTime.Now
            };

            if (item == null || item.RawLines.Count == 0 || string.IsNullOrEmpty(item.Category) || !item.HasItemBodyIndicators) {
                best.Verdict = EvalVerdict.None;
                best.Reason = "Not a valid item tooltip";
                return best;
            }

            // Cross-check against official PoE2 Unique catalog (fixes miscolored headers & OCR-truncated/shifted Unique names!)
            // NEVER override items with explicit PREFIX/SUFFIX Alt-Inspect headers — Uniques never have PREFIX/SUFFIX!
            bool matchedOfficialUnique = false;
            if (tradeService != null) {
                string officialUnique;
                if (item.PrefixCount == 0 && item.SuffixCount == 0 && tradeService.TryMatchOfficialUniqueFromItem(item, out officialUnique)) {
                    item.Rarity = ItemRarity.Unique;
                    item.Title = officialUnique;
                    matchedOfficialUnique = true;
                } else if (item.Rarity == ItemRarity.Unique && !item.HasUniqueMarker && tradeService.UniqueCatalogCount > 100 && !TwoLineTitle(item) && item.ModLines.Count <= 3) {
                    // Header color false-positive on a 1-line Normal/Magic base not in the 528-unique catalog!
                    string tUp = (item.Title ?? "").ToUpperInvariant();
                    bool hasExplicit = item.PrefixCount > 0 || item.SuffixCount > 0 || tUp.Contains(" OF ") ||
                                       (item.ModLines.Count >= 2 && !(item.ImplicitCount > 0 && item.PrefixCount == 0 && item.SuffixCount == 0));
                    item.Rarity = hasExplicit ? ItemRarity.Magic : ItemRarity.Normal;
                }
            }

            // Recover Magic 1-2 mod Tablets whose yellow/gold border header was miscolored as Rare
            if (string.Equals(item.Category, "TABLET", StringComparison.OrdinalIgnoreCase) &&
                item.Rarity == ItemRarity.Rare && item.ModLines.Count <= 2 &&
                (item.PrefixCount + item.SuffixCount) <= 1) {
                item.Rarity = ItemRarity.Magic;
            }

            List<string> usefulMods;
            int usefulCount = CountUsefulMods(item, out usefulMods);
            best.UsefulModCount = usefulCount;

            MatrixAssessment matrix = statMatrix != null ? statMatrix.Assess(item) : new MatrixAssessment();
            best.Matrix = matrix;
            if (matrix != null && matrix.ScoredMods != null && matrix.ScoredMods.Count > usefulCount) {
                usefulCount = matrix.ScoredMods.Count;
                best.UsefulModCount = usefulCount;
            }
            if (buildProfile != null && buildProfile.Enabled) {
                best.BuildFit = buildProfile.Assess(item);
            }
            string league = (rules != null && rules.Count > 0 && !string.IsNullOrEmpty(rules[0].League))
                ? rules[0].League
                : "Conquerors of Wraeclast";

            // 0. Unique item: fast roll-matched live price check (1-2 API calls max, never sends unverified OCR garbage -> 0 HTTP 400!)
            if (item.Rarity == ItemRarity.Unique) {
                bool verifiedOrNoCatalog = matchedOfficialUnique || tradeService == null || tradeService.UniqueCatalogCount <= 100;
                if (!verifiedOrNoCatalog) {
                    best.Verdict = EvalVerdict.Check;
                    best.ShortSlotTag = "CHK";
                    best.PriceBig = UiText.T("Unique", "Уник");
                    best.PriceSub = UiText.T("Unverified name", "Имя не опознано");
                    best.Reason = "Unique '" + item.Title + "' not in official catalog (OCR noise) -> CHECK (no 400 API call)";
                    best.FriendlyTip = UiText.T("Unique name had OCR noise ('" + item.Title + "') - re-hover and press F2.", "Шум OCR в названии уника ('" + item.Title + "') — наведи точнее и повтори F2.");
                    return best;
                }
                if (tradeService != null && config != null && config.Pricing != null && config.Pricing.LookupUniquePricesLive && !string.IsNullOrEmpty(item.Title)) {
                    double strictTol = statMatrix != null ? statMatrix.RollMatchTolerance : 0.90;
                    double relaxTol = statMatrix != null ? statMatrix.RelaxedTolerance : 0.80;
                    var uSnap = tradeService.LookupRollMatchedUniquePrice(item, matrix, league, strictTol, relaxTol);
                    if (uSnap != null && uSnap.Samples.Count > 0) {
                        double fairChaos = uSnap.MedianPriceChaos > 0 ? uSnap.MedianPriceChaos : uSnap.FloorPriceChaos;
                        string prefix = uSnap.IsAboveMarketRoll ? ">" : "~";
                        string rollTag = uSnap.IsRollMatched
                            ? (uSnap.IsAboveMarketRoll ? "HIGH-ROLL!" : string.Format("ROLL {0}m", uSnap.MatchedFilterCount))
                            : (uSnap.IsAboveMarketRoll ? "HIGH-ROLL >FLOOR" : "FLOOR");
                        string floorCmp = (!string.IsNullOrEmpty(uSnap.BaseFloorText) && uSnap.IsRollMatched)
                            ? (" vs floor " + uSnap.BaseFloorText)
                            : "";

                        best.PriceHint = string.Format("{0}{1:0.##} {2} ({3:0.#}c)", prefix, uSnap.MedianPrice, uSnap.Currency, fairChaos);
                        best.PriceBig = FormatBigPrice(prefix, uSnap.MedianPrice, uSnap.Currency);
                        best.PriceSub = !string.IsNullOrEmpty(uSnap.BaseFloorText) && uSnap.IsRollMatched
                            ? string.Format(UiText.T("~{0:0.#}c • floor: {1}", "~{0:0.#}c • низ: {1}"), fairChaos, uSnap.BaseFloorText)
                            : string.Format(UiText.T("~{0:0.#}c • {1} lots", "~{0:0.#}c • {1} лотов"), fairChaos, uSnap.TotalListings);

                        if (fairChaos >= minPriceChaos) {
                            best.Verdict = EvalVerdict.SellNow;
                            best.ShortSlotTag = FormatShortSlotPrice(uSnap.MedianPrice, uSnap.Currency);
                            best.Reason = string.Format("Unique {0} [{1}, {2}]: {3}{4}",
                                item.Title, rollTag, matrix.Grade + "-Tier", best.PriceHint, floorCmp);
                            best.FriendlyTip = uSnap.IsRollMatched
                                ? string.Format(UiText.T("Roll-matched unique ({0}-Tier) - don't undercut at base floor.", "Уник с учётом твоих роллов ({0}-Tier) — не отдавай по низу рынка!"), matrix.Grade)
                                : (uSnap.IsAboveMarketRoll
                                    ? UiText.T("High-roll unique - check exact rolls before selling, may be worth more.", "Сильный ролл уника — проверь точные статы перед продажей, может стоить дороже!")
                                    : UiText.T("Liquid unique above min threshold - ready to list.", "Ликвидный уник дороже порога — можно выставлять на продажу"));
                        } else {
                            best.Verdict = EvalVerdict.Junk;
                            best.ShortSlotTag = "";
                            best.PriceBig = string.Format("{0:0.##}c", fairChaos);
                            best.PriceSub = UiText.T("< " + minPriceLabel + " • junk", "< " + minPriceLabel + " • мусор");
                            best.Reason = string.Format("Unique {0} [{1}]: {2:0.##}c < {3} ({4:0.##}c) -> JUNK",
                                item.Title, rollTag, fairChaos, minPriceLabel, minPriceChaos);
                            best.JunkReview = string.Format(UiText.T("Below min price ({0:0.##}c < {1}) - cheap unique", "Рынок ниже порога ({0:0.##}c < {1}) — дешёвый уник"), fairChaos, minPriceLabel);
                            best.FriendlyTip = best.JunkReview;
                        }
                        return best;
                    }
                    if (uSnap != null && uSnap.CooldownSec > 0) {
                        best.Verdict = EvalVerdict.Check;
                        best.ShortSlotTag = "CHK";
                        best.PriceBig = matrix.Grade + "-Tier";
                        best.PriceSub = string.Format(UiText.T("API cooldown {0}s", "API пауза {0}с"), uSnap.CooldownSec);
                        best.Reason = "Unique " + item.Title + " [API cooldown " + uSnap.CooldownSec + "s, " + matrix.ToShortBreakdown() + "] -> CHECK";
                        best.FriendlyTip = string.Format(UiText.T("Trade API on cooldown ({0}s) - retry in a few seconds.", "Trade API на паузе ({0}с) — без зависаний. Повтори через пару секунд"), uSnap.CooldownSec);
                        return best;
                    }
                }
                best.Verdict = EvalVerdict.Check;
                best.ShortSlotTag = "CHK";
                best.PriceBig = UiText.T("Unique", "Уник");
                best.PriceSub = matrix.Grade + "-Tier";
                best.Reason = "Unique " + item.Title + " [" + matrix.ToShortBreakdown() + "] -> CHECK";
                best.FriendlyTip = UiText.T("No exact trade listings found - check this unique manually.", "Не нашлось точных лотов на трейде — проверь уник вручную");
                return best;
            }

            // 0B. Waystones (Maps) offline evaluation (0 API calls on F2/Alt+D; Alt+W queries official PoE2 map_filters!)
            if (string.Equals(item.Category, "WAYSTONE", StringComparison.OrdinalIgnoreCase)) {
                return EvaluateWaystone(item, best);
            }

            // 0C. Precursor Tablets (all 8 base types, Normal/Magic/Rare; Unique Tablets already handled in block 0 with uses remaining!)
            if (string.Equals(item.Category, "TABLET", StringComparison.OrdinalIgnoreCase)) {
                return EvaluateTablet(item, matrix, best);
            }

            // 1. Evaluate against configured Trade Rules (only rules with live price >= minPriceChaos)
            bool hadCheapRuleMatch = false;
            double cheapRuleChaos = 0;

            foreach (var rule in rules) {
                if (!CategoryMatches(item.Category, rule.CategoryOption)) continue;

                int matched = 0;
                int total = rule.Filters.Count;
                var details = new List<string>();

                foreach (var f in rule.Filters) {
                    double val;
                    string line;
                    if (TryMatchStatFilter(f, item.ModLines, out val, out line)) {
                        matched++;
                        details.Add(string.Format("{0} ({1:0.#})", f.TemplateText, val));
                    }
                }

                bool priceMeetsMinChaos = true;
                if (rule.Snapshot != null && rule.Snapshot.Samples.Count > 0) {
                    if (rule.Snapshot.FloorPriceChaos < minPriceChaos) {
                        priceMeetsMinChaos = false;
                    }
                }

                if (!priceMeetsMinChaos) {
                    if (total > 0 && matched == total) {
                        hadCheapRuleMatch = true;
                        cheapRuleChaos = rule.Snapshot.FloorPriceChaos;
                    }
                    continue;
                }

                EvalVerdict v = EvalVerdict.Junk;
                if (total > 0 && matched == total) {
                    v = EvalVerdict.SellNow;
                } else if (matched >= rule.MinMatchedForCheck) {
                    v = EvalVerdict.Check;
                }

                if (string.IsNullOrEmpty(best.MatchedRuleName) ||
                    (int)v > (int)best.Verdict ||
                    (v == best.Verdict && matched > best.MatchedFilterCount)) {
                    best.Verdict = v;
                    best.MatchedRuleName = rule.Name;
                    best.MatchedFilterCount = matched;
                    best.TotalFilterCount = total;
                    best.MatchedDetails = details;
                    if (rule.Snapshot != null && rule.Snapshot.Samples.Count > 0) {
                        best.PriceHint = string.Format("~{0:0.##}-{1:0.##} {2} (med {3:0.#}c)",
                            rule.Snapshot.FloorPrice, rule.Snapshot.MedianPrice, rule.Snapshot.Currency, rule.Snapshot.MedianPriceChaos);
                        best.PriceBig = FormatBigPrice("~", rule.Snapshot.MedianPrice, rule.Snapshot.Currency);
                        best.PriceSub = string.Format(UiText.T("min {0:0.##} {1} • {2} lots", "мин {0:0.##} {1} • {2} лотов"), rule.Snapshot.FloorPrice, rule.Snapshot.Currency, rule.Snapshot.TotalListings);
                        best.ShortSlotTag = FormatShortSlotPrice(rule.Snapshot.MedianPrice, rule.Snapshot.Currency);
                    }
                    if (v == EvalVerdict.SellNow) {
                        best.Reason = string.Format("Rule {0}/{1} [{2}] | {3}", matched, total, matrix.Grade + "-Tier", best.PriceHint);
                        best.FriendlyTip = string.Format(UiText.T("Exact match for your trade filter ({0}/{1}) - ready to sell.", "Полное совпадение с твоим фильтром ({0}/{1}) — продавай!"), matched, total);
                    } else if (v == EvalVerdict.Check) {
                        best.ShortSlotTag = matched + "/" + total;
                        best.PriceBig = matched + "/" + total + UiText.T(" stats", " стат");
                        best.PriceSub = matrix.Grade + "-Tier (" + Math.Round(matrix.TotalScore) + " pts)";
                        best.Reason = string.Format("Partial rule {0}/{1} [{2}]", matched, total, matrix.ToShortBreakdown());
                        best.FriendlyTip = string.Format(UiText.T("Matched {0} of {1} filter stats - worth price checking.", "Совпало {0} из {1} статов фильтра — стоит проверить цену"), matched, total);
                    }
                }
            }

            if (best.Verdict == EvalVerdict.SellNow) {
                return best;
            }

            if (hadCheapRuleMatch) {
                best.Verdict = EvalVerdict.Junk;
                best.ShortSlotTag = "";
                best.PriceBig = string.Format("{0:0.##}c", cheapRuleChaos);
                best.PriceSub = UiText.T("< " + minPriceLabel + " • junk", "< " + minPriceLabel + " • мусор");
                best.Reason = string.Format("Price {0:0.##}c < {1} ({2:0.##}c) min -> JUNK", cheapRuleChaos, minPriceLabel, minPriceChaos);
                best.JunkReview = string.Format(UiText.T("Matched filter, but market {0:0.##}c < {1}", "Совпал с фильтром, но рынок {0:0.##}c < {1}"), cheapRuleChaos, minPriceLabel);
                best.FriendlyTip = best.JunkReview;
                return best;
            }

            // 2. STRICT Crafting Base Gate (ONLY modifiable Normal/Magic items with open affix capacity!):
            if ((item.Rarity == ItemRarity.Normal || item.Rarity == ItemRarity.Magic) &&
                config != null && config.Crafting != null && config.Crafting.Enabled) {

                bool cannotModify = item.IsCorrupted || item.IsMirrored;
                bool tooManyModsForBase = (item.Rarity == ItemRarity.Normal && item.ModLines.Count > 2) ||
                                          (item.Rarity == ItemRarity.Magic && item.ModLines.Count > 3);

                if (cannotModify) {
                    best.Verdict = EvalVerdict.Junk;
                    best.ShortSlotTag = "";
                    best.PriceBig = UiText.T("Locked", "Нельзя");
                    best.PriceSub = item.IsCorrupted ? "Corrupted" : "Mirrored";
                    best.Reason = (item.IsCorrupted ? "Corrupted" : "Mirrored") + " base (cannot craft) -> JUNK";
                    best.JunkReview = item.IsCorrupted
                        ? UiText.T("Corrupted base - cannot be crafted, stats below market", "Corrupted база — нельзя докрафтить, статы ниже рынка")
                        : UiText.T("Mirrored base - cannot be crafted", "Mirrored база — нельзя докрафтить");
                    best.FriendlyTip = best.JunkReview;
                    return best;
                }
                if (tooManyModsForBase) {
                    item.Rarity = ItemRarity.Rare;
                } else {
                    string cat = (item.Category ?? "").ToUpperInvariant();
                    bool isEquip = EquipCategories.Contains(cat);
                    bool isJewelry = JewelryCategories.Contains(cat);
                    bool isHighValBase = false;
                    if (config.Crafting.HighValueBases != null && !string.IsNullOrEmpty(item.BaseType)) {
                        foreach (string b in config.Crafting.HighValueBases) {
                            if (item.BaseType.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0) {
                                isHighValBase = true;
                                break;
                            }
                        }
                    }

                    // STRICT separation of ItemLevel (affix tier capacity) vs RequiresLevel (equip requirement):
                    // When ItemLevel is known, ALWAYS decide by ItemLevel — NEVER confuse with RequiresLevel!
                    // Only fall back to RequiresLevel when ItemLevel was not captured (no Alt-Inspect / no clipboard).
                    bool isJewel = (cat == "JEWEL");
                    int minIlvl = isEquip ? config.Crafting.MinItemLevelEquip : config.Crafting.MinItemLevelJewelry;
                    int minReq = isEquip ? config.Crafting.MinRequiresLevelEquip : config.Crafting.MinRequiresLevelJewelry;

                    bool goodEquipLevel = isEquip && (
                        item.ItemLevel.HasValue
                            ? item.ItemLevel.Value >= config.Crafting.MinItemLevelEquip
                            : (item.RequiresLevel.HasValue && item.RequiresLevel.Value >= config.Crafting.MinRequiresLevelEquip)
                    );

                    bool goodJewel = isJewel && (
                        item.ItemLevel.HasValue
                            ? item.ItemLevel.Value >= config.Crafting.MinItemLevelJewelry
                            : (item.Rarity == ItemRarity.Magic || item.Rarity == ItemRarity.Normal) // PoE2 Jewels hide iLvl unless Alt is held
                    );

                    bool goodJewelryLevel = isJewelry && !isJewel && (
                        item.ItemLevel.HasValue
                            ? item.ItemLevel.Value >= config.Crafting.MinItemLevelJewelry
                            : (item.RequiresLevel.HasValue && item.RequiresLevel.Value >= config.Crafting.MinRequiresLevelJewelry && (isHighValBase || usefulCount >= 1))
                    );

                    if (goodEquipLevel || goodJewel || goodJewelryLevel) {
                        best.Verdict = EvalVerdict.Craft;
                        best.ShortSlotTag = "CRFT";
                        string lvlTxt = item.ItemLevel.HasValue
                            ? ("iLvl " + item.ItemLevel.Value)
                            : (item.RequiresLevel.HasValue ? ("Req " + item.RequiresLevel.Value) : (isJewel ? "Jewel (Alt=iLvl)" : UiText.T("top base", "топ база")));
                        best.PriceBig = UiText.T("CRAFT", "КРАФТ");
                        best.PriceSub = item.Rarity + " • " + lvlTxt;
                        best.Reason = string.Format("Craftable {0} {1} ({2}, {3}m) -> CRAFT", item.Rarity, cat, lvlTxt, item.ModLines.Count);
                        best.FriendlyTip = isHighValBase
                            ? string.Format(UiText.T("High-value {0} base ({1}) - strong crafting target.", "Топ-база {0} ({1}) — отличный вариант для докрафта!"), item.Rarity, lvlTxt)
                            : string.Format(UiText.T("Clean {0} base ({1}) - worth crafting.", "Чистая {0} база ({1}) — стоит докрафтить!"), item.Rarity, lvlTxt);
                        return best;
                    }

                    best.Verdict = EvalVerdict.Junk;
                    best.ShortSlotTag = "";
                    best.PriceBig = UiText.T("Junk", "Мусор");
                    if (isEquip || isJewelry) {
                        if (item.ItemLevel.HasValue) {
                            best.PriceSub = string.Format("{0} • iLvl {1} < {2}", item.Rarity, item.ItemLevel.Value, minIlvl);
                            best.Reason = string.Format("{0} {1} low iLvl ({2} < {3}) -> JUNK", item.Rarity, cat, item.ItemLevel.Value, minIlvl);
                            best.JunkReview = string.Format(UiText.T("Low iLvl ({0} < {1}) - cannot roll top T1 mods for crafting", "Низкий iLvl ({0} < {1}) — не тянет T1 роллы под крафт"), item.ItemLevel.Value, minIlvl);
                        } else if (item.RequiresLevel.HasValue) {
                            best.PriceSub = string.Format("{0} • Req {1} < {2}", item.Rarity, item.RequiresLevel.Value, minReq);
                            best.Reason = string.Format("{0} {1} low Req ({2} < {3}, no iLvl) -> JUNK", item.Rarity, cat, item.RequiresLevel.Value, minReq);
                            best.JunkReview = string.Format(UiText.T("Low level (Req {0} < {1}, iLvl unreadable) - skip crafting", "Низкий уровень (Req {0} < {1}, iLvl не считан) — не под крафт"), item.RequiresLevel.Value, minReq);
                        } else {
                            best.PriceSub = item.Rarity + UiText.T(" • no iLvl", " • нет iLvl");
                            best.Reason = string.Format("{0} {1} missing iLvl -> JUNK", item.Rarity, cat);
                            best.JunkReview = UiText.T("Could not read base iLvl - unverified for crafting", "Не удалось считать iLvl базы — не подтверждено под крафт");
                        }
                    } else {
                        best.PriceSub = item.Rarity + UiText.T(" • non-craft", " • не база");
                        best.Reason = string.Format("{0} {1} non-craftable category -> JUNK", item.Rarity, cat);
                        best.JunkReview = string.Format(UiText.T("Category {0} is not a crafting base", "Категория {0} не крафтится как база"), cat);
                    }
                    best.FriendlyTip = best.JunkReview;
                    return best;
                }
            }

            // 3. Rare item evaluation via Stat Matrix (100% instant offline like Exiled Exchange 2 — 0 auto Trade API calls on F2!)
            //    Live Trade API is queried ONLY when the user explicitly presses Alt+W / Alt+E!
            if (item.Rarity == ItemRarity.Rare) {
                if (matrix.Grade == "S" || matrix.Grade == "A") {
                    best.Verdict = EvalVerdict.Check;
                    best.ShortSlotTag = matrix.Grade + ":CHK";
                    best.PriceBig = matrix.Grade + "-Tier";
                    best.PriceSub = string.Format("{0:0} pts • {1}×T1", matrix.TotalScore, matrix.T1Count);
                    best.Reason = string.Format("Strong Rare ({0}-Tier) {1} -> CHECK", matrix.Grade, matrix.ToShortBreakdown());
                    best.FriendlyTip = matrix.Grade == "S"
                        ? string.Format(UiText.T("Top-tier rare (S-Tier, {0:0} pts) - price check before listing.", "Топовая рарка (S-Tier, {0:0} pts) — проверь цену перед продажей"), matrix.TotalScore)
                        : string.Format(UiText.T("Strong rare (A-Tier, {0:0} pts) - worth price checking.", "Сильная рарка (A-Tier, {0:0} pts) — стоит проверить цену"), matrix.TotalScore);
                    return best;
                }

                bool marketGateRejected = (matrix.Grade == "JUNK" && matrix.PenaltyReasons != null && matrix.PenaltyReasons.Count > 0);
                bool strongPartialRule = (best.Verdict == EvalVerdict.Check && best.MatchedFilterCount >= 4);
                if (matrix.Grade == "B" || strongPartialRule || (best.Verdict == EvalVerdict.Check && !marketGateRejected)) {
                    best.Verdict = EvalVerdict.Check;
                    best.ShortSlotTag = "CHK";
                    best.PriceBig = "B-Tier";
                    best.PriceSub = string.Format(UiText.T("{0:0} pts • {1} useful", "{0:0} pts • {1} полезных"), matrix.TotalScore, usefulCount);
                    best.Reason = matrix.ToShortBreakdown() + " -> CHECK";
                    best.FriendlyTip = (matrix.PenaltyReasons.Count > 0)
                        ? (UiText.T("Mid rare (", "Средняя рарка (") + matrix.PenaltyReasons[0] + UiText.T(") - check manually", ") — проверь вручную"))
                        : UiText.T("Mid rare (2-3 useful stats) - check if resists or base are in demand.", "Средняя рарка (2-3 полезных стата) — стоит глянуть, если нужна база/резисты");
                    return best;
                }

                best.Verdict = EvalVerdict.Junk;
                best.ShortSlotTag = "";
                best.PriceBig = UiText.T("Junk", "Мусор");
                best.PriceSub = string.Format(UiText.T("{0:0} pts • {1} useful", "{0:0} pts • {1} полезных"), matrix.TotalScore, usefulCount);
                best.JunkReview = BuildRareJunkReview(item, matrix, usefulCount);
                best.Reason = string.Format("Rare {0}: {1:0}pts ({2} useful) [{3}] -> JUNK",
                    item.Category, matrix.TotalScore, usefulCount, best.JunkReview);
                best.FriendlyTip = best.JunkReview;
                return best;
            }

            if (string.IsNullOrEmpty(best.Reason)) {
                best.PriceBig = UiText.T("Junk", "Мусор");
                best.PriceSub = "< " + minPriceLabel;
                best.Reason = "Below threshold -> JUNK";
                best.JunkReview = UiText.T("Below min price threshold (" + minPriceLabel + ") - illiquid item", "Ниже порога (" + minPriceLabel + ") — неликвидный предмет");
                best.FriendlyTip = best.JunkReview;
            }
            return best;
        }

        private static string BuildRareJunkReview(ParsedItem item, MatrixAssessment matrix, int usefulCount) {
            var parts = new List<string>();
            if (matrix != null && matrix.PenaltyReasons != null && matrix.PenaltyReasons.Count > 0) {
                parts.Add(matrix.PenaltyReasons[0]);
                if (matrix.PenaltyReasons.Count > 1) parts.Add(matrix.PenaltyReasons[1]);
            }

            if (parts.Count == 0) {
                if (matrix == null || matrix.ScoredMods.Count == 0) {
                    if (matrix != null && matrix.DeadModsFound != null && matrix.DeadModsFound.Count > 0) {
                        parts.Add(string.Format(UiText.T("Only dead/weak mods ({0}), 0x T1", "Только мёртвые/слабые моды ({0} шт), 0×T1"), matrix.DeadModsFound.Count));
                    } else {
                        parts.Add(string.Format(UiText.T("0 valuable mods out of {0} lines - no market demand", "0 ценных модов из {0} строк — нет спроса на рынке"), item.ModLines.Count));
                    }
                } else {
                    var weakNames = new List<string>();
                    for (int i = 0; i < Math.Min(2, matrix.ScoredMods.Count); i++) {
                        weakNames.Add(matrix.ScoredMods[i].Tier + " " + matrix.ScoredMods[i].Name);
                    }
                    parts.Add(string.Format(UiText.T("Low score ({0:0} pts < 38): only {1}, no synergy", "Мало очков ({0:0} pts < 38): только {1}, нет синергии"),
                        matrix.TotalScore, string.Join(" + ", weakNames.ToArray())));
                }
            }

            if (item.IsCorrupted) parts.Add("Corrupted");
            else if (item.HasFracturedMod && item.HasDesecratedMod) parts.Add(UiText.T("Fractured+Abyss slots locked", "слоты Fractured+Abyss заняты"));

            return string.Join(" • ", parts.ToArray());
        }

        private static CellEvalResult EvaluateWaystone(ParsedItem item, CellEvalResult best) {
            int tier = item.WaystoneTier > 0 ? item.WaystoneTier : (item.MonsterLevel >= 65 ? item.MonsterLevel - 64 : 0);
            item.WaystoneTier = tier;

            var deadlyMods = new List<string>();
            if (item.MapRevives.HasValue && item.MapRevives.Value == 0) deadlyMods.Add("0 Revives");
            foreach (string ml in item.ModLines) {
                if (RxDeadlyMapMod.IsMatch(ml)) {
                    deadlyMods.Add(ml.Length > 34 ? ml.Substring(0, 34) + "..." : ml);
                    if (deadlyMods.Count >= 2) break;
                }
            }
            string dangerSuffix = deadlyMods.Count > 0 ? (" • ⚠ " + string.Join(", ", deadlyMods.ToArray())) : "";

            if (tier > 0 && tier <= 13) {
                best.Verdict = EvalVerdict.Junk;
                best.ShortSlotTag = "";
                best.PriceBig = "T" + tier;
                best.PriceSub = UiText.T("Low tier • junk", "Низкий тир • мусор");
                best.JunkReview = string.Format(UiText.T("Low Waystone tier (T{0} < T14) - below market demand", "Низкий тир карты (T{0} < T14) — неликвид"), tier);
                best.FriendlyTip = best.JunkReview;
                best.Reason = string.Format("Waystone T{0} < T14 -> JUNK", tier);
                return best;
            }

            // T16 (Corrupted T15 -> T16, Monster Level 80) always has strong baseline value!
            if (tier >= 16) {
                best.Verdict = EvalVerdict.Check;
                best.ShortSlotTag = "T16";
                best.PriceBig = "T" + tier;
                best.PriceSub = string.Format("IIR +{0}% • Pack +{1}%", item.MapItemRarity, item.MapPackSize);
                best.FriendlyTip = UiText.T("Valuable T16 Waystone - price check with Alt+W or run.", "Ценная T16 карта — проверь цену (Alt+W) или беги сам.") + dangerSuffix;
                best.Reason = string.Format("Waystone T{0} (IIR={1}% Pack={2}% Del={3}%) -> CHECK", tier, item.MapItemRarity, item.MapPackSize, item.MapDeliriumPct);
                return best;
            }

            // Clean T14-T15 Normal / Magic base -> CRAFT (alch / regal / exalt / instill)
            if ((item.Rarity == ItemRarity.Normal || item.Rarity == ItemRarity.Magic) && !item.IsCorrupted && !item.IsMirrored) {
                best.Verdict = EvalVerdict.Craft;
                best.ShortSlotTag = "T" + tier;
                best.PriceBig = UiText.T("CRAFT", "КРАФТ");
                best.PriceSub = string.Format("T{0} • {1}", tier, item.Rarity);
                best.FriendlyTip = string.Format(UiText.T("Clean T{0} {1} Waystone - craft with Alchemy/Exalts or Delirium.", "Чистая T{0} {1} карта — стоит закрафтить (Alch/Ex/Delirium)."), tier, item.Rarity) + dangerSuffix;
                best.Reason = string.Format("Craftable {0} Waystone T{1} -> CRAFT", item.Rarity, tier);
                return best;
            }

            // T14-T15 Rare (or Corrupted) -> Juice Score
            double juice = item.MapItemRarity * 1.0
                         + item.MapPackSize * 1.8
                         + item.MapMonsterRarity * 0.6
                         + item.MapMonsterEffectiveness * 0.8
                         + item.MapWaystoneDropChance * 0.25
                         + item.MapDeliriumPct * 1.2;

            bool highJuice = (tier >= 15 && (juice >= 80 || item.MapItemRarity >= 60 || item.MapPackSize >= 25 || item.MapDeliriumPct >= 20))
                          || (tier == 14 && (juice >= 115 || item.MapDeliriumPct >= 30));

            if (highJuice) {
                string grade = juice >= 140 ? "S" : (juice >= 105 ? "A" : "B");
                best.Verdict = EvalVerdict.Check;
                best.ShortSlotTag = "T" + tier + ":" + grade;
                best.PriceBig = "T" + tier + " (" + grade + ")";
                best.PriceSub = string.Format("IIR +{0}% • Pack +{1}%", item.MapItemRarity, item.MapPackSize);
                best.FriendlyTip = string.Format(UiText.T("Juicy T{0} Waystone (score {1:0}) - check price or run.", "Жирная T{0} карта (сок {1:0}) — проверь цену или беги."), tier, juice) + dangerSuffix;
                best.Reason = string.Format("Juicy Waystone T{0} (juice={1:0} IIR={2}% Pack={3}%) -> CHECK", tier, juice, item.MapItemRarity, item.MapPackSize);
                return best;
            }

            best.Verdict = EvalVerdict.Junk;
            best.ShortSlotTag = "";
            best.PriceBig = UiText.T("Junk", "Мусор");
            best.PriceSub = string.Format("T{0} • IIR +{1}%", tier, item.MapItemRarity);
            best.JunkReview = string.Format(UiText.T("Low-juice T{0} Waystone (IIR +{1}%, Pack +{2}%, MRar +{3}%)", "Слабая T{0} карта (IIR +{1}%, Pack +{2}%, MRar +{3}%)"),
                tier, item.MapItemRarity, item.MapPackSize, item.MapMonsterRarity) + dangerSuffix;
            best.FriendlyTip = best.JunkReview;
            best.Reason = string.Format("Low-juice Waystone T{0} (juice={1:0}) -> JUNK", tier, juice);
            return best;
        }

        private static CellEvalResult EvaluateTablet(ParsedItem item, MatrixAssessment matrix, CellEvalResult best) {
            int uses = item.TabletUsesRemaining.HasValue ? item.TabletUsesRemaining.Value : 0;
            string usesTxt = item.TabletUsesRemaining.HasValue
                ? string.Format(UiText.T("{0} uses", "{0} исп."), uses)
                : UiText.T("? uses", "? исп.");
            string tabName = !string.IsNullOrEmpty(item.BaseType) ? item.BaseType : "Tablet";

            // Normal (white) Tablet: craftable only with high remaining uses (>= 8)!
            if (item.Rarity == ItemRarity.Normal) {
                if (!item.IsCorrupted && !item.IsMirrored && (!item.TabletUsesRemaining.HasValue || uses >= 8)) {
                    best.Verdict = EvalVerdict.Craft;
                    best.ShortSlotTag = uses > 0 ? (uses + "u") : "CRFT";
                    best.PriceBig = UiText.T("CRAFT", "КРАФТ");
                    best.PriceSub = tabName + " • " + usesTxt;
                    best.FriendlyTip = string.Format(UiText.T("Clean {0} ({1}) - worth rolling for Quant/Rarity/mechanic mods.", "Чистая {0} ({1}) — стоит роллить под Quant/Rarity/моды механики."), tabName, usesTxt);
                    best.Reason = string.Format("Craftable Normal {0} ({1} uses) -> CRAFT", tabName, uses);
                    return best;
                }
                best.Verdict = EvalVerdict.Junk;
                best.ShortSlotTag = "";
                best.PriceBig = UiText.T("Junk", "Мусор");
                best.PriceSub = tabName + " • " + usesTxt;
                best.JunkReview = item.IsCorrupted
                    ? UiText.T("Corrupted Normal Tablet - cannot craft", "Corrupted табличка — нельзя закрафтить")
                    : string.Format(UiText.T("Low uses ({0}/10) - Tablet value drops sharply with fewer uses", "Мало зарядов ({0}/10) — цена таблички кратно падает"), uses);
                best.FriendlyTip = best.JunkReview;
                best.Reason = string.Format("Normal {0} low uses ({1}) -> JUNK", tabName, uses);
                return best;
            }

            // Magic / Rare Tablet: StatMatrix ALREADY applies steep uses-remaining decay!
            if (matrix.Grade == "S" || matrix.Grade == "A" || matrix.Grade == "B") {
                best.Verdict = EvalVerdict.Check;
                best.ShortSlotTag = uses > 0 ? (matrix.Grade + ":" + uses + "u") : (matrix.Grade + ":CHK");
                best.PriceBig = matrix.Grade + "-Tier";
                best.PriceSub = string.Format("{0:0} pts • {1}", matrix.TotalScore, usesTxt);
                best.FriendlyTip = string.Format(UiText.T("{0} ({1}-Tier, {2}) - press Alt+W to price check at {2}.", "{0} ({1}-Tier, {2}) — жми Alt+W для прайсчека с учётом зарядов."), tabName, matrix.Grade, usesTxt);
                best.Reason = string.Format("Valuable {0} ({1}-Tier, {2} uses) {3} -> CHECK", tabName, matrix.Grade, uses, matrix.ToShortBreakdown());
                return best;
            }

            // Clean Magic Tablet with high uses (>= 8) and open affix room -> CRAFT (worth regaling/reforging)
            if (item.Rarity == ItemRarity.Magic && !item.IsCorrupted && !item.IsMirrored && (!item.TabletUsesRemaining.HasValue || uses >= 8)) {
                best.Verdict = EvalVerdict.Craft;
                best.ShortSlotTag = uses > 0 ? (uses + "u") : "CRFT";
                best.PriceBig = UiText.T("CRAFT", "КРАФТ");
                best.PriceSub = tabName + " • " + usesTxt;
                best.FriendlyTip = string.Format(UiText.T("High-charge Magic {0} ({1}) - augment/regal or reforge 3-to-1.", "Полная Magic {0} ({1}) — можно докрафтить (Aug/Regal) или перековать 3-в-1."), tabName, usesTxt);
                best.Reason = string.Format("High-use Magic {0} ({1} uses) -> CRAFT", tabName, uses);
                return best;
            }

            best.Verdict = EvalVerdict.Junk;
            best.ShortSlotTag = "";
            best.PriceBig = UiText.T("Junk", "Мусор");
            best.PriceSub = string.Format("{0:0} pts • {1}", matrix.TotalScore, usesTxt);
            best.JunkReview = BuildRareJunkReview(item, matrix, best.UsefulModCount);
            best.FriendlyTip = best.JunkReview;
            best.Reason = string.Format("Tablet {0} ({1} uses, {2:0}pts): [{3}] -> JUNK", tabName, uses, matrix.TotalScore, best.JunkReview);
            return best;
        }
    }
}
