using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Poe2LootCompanion {
    public enum BuildFitGrade {
        OffBuild,
        Maybe,
        Good,
        BiS
    }

    public class BuildFitAssessment {
        public bool Enabled { get; set; }
        public string BuildName { get; set; }
        public BuildFitGrade Grade { get; set; }
        public double Score { get; set; }
        public string BadgeText { get; set; }
        public string SummaryRu { get; set; }
        public List<string> MatchedStats { get; set; }
        public bool IsBuildUnique { get; set; }
        public bool IsCraftBaseForBuild { get; set; }

        public BuildFitAssessment() {
            MatchedStats = new List<string>();
        }
    }

    public class BuildStatRule {
        public string Label { get; set; }
        public Regex CompiledRegex { get; set; }
        public bool IsRange { get; set; }
        public bool IsBoolean { get; set; }
        public double Min { get; set; }
        public double T1Min { get; set; }
        public double Weight { get; set; }
        public double T1Weight { get; set; }
    }

    public class BuildSlotRule {
        public string MustHaveHint { get; set; }
        public bool RejectPureEs { get; set; }
        public double MinPdpsGood { get; set; }
        public double MinPdpsBis { get; set; }
        public int MinArEvGood { get; set; }
        public int MinArEvBis { get; set; }
        public double RequireMoveSpeed { get; set; }
        public int MinIlvlCraft { get; set; }
        public List<BuildStatRule> Stats { get; set; }

        public BuildSlotRule() {
            Stats = new List<BuildStatRule>();
        }
    }

    // Data-driven personal build fit evaluator (loaded from build_profile.json, hot-reloadable via MCP!)
    public class BuildProfile {
        public bool Enabled { get; set; }
        public string Name { get; set; }
        public string Character { get; set; }
        public string League { get; set; }
        public string Archetype { get; set; }
        public double BisScoreMin { get; set; }
        public double GoodScoreMin { get; set; }
        public HashSet<string> AllowedCategories { get; set; }
        public HashSet<string> BuildUniques { get; set; }
        public Dictionary<string, List<string>> PreferredBases { get; set; }
        public List<Regex> AntiModPatterns { get; set; }
        public Dictionary<string, BuildSlotRule> SlotRules { get; set; }

        public BuildProfile() {
            Enabled = false;
            BisScoreMin = 62;
            GoodScoreMin = 36;
            AllowedCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            BuildUniques = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            PreferredBases = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            AntiModPatterns = new List<Regex>();
            SlotRules = new Dictionary<string, BuildSlotRule>(StringComparer.OrdinalIgnoreCase);
        }

        public static BuildProfile Load(string path) {
            var bp = new BuildProfile();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return bp;
            try {
                var ser = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                var root = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                if (root == null) return bp;

                if (root.ContainsKey("enabled")) bp.Enabled = Convert.ToBoolean(root["enabled"]);
                if (root.ContainsKey("name")) bp.Name = Convert.ToString(root["name"]);
                if (root.ContainsKey("character")) bp.Character = Convert.ToString(root["character"]);
                if (root.ContainsKey("league")) bp.League = Convert.ToString(root["league"]);
                if (root.ContainsKey("archetype")) bp.Archetype = Convert.ToString(root["archetype"]);
                if (root.ContainsKey("bisScoreMin")) bp.BisScoreMin = Convert.ToDouble(root["bisScoreMin"]);
                if (root.ContainsKey("goodScoreMin")) bp.GoodScoreMin = Convert.ToDouble(root["goodScoreMin"]);

                if (root.ContainsKey("allowedCategories") && root["allowedCategories"] is object[]) {
                    foreach (object o in (object[])root["allowedCategories"]) bp.AllowedCategories.Add(Convert.ToString(o));
                }
                if (root.ContainsKey("buildUniques") && root["buildUniques"] is object[]) {
                    foreach (object o in (object[])root["buildUniques"]) bp.BuildUniques.Add(Convert.ToString(o));
                }
                if (root.ContainsKey("preferredBases") && root["preferredBases"] is Dictionary<string, object>) {
                    foreach (var kv in (Dictionary<string, object>)root["preferredBases"]) {
                        var arr = kv.Value as object[];
                        if (arr == null) continue;
                        var list = new List<string>();
                        foreach (object b in arr) list.Add(Convert.ToString(b));
                        bp.PreferredBases[kv.Key] = list;
                    }
                }
                if (root.ContainsKey("antiModPatterns") && root["antiModPatterns"] is object[]) {
                    foreach (object o in (object[])root["antiModPatterns"]) {
                        string pat = Convert.ToString(o);
                        if (!string.IsNullOrEmpty(pat)) {
                            bp.AntiModPatterns.Add(new Regex(pat, RegexOptions.IgnoreCase | RegexOptions.Compiled));
                        }
                    }
                }
                if (root.ContainsKey("slotRules") && root["slotRules"] is Dictionary<string, object>) {
                    foreach (var kv in (Dictionary<string, object>)root["slotRules"]) {
                        var sd = kv.Value as Dictionary<string, object>;
                        if (sd == null) continue;
                        var sr = new BuildSlotRule();
                        if (sd.ContainsKey("mustHaveHint")) sr.MustHaveHint = Convert.ToString(sd["mustHaveHint"]);
                        if (sd.ContainsKey("rejectPureEs")) sr.RejectPureEs = Convert.ToBoolean(sd["rejectPureEs"]);
                        if (sd.ContainsKey("minPdpsGood")) sr.MinPdpsGood = Convert.ToDouble(sd["minPdpsGood"]);
                        if (sd.ContainsKey("minPdpsBis")) sr.MinPdpsBis = Convert.ToDouble(sd["minPdpsBis"]);
                        if (sd.ContainsKey("minArEvGood")) sr.MinArEvGood = Convert.ToInt32(sd["minArEvGood"]);
                        if (sd.ContainsKey("minArEvBis")) sr.MinArEvBis = Convert.ToInt32(sd["minArEvBis"]);
                        if (sd.ContainsKey("requireMoveSpeed")) sr.RequireMoveSpeed = Convert.ToDouble(sd["requireMoveSpeed"]);
                        if (sd.ContainsKey("minIlvlCraft")) sr.MinIlvlCraft = Convert.ToInt32(sd["minIlvlCraft"]);

                        if (sd.ContainsKey("stats") && sd["stats"] is object[]) {
                            foreach (object stObj in (object[])sd["stats"]) {
                                var st = stObj as Dictionary<string, object>;
                                if (st == null || !st.ContainsKey("regex")) continue;
                                var rule = new BuildStatRule {
                                    Label = st.ContainsKey("label") ? Convert.ToString(st["label"]) : "",
                                    CompiledRegex = new Regex(Convert.ToString(st["regex"]), RegexOptions.IgnoreCase | RegexOptions.Compiled),
                                    IsRange = st.ContainsKey("isRange") && Convert.ToBoolean(st["isRange"]),
                                    IsBoolean = st.ContainsKey("isBoolean") && Convert.ToBoolean(st["isBoolean"]),
                                    Min = st.ContainsKey("min") ? Convert.ToDouble(st["min"]) : 0,
                                    T1Min = st.ContainsKey("t1Min") ? Convert.ToDouble(st["t1Min"]) : 0,
                                    Weight = st.ContainsKey("weight") ? Convert.ToDouble(st["weight"]) : 12,
                                    T1Weight = st.ContainsKey("t1Weight") ? Convert.ToDouble(st["t1Weight"]) : (st.ContainsKey("weight") ? Convert.ToDouble(st["weight"]) : 12)
                                };
                                sr.Stats.Add(rule);
                            }
                        }
                        bp.SlotRules[kv.Key] = sr;
                    }
                }
            } catch (Exception ex) {
                Logger.Warn("BuildProfile load failed: " + ex.Message);
            }
            return bp;
        }

        public BuildFitAssessment Assess(ParsedItem item) {
            var res = new BuildFitAssessment {
                Enabled = Enabled,
                BuildName = Name ?? UiText.T("My Build", "Мой билд"),
                Grade = BuildFitGrade.OffBuild,
                BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД")
            };
            if (!Enabled || item == null || string.IsNullOrEmpty(item.Category)) return res;

            string cat = item.Category.ToUpperInvariant();
            string title = item.Title ?? "";
            string baseType = item.BaseType ?? "";

            // 1) Check exact Build Uniques first (e.g. Pragmatism, Greentusk, Blood Price, Heart of the Well, Headhunter)
            if (item.Rarity == ItemRarity.Unique) {
                foreach (string u in BuildUniques) {
                    if (title.IndexOf(u, StringComparison.OrdinalIgnoreCase) >= 0) {
                        res.Grade = BuildFitGrade.BiS;
                        res.IsBuildUnique = true;
                        res.Score = 95;
                        res.BadgeText = UiText.T("★ BUILD UNI", "★ БИЛД-УНИК");
                        res.SummaryRu = string.Format(UiText.T("Core unique for {0} ({1})", "Ключевой уник для {0} ({1})"), Name, u);
                        res.MatchedStats.Add(u);
                        return res;
                    }
                }
                res.Grade = BuildFitGrade.OffBuild;
                res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                res.SummaryRu = string.Format(UiText.T("Unique '{0}' is not used in {1} (evaluate for sale)", "Уник '{0}' не используется в {1} (оценивай на продажу)"), title, Name);
                return res;
            }

            // 2) Check slot compatibility
            if (!AllowedCategories.Contains(cat) || !SlotRules.ContainsKey(cat)) {
                res.Grade = BuildFitGrade.OffBuild;
                res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                res.SummaryRu = string.Format(UiText.T("Slot {0} is not used in {1}", "Слот {0} не используется в {1}"), cat, Name);
                return res;
            }

            if (cat == "ONE HAND SWORD") {
                res.Grade = BuildFitGrade.OffBuild;
                res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                res.SummaryRu = string.Format(UiText.T("Slot {0} is not used in {1}", "Слот {0} не используется в {1}"), cat, Name);
                return res;
            }

            BuildSlotRule sr = SlotRules[cat];
            int qAr = item.ArmourQ20 > 0 ? item.ArmourQ20 : item.Armour;
            int qEv = item.EvasionQ20 > 0 ? item.EvasionQ20 : item.Evasion;
            int qEs = item.EnergyShieldQ20 > 0 ? item.EnergyShieldQ20 : item.EnergyShield;

            // 3) Reject pure Energy Shield armour (Iron Reflexes converts Evasion -> Armour, doesn't scale ES)
            if (sr.RejectPureEs && qEs > 0 && qAr == 0 && qEv == 0) {
                res.Grade = BuildFitGrade.OffBuild;
                res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                res.SummaryRu = UiText.T("Pure Energy Shield - Iron Reflexes needs Armour / Evasion bases", "Чистый Energy Shield — твоему Iron Reflexes нужны Armour / Evasion базы");
                return res;
            }

            // 4) Check Normal / Magic crafting bases for this build
            bool isPreferredBase = false;
            if (PreferredBases.ContainsKey(cat) && !string.IsNullOrEmpty(baseType)) {
                foreach (string b in PreferredBases[cat]) {
                    if (baseType.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0) { isPreferredBase = true; break; }
                }
            }
            if ((item.Rarity == ItemRarity.Normal || item.Rarity == ItemRarity.Magic) && !item.IsCorrupted && !item.IsMirrored) {
                int ilvl = item.ItemLevel.HasValue ? item.ItemLevel.Value : 0;
                // Check if Magic base already has anti-mods (e.g. Sapphire Jewel with Minion/Trap/Spell)
                int antiMagic = CountAntiMods(item);
                if (cat == "JEWEL" && baseType.IndexOf("SAPPHIRE", StringComparison.OrdinalIgnoreCase) >= 0) {
                    res.Grade = BuildFitGrade.OffBuild;
                    res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                    res.SummaryRu = string.Format(UiText.T("Sapphire (INT) jewel does not fit {0}", "Sapphire (INT) джевел не подходит для {0}"), Name);
                    return res;
                }
                if (ilvl >= sr.MinIlvlCraft && antiMagic == 0) {
                    res.IsCraftBaseForBuild = true;
                    res.Grade = isPreferredBase ? BuildFitGrade.Good : BuildFitGrade.Maybe;
                    res.Score = isPreferredBase ? 52 : 34;
                    res.BadgeText = isPreferredBase ? UiText.T("✓ CRAFT BASE", "✓ БАЗА В БИЛД") : UiText.T("BASE (OK)", "БАЗА (СРЕДН.)");
                    res.SummaryRu = isPreferredBase
                        ? string.Format(UiText.T("Strong craft base for {0} ({1}, iLvl {2})", "Отличная база под крафт в {0} ({1}, iLvl {2})"), Name, baseType, ilvl)
                        : string.Format(UiText.T("Usable iLvl {0} craft base ({1})", "Подходит как база iLvl {0} под крафт ({1})"), ilvl, sr.MustHaveHint);
                    return res;
                }
            }

            // 5) Score Rare (or high-mod Magic) item against slot-specific build stat rules
            double score = 0;
            double effPdps = item.PhysicalDpsQ20 > 0 ? item.PhysicalDpsQ20 : item.PhysicalDps;
            if (sr.MinPdpsGood > 0) {
                if (effPdps >= sr.MinPdpsBis) {
                    score += 36;
                    res.MatchedStats.Add(string.Format("pDPS {0:0}", effPdps));
                } else if (effPdps >= sr.MinPdpsGood) {
                    score += 20;
                    res.MatchedStats.Add(string.Format("pDPS {0:0}", effPdps));
                } else if (effPdps > 0 && effPdps < 440) {
                    res.Grade = BuildFitGrade.OffBuild;
                    res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                    res.SummaryRu = string.Format(UiText.T("Low 2H sword pDPS ({0:0} < {1:0})", "Слабый физ. урон 2H меча ({0:0} pDPS < {1:0})"), effPdps, sr.MinPdpsGood);
                    return res;
                }
            }
            if (sr.MinArEvGood > 0 && (qAr + qEv) > 0) {
                if (qAr + qEv >= sr.MinArEvBis) {
                    score += 24;
                    res.MatchedStats.Add(string.Format("AR+EV {0}", qAr + qEv));
                } else if (qAr + qEv >= sr.MinArEvGood) {
                    score += 12;
                    res.MatchedStats.Add(string.Format("AR+EV {0}", qAr + qEv));
                }
            }

            double moveSpeedVal = 0;
            int antiHits = CountAntiMods(item);
            var matchedLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string line in item.ModLines) {
                foreach (var rule in sr.Stats) {
                    var m = rule.CompiledRegex.Match(line);
                    if (!m.Success) continue;

                    double val = 1.0;
                    if (!rule.IsBoolean) {
                        if (rule.IsRange && m.Groups.Count >= 3) {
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

                    if (rule.Label == "Move Speed" && val > moveSpeedVal) moveSpeedVal = val;

                    if (rule.IsBoolean || val >= rule.Min) {
                        double addW = (!rule.IsBoolean && rule.T1Min > 0 && val >= rule.T1Min) ? rule.T1Weight : rule.Weight;
                        // Allow multiple distinct Ele Res lines (Fire+Cold+Lightning) to stack, cap duplicates of same label
                        if (rule.Label == "Ele Res" || rule.Label == "STR/DEX" || matchedLabels.Add(rule.Label)) {
                            score += addW;
                            string tag = rule.IsBoolean ? rule.Label : string.Format("{0} ({1:0.#})", rule.Label, val);
                            if (res.MatchedStats.Count < 4) res.MatchedStats.Add(tag);
                        }
                        break;
                    }
                }
            }

            // Hard Boots Move Speed gate for build
            if (sr.RequireMoveSpeed > 0 && moveSpeedVal < sr.RequireMoveSpeed) {
                res.Grade = BuildFitGrade.OffBuild;
                res.Score = Math.Min(score, 20);
                res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                res.SummaryRu = string.Format(UiText.T("Boots lack Move Speed ({0:0}% < {1:0}%) for {2}", "Сапоги без Move Speed ({0:0}% < {1:0}%) — для {2} мимо"), moveSpeedVal, sr.RequireMoveSpeed, Name);
                return res;
            }

            // Penalize anti-build mods (Spell/Minion/Trap/Cast Speed explicit) — ignore Pearl Ring's 7-10% Cast Speed implicit!
            if (antiHits > 0) {
                score = Math.Max(0, score - antiHits * 18.0);
            }

            res.Score = Math.Round(score, 1);

            if (score >= BisScoreMin && res.MatchedStats.Count >= 2) {
                res.Grade = BuildFitGrade.BiS;
                res.BadgeText = UiText.T("★ TOP BUILD", "★ ТОП В БИЛД");
                res.SummaryRu = string.Format(UiText.T("Strong slot for {0}: {1}", "Сильный слот в {0}: {1}"), Name, string.Join(", ", res.MatchedStats.ToArray()));
            } else if (score >= GoodScoreMin && res.MatchedStats.Count >= 2) {
                res.Grade = BuildFitGrade.Good;
                res.BadgeText = UiText.T("✓ BUILD FIT", "✓ ПОД БИЛД");
                res.SummaryRu = string.Format(UiText.T("Good fit for {0}: {1}", "Подойдёт в {0}: {1}"), Name, string.Join(", ", res.MatchedStats.ToArray()));
            } else if (score >= 22 && res.MatchedStats.Count >= 1) {
                res.Grade = BuildFitGrade.Maybe;
                res.BadgeText = UiText.T("WEAK FIT", "СЛАБО В БИЛД");
                res.SummaryRu = UiText.T("Has ", "Есть ") + string.Join(", ", res.MatchedStats.ToArray()) + UiText.T(" - needs more (", " — мало статов (") + sr.MustHaveHint + ")";
            } else {
                res.Grade = BuildFitGrade.OffBuild;
                res.BadgeText = UiText.T("OFF-BUILD", "НЕ ПОД БИЛД");
                res.SummaryRu = antiHits > 0
                    ? string.Format(UiText.T("Off-archetype mods for {0}", "Чужие статы — в {0} не подходит"), Name)
                    : UiText.T("Missing build stats (", "Нет профильных статов (") + sr.MustHaveHint + ")";
            }

            return res;
        }

        private int CountAntiMods(ParsedItem item) {
            int hits = 0;
            if (item == null || item.ModLines == null) return 0;
            string baseUp = (item.BaseType ?? "").ToUpperInvariant();
            foreach (string line in item.ModLines) {
                // Ignore Pearl Ring's built-in 7-10% Cast Speed implicit!
                if (baseUp.Contains("PEARL RING") && line.IndexOf("Cast Speed", StringComparison.OrdinalIgnoreCase) >= 0) {
                    var m = Regex.Match(line, @"(\d+)%");
                    int v;
                    if (m.Success && int.TryParse(m.Groups[1].Value, out v) && v <= 10) continue;
                }
                foreach (var rx in AntiModPatterns) {
                    if (rx.IsMatch(line)) { hits++; break; }
                }
            }
            return hits;
        }
    }
}
