using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Poe2LootCompanion {
    public class StatTierDef {
        public string Tier { get; set; }
        public double Min { get; set; }
        public double Weight { get; set; }
    }

    public class StatMatrixEntry {
        public string Name { get; set; }
        public string TradeStatId { get; set; }
        public string RegexPattern { get; set; }
        public string RegexRuPattern { get; set; }
        public bool IsRange { get; set; }
        public bool ExactRoll { get; set; }
        public bool IsBoolean { get; set; }
        public string Archetype { get; set; }
        public double MinPdpsGate { get; set; }
        public HashSet<string> Slots { get; set; }
        public Dictionary<string, double> SlotMultipliers { get; set; }
        public Dictionary<string, List<StatTierDef>> SlotTiers { get; set; }
        public List<StatTierDef> Tiers { get; set; }
        public Regex CompiledRegex { get; set; }
        public Regex CompiledRegexRu { get; set; }

        public StatMatrixEntry() {
            Archetype = "utility";
            Slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            SlotMultipliers = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            SlotTiers = new Dictionary<string, List<StatTierDef>>(StringComparer.OrdinalIgnoreCase);
            Tiers = new List<StatTierDef>();
        }
    }

    public class ScoredMod {
        public string Name { get; set; }
        public string TradeStatId { get; set; }
        public string Tier { get; set; }
        public string Archetype { get; set; }
        public double RolledValue { get; set; }
        public double Weight { get; set; }
        public bool ExactRoll { get; set; }
        public bool IsBoolean { get; set; }
        public string RawLine { get; set; }
    }

    public class MatrixAssessment {
        public double TotalScore { get; set; }
        public string Grade { get; set; }
        public int T1Count { get; set; }
        public int T2Count { get; set; }
        public int T3Count { get; set; }
        public double PseudoTotalEleRes { get; set; }
        public double PseudoTotalChaosRes { get; set; }
        public double PseudoTotalLife { get; set; }
        public double PseudoTotalAttributes { get; set; }
        public List<ScoredMod> ScoredMods { get; set; }
        public List<string> PenaltyReasons { get; set; }
        public List<string> DeadModsFound { get; set; }
        public bool HasSynergyBonus { get; set; }
        public bool HasSplitIdentity { get; set; }

        public MatrixAssessment() {
            ScoredMods = new List<ScoredMod>();
            PenaltyReasons = new List<string>();
            DeadModsFound = new List<string>();
            Grade = "JUNK";
        }

        public string ToShortBreakdown() {
            var parts = new List<string>();
            for (int i = 0; i < Math.Min(4, ScoredMods.Count); i++) {
                var m = ScoredMods[i];
                if (m.IsBoolean) parts.Add(string.Format("{0}:{1}", m.Tier, m.Name));
                else parts.Add(string.Format("{0}:{1}({2:0.#})", m.Tier, m.Name, m.RolledValue));
            }
            string syn = HasSynergyBonus ? "+SYN" : (HasSplitIdentity ? "-SPLIT" : "");
            return string.Format("Grade {0} ({1:0}pts{2}) [{3}]",
                Grade, TotalScore, syn, string.Join(", ", parts.ToArray()));
        }
    }

    public class StatMatrix {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public string League { get; set; }
        public string Patch { get; set; }
        public string UpdatedAt { get; set; }
        public double RollMatchTolerance { get; set; }
        public double RelaxedTolerance { get; set; }
        public double LivePriceRareMinScore { get; set; }
        public double CheckMinScore { get; set; }
        public double STierMinScore { get; set; }
        public List<Regex> DeadModPatterns { get; set; }
        public List<StatMatrixEntry> Entries { get; set; }

        public StatMatrix() {
            League = "Conquerors of Wraeclast";
            Patch = "1.0";
            UpdatedAt = "";
            RollMatchTolerance = 0.90;
            RelaxedTolerance = 0.80;
            LivePriceRareMinScore = 65;
            CheckMinScore = 38;
            STierMinScore = 95;
            DeadModPatterns = new List<Regex>();
            Entries = new List<StatMatrixEntry>();
        }

        public static string ReadEmbeddedResource(string resourceName) {
            try {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream(resourceName)) {
                    if (stream == null) return null;
                    using (var sr = new StreamReader(stream, Encoding.UTF8)) {
                        return sr.ReadToEnd();
                    }
                }
            } catch {
                return null;
            }
        }

        public static StatMatrix Load(string path) {
            var m = new StatMatrix();
            string raw = null;
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) {
                raw = File.ReadAllText(path, Encoding.UTF8);
            } else {
                raw = ReadEmbeddedResource("stat_matrix.json");
            }
            if (string.IsNullOrEmpty(raw)) return m;
            var root = Json.DeserializeObject(raw) as Dictionary<string, object>;
            if (root == null) return m;

            if (root.ContainsKey("league")) m.League = Convert.ToString(root["league"]);
            if (root.ContainsKey("patch")) m.Patch = Convert.ToString(root["patch"]);
            if (root.ContainsKey("updatedAt")) m.UpdatedAt = Convert.ToString(root["updatedAt"]);
            if (root.ContainsKey("rollMatchTolerance")) m.RollMatchTolerance = Convert.ToDouble(root["rollMatchTolerance"]);
            if (root.ContainsKey("relaxedTolerance")) m.RelaxedTolerance = Convert.ToDouble(root["relaxedTolerance"]);
            if (root.ContainsKey("livePriceRareMinScore")) m.LivePriceRareMinScore = Convert.ToDouble(root["livePriceRareMinScore"]);
            if (root.ContainsKey("checkMinScore")) m.CheckMinScore = Convert.ToDouble(root["checkMinScore"]);
            if (root.ContainsKey("sTierMinScore")) m.STierMinScore = Convert.ToDouble(root["sTierMinScore"]);

            if (root.ContainsKey("deadModPatterns")) {
                var dArr = root["deadModPatterns"] as object[];
                if (dArr != null) {
                    foreach (object pat in dArr) {
                        string p = Convert.ToString(pat);
                        if (!string.IsNullOrEmpty(p)) {
                            m.DeadModPatterns.Add(new Regex(p, RegexOptions.IgnoreCase | RegexOptions.Compiled));
                        }
                    }
                }
            }

            if (root.ContainsKey("stats")) {
                var arr = root["stats"] as object[];
                if (arr != null) {
                    foreach (object obj in arr) {
                        var d = obj as Dictionary<string, object>;
                        if (d == null) continue;
                        var e = new StatMatrixEntry {
                            Name = d.ContainsKey("name") ? Convert.ToString(d["name"]) : "",
                            TradeStatId = d.ContainsKey("tradeStatId") ? Convert.ToString(d["tradeStatId"]) : "",
                            RegexPattern = d.ContainsKey("regex") ? Convert.ToString(d["regex"]) : "",
                            RegexRuPattern = d.ContainsKey("regexRu") ? Convert.ToString(d["regexRu"]) : "",
                            IsRange = d.ContainsKey("isRange") && Convert.ToBoolean(d["isRange"]),
                            ExactRoll = d.ContainsKey("exactRoll") && Convert.ToBoolean(d["exactRoll"]),
                            IsBoolean = d.ContainsKey("isBoolean") && Convert.ToBoolean(d["isBoolean"]),
                            Archetype = d.ContainsKey("archetype") ? Convert.ToString(d["archetype"]) : "utility",
                            MinPdpsGate = d.ContainsKey("minPdpsGate") ? Convert.ToDouble(d["minPdpsGate"]) : 0.0
                        };
                        if (!string.IsNullOrEmpty(e.RegexPattern)) {
                            e.CompiledRegex = new Regex(e.RegexPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
                        }
                        if (!string.IsNullOrEmpty(e.RegexRuPattern)) {
                            e.CompiledRegexRu = new Regex(e.RegexRuPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
                        }
                        if (d.ContainsKey("slots")) {
                            var sArr = d["slots"] as object[];
                            if (sArr != null) {
                                foreach (object sObj in sArr) {
                                    string sl = Convert.ToString(sObj);
                                    if (!string.IsNullOrEmpty(sl)) e.Slots.Add(sl.ToUpperInvariant());
                                }
                            }
                        }
                        if (d.ContainsKey("slotMultipliers")) {
                            var smDict = d["slotMultipliers"] as Dictionary<string, object>;
                            if (smDict != null) {
                                foreach (var kv in smDict) {
                                    e.SlotMultipliers[kv.Key.ToUpperInvariant()] = Convert.ToDouble(kv.Value);
                                }
                            }
                        }
                        if (d.ContainsKey("slotTiers")) {
                            var stDict = d["slotTiers"] as Dictionary<string, object>;
                            if (stDict != null) {
                                foreach (var kv in stDict) {
                                    var tList = ParseTierList(kv.Value as object[]);
                                    if (tList.Count > 0) e.SlotTiers[kv.Key.ToUpperInvariant()] = tList;
                                }
                            }
                        }
                        if (d.ContainsKey("tiers")) {
                            e.Tiers.AddRange(ParseTierList(d["tiers"] as object[]));
                        }
                        m.Entries.Add(e);
                    }
                }
            }
            return m;
        }

        private static List<StatTierDef> ParseTierList(object[] arr) {
            var list = new List<StatTierDef>();
            if (arr == null) return list;
            foreach (object tObj in arr) {
                var td = tObj as Dictionary<string, object>;
                if (td == null) continue;
                list.Add(new StatTierDef {
                    Tier = Convert.ToString(td["tier"]),
                    Min = td.ContainsKey("min") ? Convert.ToDouble(td["min"]) : 0.0,
                    Weight = Convert.ToDouble(td["weight"])
                });
            }
            return list;
        }

        private static bool IsWeapon2HAttack(string cat) {
            return cat == "TWO HAND SWORD" || cat == "TWO HAND MACE" || cat == "TWO HAND AXE" ||
                   cat == "BOW" || cat == "CROSSBOW" || cat == "TALISMAN" || cat == "QUARTERSTAFF" || cat == "WARSTAFF";
        }

        private static bool IsWeapon1HAttack(string cat) {
            return cat == "ONE HAND SWORD" || cat == "ONE HAND MACE" || cat == "ONE HAND AXE" ||
                   cat == "SPEAR" || cat == "DAGGER" || cat == "CLAW" || cat == "FLAIL" ||
                   cat == "SWORD" || cat == "MACE" || cat == "AXE";
        }

        private static bool IsWeaponCaster(string cat) {
            return cat == "WAND" || cat == "STAFF" || cat == "SCEPTRE";
        }

        private bool IsDeadModLine(string line) {
            if (string.IsNullOrEmpty(line)) return false;
            foreach (var rx in DeadModPatterns) {
                if (rx.IsMatch(line)) return true;
            }
            return false;
        }

        private static List<StatTierDef> ResolveTiersForSlot(StatMatrixEntry entry, string cat) {
            if (entry.SlotTiers.Count > 0 && !string.IsNullOrEmpty(cat)) {
                if (entry.SlotTiers.ContainsKey(cat)) return entry.SlotTiers[cat];
                if (IsWeapon2HAttack(cat) && entry.SlotTiers.ContainsKey("WEAPON_2H")) return entry.SlotTiers["WEAPON_2H"];
                if (IsWeapon1HAttack(cat) && entry.SlotTiers.ContainsKey("WEAPON_1H")) return entry.SlotTiers["WEAPON_1H"];
            }
            return entry.Tiers;
        }

        public MatrixAssessment Assess(ParsedItem item) {
            var res = new MatrixAssessment();
            if (item == null || item.ModLines == null) return res;

            string cat = (item.Category ?? "").ToUpperInvariant();
            double effDps = item.TotalDpsQ20 > 0 ? item.TotalDpsQ20 : item.TotalDps;
            double effPdps = item.PhysicalDpsQ20 > 0 ? item.PhysicalDpsQ20 : item.PhysicalDps;

            // Combine explicit ModLines + Delirium EnchantLines (Allocates ...) for evaluation
            var evalLines = new List<string>(item.ModLines);
            if (item.EnchantLines != null && item.EnchantLines.Count > 0) {
                evalLines.AddRange(item.EnchantLines);
            }

            // Detect dead mods up front (used for safe extraGameT1 & JunkReview!)
            foreach (string l in item.ModLines) {
                if (IsDeadModLine(l)) res.DeadModsFound.Add(l);
            }

            var usedLines = new HashSet<int>();
            double attackScore = 0, casterScore = 0;
            double movementSpeedVal = 0;
            int flatAttackT1T2 = 0;
            int elePctT1T2 = 0;
            bool hasHighCastSpeed = false, hasHighAttackSpeed = false, hasManaOrRegen = false, hasT1LifeOrEs = false, hasT1ChaosRes = false, hasT1Rarity = false;
            bool hasAmuletAnchor = false, hasBloodforgedFreezeImmune = false, hasBeltMultiCharm = false;
            int maxSkillPlus = 0;
            double sceptreSpiritPct = 0;
            int sceptreAllyModCount = 0;

            foreach (var entry in Entries) {
                if (entry.CompiledRegex == null) continue;
                if (entry.Slots.Count > 0 && !string.IsNullOrEmpty(cat) && !entry.Slots.Contains(cat)) {
                    // Also allow group aliases WEAPON_2H / WEAPON_1H / ARMOUR_ANY
                    bool aliasOk = (entry.Slots.Contains("WEAPON_2H") && IsWeapon2HAttack(cat)) ||
                                   (entry.Slots.Contains("WEAPON_1H") && IsWeapon1HAttack(cat)) ||
                                   (entry.Slots.Contains("WEAPON_ALL") && (IsWeapon2HAttack(cat) || IsWeapon1HAttack(cat) || IsWeaponCaster(cat))) ||
                                   (entry.Slots.Contains("ARMOUR_ALL") && (cat == "BODY ARMOUR" || cat == "HELMET" || cat == "GLOVES" || cat == "BOOTS" || cat == "SHIELD" || cat == "BUCKLER" || cat == "FOCUS"));
                    if (!aliasOk) continue;
                }

                // Enforce MinPdpsGate for CoW Bloodforged 2H sword mods (so low-pDPS bricks aren't S-tier)
                if (entry.MinPdpsGate > 0 && IsWeapon2HAttack(cat) && effPdps > 0 && effPdps < entry.MinPdpsGate && effDps < entry.MinPdpsGate + 80) {
                    continue;
                }

                double slotMult = 1.0;
                if (!string.IsNullOrEmpty(cat) && entry.SlotMultipliers.ContainsKey(cat)) {
                    slotMult = entry.SlotMultipliers[cat];
                    if (slotMult <= 0.001) continue;
                }

                var activeTiers = ResolveTiersForSlot(entry, cat);

                // Aggregate ALL lines matching the same StatMatrixEntry (e.g. Hybrid 69% + Pure 121% Physical Damage = 190%!)
                // exactly as PoE2 Trade API sums duplicate explicit/hybrid stats into one combined stat value.
                var matchedIndices = new List<int>();
                var matchedRawLines = new List<string>();
                double totalVal = 0.0;

                for (int i = 0; i < evalLines.Count; i++) {
                    if (usedLines.Contains(i)) continue;
                    string line = evalLines[i];
                    var m = entry.CompiledRegex != null ? entry.CompiledRegex.Match(line) : Match.Empty;
                    if (!m.Success && entry.CompiledRegexRu != null) {
                        m = entry.CompiledRegexRu.Match(line);
                    }
                    if (!m.Success) continue;

                    double val = 1.0;
                    if (!entry.IsBoolean) {
                        if (entry.IsRange && m.Groups.Count >= 3) {
                            double a, b;
                            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out a)) continue;
                            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out b)) continue;
                            val = (a + b) / 2.0;
                        } else if (m.Groups.Count >= 2) {
                            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out val)) continue;
                        } else {
                            continue;
                        }
                    }

                    matchedIndices.Add(i);
                    matchedRawLines.Add(line);
                    if (entry.IsBoolean) {
                        totalVal = 1.0;
                        break;
                    } else {
                        totalVal += val;
                    }
                }

                if (matchedIndices.Count == 0) continue;

                // Match best tier (ordered T1 -> T2 -> T3) on the SUMMED value
                StatTierDef matchedTier = null;
                foreach (var t in activeTiers) {
                    if (entry.IsBoolean || totalVal >= t.Min) {
                        matchedTier = t;
                        break;
                    }
                }

                // Track key gate signals even on T2/T3 rolls
                if (entry.TradeStatId == "explicit.stat_2250533757" && totalVal > movementSpeedVal) movementSpeedVal = totalVal;
                if (entry.Name.IndexOf("+Level of All", StringComparison.OrdinalIgnoreCase) >= 0 && (int)totalVal > maxSkillPlus) {
                    maxSkillPlus = (int)totalVal;
                    hasAmuletAnchor = true;
                }
                if (entry.TradeStatId == "explicit.stat_3981240776" && totalVal >= 35) hasAmuletAnchor = true;
                if (entry.TradeStatId == "explicit.stat_2482852589" && totalVal >= 35) hasAmuletAnchor = true;
                if ((entry.TradeStatId == "explicit.stat_3556824919" || entry.TradeStatId == "explicit.stat_2694482655") && totalVal >= 24) hasAmuletAnchor = true; // Critical Damage Bonus T2+
                if (entry.TradeStatId == "explicit.stat_1379411836" && totalVal >= 16) hasAmuletAnchor = true; // All Attributes T2+
                if (entry.TradeStatId == "explicit.stat_876831634") hasBloodforgedFreezeImmune = true;
                if ((entry.TradeStatId == "explicit.stat_2582079000" && totalVal >= 2) || entry.TradeStatId == "explicit.stat_554899692") {
                    hasBeltMultiCharm = true;
                }
                if (entry.TradeStatId == "explicit.stat_2891184298" && matchedTier != null && (matchedTier.Tier == "T1" || matchedTier.Tier == "T2")) hasHighCastSpeed = true;
                if (entry.TradeStatId == "explicit.stat_681332047" && matchedTier != null && (matchedTier.Tier == "T1" || matchedTier.Tier == "T2")) hasHighAttackSpeed = true;
                if (entry.TradeStatId == "explicit.stat_1050105434" || entry.TradeStatId == "explicit.stat_789117908") hasManaOrRegen = true;
                if (entry.TradeStatId == "explicit.stat_3984865854" && totalVal > sceptreSpiritPct) sceptreSpiritPct = totalVal;
                if (cat == "SCEPTRE" && matchedTier != null && entry.Name.IndexOf("Allies in Presence", StringComparison.OrdinalIgnoreCase) >= 0) {
                    sceptreAllyModCount++;
                }

                string combinedRaw = string.Join(" + ", matchedRawLines.ToArray());

                if (matchedTier != null) {
                    foreach (int idx in matchedIndices) usedLines.Add(idx);
                    double w = Math.Round(matchedTier.Weight * slotMult, 1);
                    res.ScoredMods.Add(new ScoredMod {
                        Name = entry.Name,
                        TradeStatId = entry.TradeStatId,
                        Tier = matchedTier.Tier,
                        Archetype = entry.Archetype,
                        RolledValue = totalVal,
                        Weight = w,
                        ExactRoll = entry.ExactRoll,
                        IsBoolean = entry.IsBoolean,
                        RawLine = combinedRaw
                    });
                    res.TotalScore += w;
                    if (matchedTier.Tier == "T1") res.T1Count++;
                    else if (matchedTier.Tier == "T2") res.T2Count++;
                    else res.T3Count++;

                    if (entry.Archetype == "attack" && w >= 15) attackScore += w;
                    else if (entry.Archetype == "caster" && w >= 15) casterScore += w;

                    if ((matchedTier.Tier == "T1" || matchedTier.Tier == "T2") &&
                        entry.Name.IndexOf("to Attacks", StringComparison.OrdinalIgnoreCase) >= 0) {
                        flatAttackT1T2++;
                    }
                    if ((matchedTier.Tier == "T1" || matchedTier.Tier == "T2") &&
                        (entry.TradeStatId == "explicit.stat_3962278098" ||
                         entry.TradeStatId == "explicit.stat_3291658075" ||
                         entry.TradeStatId == "explicit.stat_2231156303" ||
                         entry.TradeStatId == "explicit.stat_736967255" ||
                         entry.TradeStatId == "explicit.stat_3141070085" ||
                         entry.TradeStatId == "explicit.stat_387439868")) {
                        elePctT1T2++;
                    }
                    if (matchedTier.Tier == "T1") {
                        if (entry.TradeStatId == "explicit.stat_3299347043" || entry.TradeStatId == "explicit.stat_3489782002" || entry.TradeStatId == "explicit.stat_4052037485") hasT1LifeOrEs = true;
                        if (entry.TradeStatId == "explicit.stat_2923486259") hasT1ChaosRes = true;
                        if (entry.TradeStatId == "explicit.stat_3917489142") hasT1Rarity = true;
                    }
                    if (entry.Name.IndexOf("Bloodforged", StringComparison.OrdinalIgnoreCase) >= 0) hasAmuletAnchor = true;
                } else if (item.Rarity == ItemRarity.Unique && !string.IsNullOrEmpty(entry.TradeStatId)) {
                    foreach (int idx in matchedIndices) usedLines.Add(idx);
                    res.ScoredMods.Add(new ScoredMod {
                        Name = entry.Name,
                        TradeStatId = entry.TradeStatId,
                        Tier = "LOW",
                        Archetype = entry.Archetype,
                        RolledValue = totalVal,
                        Weight = 5,
                        ExactRoll = entry.ExactRoll,
                        IsBoolean = entry.IsBoolean,
                        RawLine = combinedRaw
                    });
                }
            }

            if (item.EnchantLines != null && item.EnchantLines.Count >= 2) hasAmuletAnchor = true;

            // Compute EE2-style PoE2 Pseudo Totals (pseudo_total_elemental_resistance, pseudo_total_life = Life + 2*Str)
            ComputePseudoTotals(item, res);

            // Weapon Q20 DPS bonus (calibrated per market_audit.md 1H vs 2H thresholds!)
            if (IsWeapon2HAttack(cat)) {
                if (effPdps >= 700 || effDps >= 800) { res.TotalScore += 44; res.T1Count++; }
                else if (effPdps >= 550 || effDps >= 650) { res.TotalScore += 22; res.T2Count++; }
            } else if (IsWeapon1HAttack(cat)) {
                if (effPdps >= 450 || effDps >= 520) { res.TotalScore += 44; res.T1Count++; }
                else if (effPdps >= 350 || effDps >= 420) { res.TotalScore += 22; res.T2Count++; }
            }

            // Slot-specific Q20 Defense bonuses (Body Armour / Helmet / Focus / Shield / Boots / Gloves)
            int qAr = item.ArmourQ20 > 0 ? item.ArmourQ20 : item.Armour;
            int qEv = item.EvasionQ20 > 0 ? item.EvasionQ20 : item.Evasion;
            int qEs = item.EnergyShieldQ20 > 0 ? item.EnergyShieldQ20 : item.EnergyShield;
            if (cat == "BODY ARMOUR") {
                if (qEs >= 750) res.TotalScore += 40;
                else if (qEs >= 550) res.TotalScore += 22;
                else if (qAr + qEv >= 2200) res.TotalScore += 28;
                else if (qAr + qEv >= 1600) res.TotalScore += 14;
            } else if (cat == "HELMET") {
                if (qEs >= 400) res.TotalScore += 38;
                else if (qEs >= 300) res.TotalScore += 20;
                else if (qAr + qEv >= 800) res.TotalScore += 18;
            } else if (cat == "FOCUS") {
                if (qEs >= 300) res.TotalScore += 36;
            } else if (cat == "SHIELD" || cat == "BUCKLER") {
                if (qAr >= 900 || qEs >= 300 || qEv >= 900) res.TotalScore += 24;
            } else if (cat == "BOOTS" || cat == "GLOVES") {
                if (qEs >= 220) res.TotalScore += 24;
            }

            // High pseudo total ele res bonus
            if (res.PseudoTotalEleRes >= 95) {
                res.TotalScore += 18;
            }

            // Safe Native PoE2 Alt-Inspect Tier Bonus (exclude Dead Mods so T1 Light Radius / Thorns / Life on Kill never inflate score!)
            int nonDeadGameT1 = Math.Max(0, item.GameTier1Count - res.DeadModsFound.Count);
            int extraGameT1 = Math.Max(0, nonDeadGameT1 - res.T1Count);
            int extraGameT2 = Math.Max(0, item.GameTier2Count - res.T2Count);
            double t1Bonus = (cat == "JEWEL") ? 20.0 : 12.0;
            double t2Bonus = (cat == "JEWEL") ? 10.0 : 6.0;
            if (extraGameT1 > 0) {
                res.TotalScore += extraGameT1 * t1Bonus;
                res.T1Count += extraGameT1;
            }
            if (extraGameT2 > 0) {
                res.TotalScore += extraGameT2 * t2Bonus;
                res.T2Count += extraGameT2;
            }

            // High roll percentile bonus from Alt-Inspect / Ctrl+Alt+C
            if (item.RollPercentileSamples >= 2 && item.AvgRollPercentile >= 80) {
                res.TotalScore += (item.Rarity == ItemRarity.Unique) ? 25 : 10;
            }

            // === MARKET DEMAND GATES & ANTI-PATTERNS (only on Rare items!) ===
            bool blockSTier = false;
            bool blockATier = false;

            if (item.Rarity == ItemRarity.Rare) {
                // 1) Split-Identity Penalty: true Attack vs Caster conflict on same item destroys trade value!
                if (attackScore > 0 && casterScore > 0 &&
                    (cat == "RING" || cat == "AMULET" || cat == "GLOVES" || IsWeapon2HAttack(cat) || IsWeapon1HAttack(cat) || IsWeaponCaster(cat))) {
                    res.HasSplitIdentity = true;
                    double smaller = Math.Min(attackScore, casterScore);
                    res.TotalScore = Math.Max(0, (res.TotalScore - smaller * 0.65) * 0.70);
                    blockSTier = true;
                    res.PenaltyReasons.Add(UiText.T("Split mods (Attack + Caster conflict)", "Split-моды (Attack + Caster несовместимы)"));
                }

                // 2) Ring synergy check across ALL archetypes equally (Attack / Ele% Stack / Caster / Defense+MF / Attributes — NO Cast Speed privilege!)
                bool ringHasRealSynergy =
                    (flatAttackT1T2 >= 2) ||
                    (elePctT1T2 >= 2) ||
                    (flatAttackT1T2 >= 1 && elePctT1T2 >= 1) ||
                    (flatAttackT1T2 >= 1 && (hasHighAttackSpeed || hasT1LifeOrEs) && res.PseudoTotalEleRes >= 60) ||
                    (hasHighCastSpeed && hasManaOrRegen && !res.HasSplitIdentity) ||
                    (hasT1LifeOrEs && res.PseudoTotalEleRes >= 90) ||
                    (hasT1LifeOrEs && (hasT1ChaosRes || hasT1Rarity) && res.PseudoTotalEleRes >= 55) ||
                    (res.PseudoTotalAttributes >= 50 && (hasT1LifeOrEs || hasT1Rarity || res.PseudoTotalEleRes >= 60));

                // Strong defensive/MF amulet combo also counts as a valid value driver
                if (cat == "AMULET" && hasT1LifeOrEs && res.PseudoTotalEleRes >= 90 && (hasT1Rarity || hasT1ChaosRes)) {
                    hasAmuletAnchor = true;
                }

                // Synergy multiplier APPLIED BEFORE hard slot gates so gates strictly cap the final score!
                bool allowSynergy = !res.HasSplitIdentity && (cat != "RING" || ringHasRealSynergy);
                if (allowSynergy && res.T1Count >= 2 && (res.T1Count + res.T2Count) >= 3) {
                    res.HasSynergyBonus = true;
                    res.TotalScore *= 1.25;
                }

                // 3) Boots Movement Speed Hard Gate
                if (cat == "BOOTS" && movementSpeedVal < 25) {
                    blockSTier = true;
                    blockATier = true;
                    if (movementSpeedVal <= 0 && !(hasBloodforgedFreezeImmune && res.T1Count >= 3)) {
                        res.TotalScore = Math.Min(res.TotalScore, CheckMinScore - 4);
                        res.HasSynergyBonus = false;
                        res.PenaltyReasons.Add(UiText.T("Boots without Movement Speed (< 25%)", "Сапоги без Movement Speed (< 25%)"));
                    } else {
                        res.TotalScore = Math.Min(res.TotalScore, 45);
                        res.PenaltyReasons.Add(string.Format(UiText.T("Low Move Speed ({0:0}% < 25%)", "Низкий Move Speed ({0:0}% < 25%)"), movementSpeedVal));
                    }
                }

                // 4) Weapon DPS / Caster Gate
                if (IsWeapon2HAttack(cat) && (effPdps > 0 || effDps > 0) && effPdps < 450 && effDps < 520) {
                    blockSTier = true;
                    blockATier = true;
                    double bestDps = Math.Max(effPdps, effDps);
                    bool junkDps = (effPdps < 350 && effDps < 420);
                    res.TotalScore = Math.Min(res.TotalScore, junkDps ? CheckMinScore - 4 : 45);
                    if (junkDps) res.HasSynergyBonus = false;
                    res.PenaltyReasons.Add(string.Format(UiText.T("Low 2H DPS ({0:0} < 450)", "Низкий DPS для 2H ({0:0} < 450)"), bestDps));
                } else if (IsWeapon1HAttack(cat) && (effPdps > 0 || effDps > 0) && effPdps < 260 && effDps < 310) {
                    blockSTier = true;
                    blockATier = true;
                    double bestDps = Math.Max(effPdps, effDps);
                    res.TotalScore = Math.Min(res.TotalScore, bestDps < 190 ? CheckMinScore - 4 : 45);
                    if (bestDps < 190) res.HasSynergyBonus = false;
                    res.PenaltyReasons.Add(string.Format(UiText.T("Low 1H DPS ({0:0} < 260)", "Низкий DPS для 1H ({0:0} < 260)"), bestDps));
                } else if (IsWeaponCaster(cat)) {
                    int reqPlus = (cat == "STAFF") ? 4 : 3;
                    bool isAuraSpiritSceptre = (cat == "SCEPTRE") &&
                        (sceptreSpiritPct >= 40 || (sceptreSpiritPct >= 25 && sceptreAllyModCount >= 1) || sceptreAllyModCount >= 2);
                    if (maxSkillPlus < reqPlus && !isAuraSpiritSceptre) {
                        blockSTier = true;
                        res.TotalScore *= 0.55;
                        res.PenaltyReasons.Add(string.Format(UiText.T("Caster weapon missing +{0} Skills", "Кастер-оружие без +{0} Skills"), reqPlus));
                    }
                }

                // 5) Belt Charm Slots Gate (Patch 1.0: 2 slots is baseline, 1 slot loses 60-80% value)
                if (cat == "BELT" && !hasBeltMultiCharm) {
                    res.TotalScore = Math.Max(0, res.TotalScore - 14);
                    blockSTier = true;
                    res.PenaltyReasons.Add(UiText.T("1 Charm Slot belt (market expects 2+)", "Пояс с 1 Charm Slot (рынок требует 2+)"));
                }

                // 6) Amulet Key-Stat Gate (+Skills / Spirit >= 35 / %Max ES >= 35 / Crit Dmg >= 24 / All Attr >= 16 / Bloodforged / T1 Life+CapRes)
                // Softened to 0.80x (blocks auto S-Tier without crushing decent B/A amulets) and only logs reason if it actually downgraded the amulet!
                if (cat == "AMULET" && !hasAmuletAnchor) {
                    double preScore = res.TotalScore;
                    res.TotalScore *= 0.80;
                    blockSTier = true;
                    if (preScore >= CheckMinScore) {
                        res.PenaltyReasons.Add(UiText.T("No key amulet anchor (+Skills / Spirit / %ES>=35% / Crit)", "Нет ключевого стата амулета (+Skills / Spirit / %ES>=35% / Крит)"));
                    }
                }

                // 7) Ring Anti-Noise Gate (archetype-neutral: fixes BEHEMOTH BAND without penalizing non-caster rings for lacking Cast Speed!)
                if (cat == "RING" && !ringHasRealSynergy) {
                    blockSTier = true;
                    bool hasRingArchetypeBase = (flatAttackT1T2 >= 1) ||
                                                (elePctT1T2 >= 2) ||
                                                (res.PseudoTotalEleRes >= 90) ||
                                                (res.PseudoTotalAttributes >= 45) ||
                                                (hasT1LifeOrEs && (hasT1ChaosRes || hasT1Rarity));
                    if (!hasRingArchetypeBase) {
                        blockATier = true;
                        if (res.T1Count <= 1) {
                            double preScore = res.TotalScore;
                            res.TotalScore = Math.Min(res.TotalScore, CheckMinScore - 2);
                            if (preScore >= CheckMinScore) {
                                res.PenaltyReasons.Add(UiText.T("Weak ring stats (no 2x T1, damage pair, or res cap)", "Слабые статы для кольца (нет 2× T1, пары боевых модов или капа резистов)"));
                            }
                        }
                    }
                }
            } else {
                // Non-rare (Unique / Magic) synergy bonus for high-roll detection
                if (res.T1Count >= 2 && (res.T1Count + res.T2Count) >= 3) {
                    res.HasSynergyBonus = true;
                    res.TotalScore *= 1.25;
                }
            }

            // 8) Tablet Remaining-Uses Steep Decay (applies to Magic & Rare Tablets: value drops sharply with fewer uses!)
            if (cat == "TABLET" && item.Rarity != ItemRarity.Unique && item.TabletUsesRemaining.HasValue) {
                int uses = item.TabletUsesRemaining.Value;
                if (uses <= 3) {
                    blockSTier = true;
                    blockATier = true;
                    res.HasSynergyBonus = false;
                    res.TotalScore = Math.Min(res.TotalScore * 0.20, CheckMinScore - 4);
                    res.PenaltyReasons.Add(string.Format(UiText.T("Depleted tablet ({0} uses left - value drops sharply)", "Почти пустая табличка ({0} исп. — цена падает кратно)"), uses));
                } else if (uses <= 5) {
                    blockSTier = true;
                    blockATier = true;
                    res.TotalScore *= 0.42;
                    res.PenaltyReasons.Add(string.Format(UiText.T("Low tablet uses ({0}/10 - price drops sharply)", "Мало зарядов ({0}/10 — цена падает кратно)"), uses));
                } else if (uses <= 7) {
                    blockSTier = true;
                    res.TotalScore *= 0.68;
                    res.PenaltyReasons.Add(string.Format(UiText.T("Reduced tablet uses ({0}/10)", "Снижены заряды ({0}/10)"), uses));
                } else if (uses <= 9) {
                    res.TotalScore *= 0.88;
                }
            }

            res.ScoredMods.Sort((a, b) => b.Weight.CompareTo(a.Weight));

            if (!blockSTier && (res.TotalScore >= STierMinScore || res.T1Count >= 3)) res.Grade = "S";
            else if (!blockATier && res.TotalScore >= LivePriceRareMinScore) res.Grade = "A";
            else if (res.TotalScore >= CheckMinScore) res.Grade = "B";
            else res.Grade = "JUNK";

            return res;
        }

        private static readonly Regex RxAllEleRes = new Regex(@"^\+?(\d+)%\s+(?:to\s+all\s+Elemental\s+Resistances|к\s+сопротивлению\s+всем\s+стихиям)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxSingleEleRes = new Regex(@"^\+?(\d+)%\s+(?:to\s+(?:Fire|Cold|Lightning)\s+Resistance|к\s+сопротивлению\s+(?:огню|холоду|молнии))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxChaosRes = new Regex(@"^\+?(\d+)%\s+(?:to\s+Chaos\s+Resistance|к\s+сопротивлению\s+хаосу)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxLife = new Regex(@"^\+?(\d+)\s+(?:to\s+maximum\s+Life|к\s+максимуму\s+здоровья)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxStr = new Regex(@"^\+?(\d+)\s+(?:to\s+Strength|к\s+силе)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxAttr = new Regex(@"^\+?(\d+)\s+(?:to\s+(?:Strength|Dexterity|Intelligence)|к\s+(?:силе|ловкости|интеллекту))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxAllAttr = new Regex(@"^\+?(\d+)\s+(?:to\s+all\s+Attributes|ко\s+всем\s+характеристикам)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static void ComputePseudoTotals(ParsedItem item, MatrixAssessment res) {
            double flatLife = 0, strTotal = 0;
            foreach (string line in item.ModLines) {
                Match m;
                if ((m = RxAllEleRes.Match(line)).Success) res.PseudoTotalEleRes += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3.0;
                if ((m = RxSingleEleRes.Match(line)).Success) res.PseudoTotalEleRes += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if ((m = RxChaosRes.Match(line)).Success) res.PseudoTotalChaosRes += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if ((m = RxLife.Match(line)).Success) flatLife += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if ((m = RxStr.Match(line)).Success) strTotal += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if ((m = RxAttr.Match(line)).Success) res.PseudoTotalAttributes += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if ((m = RxAllAttr.Match(line)).Success) {
                    double v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    strTotal += v;
                    res.PseudoTotalAttributes += v * 3.0;
                }
            }
            if (flatLife > 0) {
                res.PseudoTotalLife = flatLife + strTotal * 2.0;
            }
        }
    }
}
