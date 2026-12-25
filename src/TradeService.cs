using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Poe2LootCompanion {
    public class TradeService {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        private readonly string _cacheDir;
        private Dictionary<string, string> _statIdToText;
        private Dictionary<string, string> _uniqueNameToBase; // official EN unique name (upper) -> official Name
        private readonly List<Tuple<string, string>> _officialUniques = new List<Tuple<string, string>>();
        private Dictionary<string, string> _uniqueNameToBaseRu; // official RU unique name -> official RU Name
        private readonly List<Tuple<string, string>> _officialUniquesRu = new List<Tuple<string, string>>();
        private Dictionary<string, string> _officialBaseMap; // official EN base type -> canonical EN base type
        private readonly List<string> _officialBaseList = new List<string>();
        private Dictionary<string, string> _officialBaseMapRu; // official RU base type -> canonical RU base type
        private readonly List<string> _officialBaseListRu = new List<string>();
        private readonly Dictionary<string, PriceSnapshot> _uniquePriceCache = new Dictionary<string, PriceSnapshot>(StringComparer.OrdinalIgnoreCase);
        private readonly TradeRateLimiter _rateLimiter;
        private readonly object _uniqueLock = new object();
        public string GameLanguage { get; set; }
        public LeagueCurrencyRates CurrentRates { get; private set; }

        public TradeService(string baseDir, string gameLanguage = "en") {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            _cacheDir = Path.Combine(baseDir, "cache");
            if (!Directory.Exists(_cacheDir)) Directory.CreateDirectory(_cacheDir);
            _rateLimiter = new TradeRateLimiter(_cacheDir);
            GameLanguage = string.IsNullOrEmpty(gameLanguage) ? "en" : gameLanguage.ToLowerInvariant();
            CurrentRates = LoadCachedRates() ?? new LeagueCurrencyRates();
            LoadUniquePriceDiskCache();
        }

        private static bool ContainsCyrillic(string s) {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if ((c >= '\u0400' && c <= '\u04FF') || c == 'ё' || c == 'Ё') return true;
            }
            return false;
        }

        public bool ShouldUseRussianTrade(ParsedItem item = null, string textHint = null) {
            if (string.Equals(GameLanguage, "ru", StringComparison.OrdinalIgnoreCase)) return true;
            if (item != null && (item.IsRussian || ContainsCyrillic(item.Title) || ContainsCyrillic(item.BaseType))) return true;
            if (!string.IsNullOrEmpty(textHint) && ContainsCyrillic(textHint)) return true;
            return false;
        }

        private string GetTradeBaseUrl(bool useRu) {
            return useRu ? "https://ru.pathofexile.com" : "https://www.pathofexile.com";
        }

        public int GetSearchCooldownSeconds() {
            int s = _rateLimiter.GetCooldownSeconds("search");
            int f = _rateLimiter.GetCooldownSeconds("fetch");
            return Math.Max(s, f);
        }

        public int UniqueCatalogCount {
            get { return _officialUniques.Count; }
        }

        private LeagueCurrencyRates LoadCachedRates() {
            try {
                string f = Path.Combine(_cacheDir, "rates_cache.json");
                if (!File.Exists(f)) return null;
                if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalMinutes > 30) return null;
                var d = Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                if (d == null || !d.ContainsKey("chaosPerDivine")) return null;
                double cpd = Convert.ToDouble(d["chaosPerDivine"]);
                double epc = d.ContainsKey("exaltedPerChaos") ? Convert.ToDouble(d["exaltedPerChaos"]) : 15.0;
                if (cpd <= 0) return null;
                return new LeagueCurrencyRates {
                    League = d.ContainsKey("league") ? Convert.ToString(d["league"]) : "",
                    ChaosPerDivine = cpd,
                    ExaltedPerChaos = epc > 0 ? epc : 15.0,
                    ChaosPerExalted = epc > 0 ? (1.0 / epc) : (1.0 / 15.0),
                    FetchedAt = File.GetLastWriteTime(f)
                };
            } catch {
                return null;
            }
        }

        private void SaveCachedRates(LeagueCurrencyRates rates) {
            try {
                string f = Path.Combine(_cacheDir, "rates_cache.json");
                string json = Json.Serialize(new Dictionary<string, object> {
                    { "league", rates.League ?? "" },
                    { "chaosPerDivine", rates.ChaosPerDivine },
                    { "exaltedPerChaos", rates.ExaltedPerChaos }
                });
                File.WriteAllText(f, json, Encoding.UTF8);
            } catch { }
        }

        public LeagueCurrencyRates FetchLiveCurrencyRates(string league, bool forceRefresh = false) {
            if (!forceRefresh && CurrentRates != null &&
                string.Equals(CurrentRates.League, league, StringComparison.OrdinalIgnoreCase) &&
                (DateTime.Now - CurrentRates.FetchedAt).TotalMinutes < 30) {
                return CurrentRates;
            }
            var rates = new LeagueCurrencyRates {
                League = league,
                ChaosPerDivine = CurrentRates != null ? CurrentRates.ChaosPerDivine : 30.0,
                ExaltedPerChaos = CurrentRates != null ? CurrentRates.ExaltedPerChaos : 15.0,
                ChaosPerExalted = CurrentRates != null ? CurrentRates.ChaosPerExalted : (1.0 / 15.0),
                FetchedAt = DateTime.Now
            };
            bool updated = false;
            try {
                string leagueEsc = Uri.EscapeDataString(league);
                string exUrl = "https://www.pathofexile.com/api/trade2/exchange/poe2/" + leagueEsc;

                // 1. How many Chaos for 1 Divine
                double? divInChaos = QueryExchangeRatio(exUrl, "chaos", "divine");
                if (divInChaos.HasValue && divInChaos.Value > 0) {
                    rates.ChaosPerDivine = divInChaos.Value;
                    updated = true;
                }

                // 2. How many Exalted for 1 Chaos
                double? exPerChaos = QueryExchangeRatio(exUrl, "exalted", "chaos");
                if (exPerChaos.HasValue && exPerChaos.Value > 0) {
                    rates.ExaltedPerChaos = exPerChaos.Value;
                    rates.ChaosPerExalted = 1.0 / exPerChaos.Value;
                    updated = true;
                }
            } catch (Exception ex) {
                Logger.Debug("Live currency rate refresh skipped: " + ex.Message);
            }
            CurrentRates = rates;
            if (updated) SaveCachedRates(rates);
            return rates;
        }

        public void EnsureUniqueCatalogLoaded() {
            if (_uniqueNameToBase == null) {
                LoadUniqueCatalogForLang(false, out _uniqueNameToBase, _officialUniques, out _officialBaseMap, _officialBaseList);
            }
            if ((string.Equals(GameLanguage, "ru", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(GameLanguage, "auto", StringComparison.OrdinalIgnoreCase)) &&
                _uniqueNameToBaseRu == null) {
                LoadUniqueCatalogForLang(true, out _uniqueNameToBaseRu, _officialUniquesRu, out _officialBaseMapRu, _officialBaseListRu);
            }
        }

        private void LoadUniqueCatalogForLang(
            bool useRu,
            out Dictionary<string, string> mapOut,
            List<Tuple<string, string>> listOut,
            out Dictionary<string, string> baseMapOut,
            List<string> baseListOut) {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<Tuple<string, string>>();
            var baseMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var baseList = new List<string>();
            try {
                string cacheFile = Path.Combine(_cacheDir, useRu ? "poe2_items_ru.json" : "poe2_items.json");
                string raw = null;
                if (File.Exists(cacheFile) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile)).TotalDays < 7) {
                    string cached = File.ReadAllText(cacheFile, Encoding.UTF8);
                    if (cached.Contains("\"result\"")) raw = cached;
                }
                if (string.IsNullOrEmpty(raw)) {
                    try {
                        string url = (useRu ? "https://ru.pathofexile.com" : "https://www.pathofexile.com") + "/api/trade2/data/items";
                        string fetched = HttpGet(url);
                        if (!string.IsNullOrEmpty(fetched) && fetched.Contains("\"result\"")) {
                            raw = fetched;
                            File.WriteAllText(cacheFile, raw, Encoding.UTF8);
                        }
                    } catch (Exception ex) {
                        Logger.Debug("Unique catalog fetch (" + (useRu ? "RU" : "EN") + ") skipped: " + ex.Message);
                    }
                }
                if (!string.IsNullOrEmpty(raw)) {
                    var root = Json.DeserializeObject(raw) as Dictionary<string, object>;
                    if (root != null && root.ContainsKey("result")) {
                        var groups = root["result"] as object[];
                        if (groups != null) {
                            foreach (object gObj in groups) {
                                var g = gObj as Dictionary<string, object>;
                                if (g == null || !g.ContainsKey("entries")) continue;
                                var entries = g["entries"] as object[];
                                if (entries == null) continue;
                                foreach (object eObj in entries) {
                                    var e = eObj as Dictionary<string, object>;
                                    if (e == null) continue;
                                    var flags = e.ContainsKey("flags") ? e["flags"] as Dictionary<string, object> : null;
                                    bool isUniq = flags != null && flags.ContainsKey("unique") && Convert.ToBoolean(flags["unique"]);
                                    string baseType = e.ContainsKey("type") ? Convert.ToString(e["type"]) : "";
                                    if (!isUniq && !string.IsNullOrEmpty(baseType) && !baseMap.ContainsKey(baseType)) {
                                        baseMap[baseType] = baseType;
                                        baseList.Add(baseType);
                                    }
                                    if (!isUniq || !e.ContainsKey("name")) continue;
                                    string name = Convert.ToString(e["name"]);
                                    if (!string.IsNullOrEmpty(name)) {
                                        if (!map.ContainsKey(name)) map[name] = name;
                                        // Keep ALL base variants (including Runeforged / Runemastered / Enriched!) for accurate base-assisted OCR recovery
                                        list.Add(Tuple.Create(name, baseType));
                                    }
                                }
                            }
                        }
                    }
                }
            } catch { }
            mapOut = map;
            listOut.Clear();
            listOut.AddRange(list);
            baseMapOut = baseMap;
            baseListOut.Clear();
            baseListOut.AddRange(baseList);
            if (listOut.Count > 0 || baseListOut.Count > 0) {
                Logger.Info("Loaded official PoE2 catalog (" + (useRu ? "RU" : "EN") + "): " + listOut.Count + " uniques, " + baseListOut.Count + " base types");
            }
        }

        public bool TryMatchOfficialBaseType(string baseType, bool useRu, out string officialBase) {
            officialBase = null;
            string b = (baseType ?? "").Trim();
            if (b.Length < 3) return false;
            bool isRuText = useRu || ContainsCyrillic(b);
            if (isRuText && _officialBaseMapRu == null) {
                LoadUniqueCatalogForLang(true, out _uniqueNameToBaseRu, _officialUniquesRu, out _officialBaseMapRu, _officialBaseListRu);
            }
            if (!isRuText && _officialBaseMap == null) EnsureUniqueCatalogLoaded();

            var activeMap = isRuText ? _officialBaseMapRu : _officialBaseMap;
            var activeList = isRuText ? _officialBaseListRu : _officialBaseList;
            if (activeMap == null || activeList.Count == 0) return false;

            if (activeMap.ContainsKey(b)) {
                officialBase = activeMap[b];
                return true;
            }
            // Substring base extraction for Magic items with prefixes/suffixes
            // (e.g. "Большой меч полудня" -> "Большой меч", "Flaring Greatsword of Mastery" -> "Greatsword")
            string bUpSub = b.ToUpperInvariant();
            string bestSub = null;
            foreach (var cand in activeList) {
                if (cand.Length < 4 || cand.Length >= b.Length) continue;
                if (bestSub != null && cand.Length <= bestSub.Length) continue;
                int pos = bUpSub.IndexOf(cand.ToUpperInvariant(), StringComparison.Ordinal);
                while (pos >= 0) {
                    bool leftOk = (pos == 0) || !char.IsLetter(bUpSub[pos - 1]);
                    int endPos = pos + cand.Length;
                    bool rightOk = (endPos == bUpSub.Length) || !char.IsLetter(bUpSub[endPos]);
                    if (leftOk && rightOk) {
                        bestSub = cand;
                        break;
                    }
                    pos = bUpSub.IndexOf(cand.ToUpperInvariant(), pos + 1, StringComparison.Ordinal);
                }
            }
            if (bestSub != null) {
                officialBase = bestSub;
                return true;
            }
            // Fuzzy OCR recovery for base names >= 7 chars (e.g. GREATSW0RD -> Greatsword)
            if (b.Length >= 7) {
                string bUp = b.ToUpperInvariant();
                int bestDist = 3;
                string bestMatch = null;
                foreach (var cand in activeList) {
                    if (Math.Abs(cand.Length - bUp.Length) > 2) continue;
                    int d = LevenshteinSmall(bUp, cand.ToUpperInvariant(), 2);
                    if (d < bestDist) {
                        bestDist = d;
                        bestMatch = cand;
                        if (d == 1) break;
                    }
                }
                if (bestMatch != null) {
                    officialBase = bestMatch;
                    return true;
                }
            }
            return false;
        }

        // Exact base type strongly drives price on all weapons/offhands (base crit, APS, strike range, implicits)
        // and on implicit-defining jewelry/belt/endgame bases (Breach Ring, Stellar Amulet, Heavy Belt, etc.).
        public static bool ShouldUseExactBaseType(string categoryOption, string officialBase) {
            if (string.IsNullOrEmpty(officialBase)) return false;
            if (!string.IsNullOrEmpty(categoryOption)) {
                if (categoryOption.StartsWith("weapon.", StringComparison.OrdinalIgnoreCase)) return true;
                if (categoryOption == "armour.quiver" || categoryOption == "armour.focus" ||
                    categoryOption == "armour.buckler" || categoryOption == "armour.shield" ||
                    categoryOption == "map.tablet") return true;
            }
            string up = officialBase.ToUpperInvariant();
            string[] premiumBases = new[] {
                "BREACH RING", "AMETHYST RING", "PRISMATIC RING", "UNSET RING", "DUSK RING", "GLOAM RING", "TENEBROUS RING",
                "STELLAR AMULET", "SOLAR AMULET", "GOLD AMULET", "AMBER AMULET",
                "HEAVY BELT", "UTILITY BELT", "FINE BELT", "RAW HIDE BELT",
                "TIME-LOST", "VILE ROBE", "SLEEK JACKET",
                "КОЛЬЦО РАЗЛОМА", "АМЕТИСТОВОЕ КОЛЬЦО", "ПРИЗМАТИЧЕСКОЕ КОЛЬЦО", "КОЛЬЦО БЕЗ КАМНЯ",
                "ЗВЁЗДНЫЙ АМУЛЕТ", "ЗВЕЗДНЫЙ АМУЛЕТ", "СОЛНЕЧНЫЙ АМУЛЕТ",
                "ТЯЖЁЛЫЙ РЕМЕНЬ", "ТЯЖЕЛЫЙ РЕМЕНЬ", "ПОЯС С ПРИСПОСОБЛЕНИЯМИ", "ИЗЯЩНЫЙ РЕМЕНЬ",
                "ПОТЕРЯННЫЙ ВО ВРЕМЕНИ"
            };
            foreach (var p in premiumBases) {
                if (up.IndexOf(p, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        public static double ComputeEquipTolerance(double statTol) {
            return Math.Max(statTol, Math.Min(0.90, statTol + 0.05));
        }

        public bool TryMatchOfficialUnique(string title, string baseType, out string officialName, bool allowFuzzy = true) {
            officialName = null;
            bool isRuText = ContainsCyrillic(title) || ContainsCyrillic(baseType);
            if (isRuText && _uniqueNameToBaseRu == null) {
                LoadUniqueCatalogForLang(true, out _uniqueNameToBaseRu, _officialUniquesRu, out _officialBaseMapRu, _officialBaseListRu);
            }
            if (!isRuText && _uniqueNameToBase == null) EnsureUniqueCatalogLoaded();

            var activeMap = isRuText ? _uniqueNameToBaseRu : _uniqueNameToBase;
            var activeList = isRuText ? _officialUniquesRu : _officialUniques;
            if (activeMap == null || activeList.Count == 0) return false;

            string t = (title ?? "").Trim();
            string b = (baseType ?? "").Trim();
            if (t.Length < 3 && b.Length < 3) return false;

            // Never treat tooltip property labels ("QUALITY:", "ARMOUR:", "REQUIRES:") as Unique names!
            if (t.IndexOf(':') >= 0) t = "";

            // 1. Exact case-insensitive match on title OR baseType (recovers shifted 3-line headers like 'Reforgugt8erich' / 'GATECRASHER')
            if (t.Length >= 3 && activeMap.ContainsKey(t)) {
                officialName = activeMap[t];
                return true;
            }
            if (b.Length >= 3 && activeMap.ContainsKey(b)) {
                officialName = activeMap[b];
                return true;
            }

            if (!allowFuzzy) return false;

            // 2. Base-assisted recovery (including fuzzy OCR base match, e.g. 'DECREE OF FLIG+Rcy' + 'ANCIENT LEGGIN)CMS' -> 'Decree of Flight')
            if (b.Length >= 4) {
                string bUp = b.ToUpperInvariant();
                string tUp0 = t.ToUpperInvariant();
                string bestBaseCand = null;
                int bestBaseScore = int.MaxValue;
                foreach (var u in activeList) {
                    if (string.IsNullOrEmpty(u.Item2)) continue;
                    string uBaseUp = u.Item2.ToUpperInvariant();
                    bool baseMatch = uBaseUp.IndexOf(bUp, StringComparison.Ordinal) >= 0 ||
                                     bUp.IndexOf(uBaseUp, StringComparison.Ordinal) >= 0 ||
                                     (bUp.Length >= 7 && Math.Abs(uBaseUp.Length - bUp.Length) <= 4 &&
                                      LevenshteinSmall(bUp, uBaseUp, 4) <= 4);
                    if (!baseMatch) continue;

                    string uNameUp = u.Item1.ToUpperInvariant();
                    if (uNameUp.StartsWith(tUp0, StringComparison.Ordinal) || tUp0.StartsWith(uNameUp, StringComparison.Ordinal)) {
                        officialName = u.Item1;
                        return true;
                    }
                    // Common prefix >= 6 chars OR Levenshtein <= 5 when base matches (handles OCR noise like 'DECREE OF FLIG+Rcy')
                    int commonPre = 0;
                    int lim = Math.Min(tUp0.Length, uNameUp.Length);
                    while (commonPre < lim && tUp0[commonPre] == uNameUp[commonPre]) commonPre++;
                    int dist = LevenshteinSmall(tUp0, uNameUp, 5);
                    if (commonPre >= 6 || dist <= 4) {
                        int score = dist - commonPre;
                        if (score < bestBaseScore) {
                            bestBaseScore = score;
                            bestBaseCand = u.Item1;
                        }
                    }
                }
                if (bestBaseCand != null) {
                    officialName = bestBaseCand;
                    return true;
                }
            }

            // 3. Fuzzy OCR match on title (up to 2 char diffs on >= 8 chars, or up to 4 when >= 12 chars & first word matches)
            if (t.Length >= 8) {
                string tUp = t.ToUpperInvariant();
                int spIdx = tUp.IndexOf(' ');
                string firstWord = spIdx >= 4 ? tUp.Substring(0, spIdx) : "";
                string bestFuzzy = null;
                int bestDist = 5;
                foreach (var u in activeList) {
                    string uUp = u.Item1.ToUpperInvariant();
                    int maxAllowed = (tUp.Length >= 12 && firstWord.Length >= 4 && uUp.StartsWith(firstWord + " ", StringComparison.Ordinal)) ? 4 : 2;
                    if (Math.Abs(uUp.Length - tUp.Length) > maxAllowed) continue;
                    int d = LevenshteinSmall(tUp, uUp, maxAllowed);
                    if (d <= maxAllowed && d < bestDist) {
                        bestDist = d;
                        bestFuzzy = u.Item1;
                        if (d <= 1) break;
                    }
                }
                if (bestFuzzy != null) {
                    officialName = bestFuzzy;
                    return true;
                }
            }
            return false;
        }

        public bool TryMatchOfficialUniqueFromItem(ParsedItem item, out string officialName) {
            officialName = null;
            if (item == null) return false;
            // PoE2 Uniques NEVER have PREFIX/SUFFIX Alt-Inspect headers — prevents Rare/Magic boots ("QUALITY:" -> "Duality") hijacking!
            if (item.PrefixCount > 0 || item.SuffixCount > 0) return false;

            bool allowFuzzy = (item.Rarity == ItemRarity.Unique || item.HasUniqueMarker);
            if (TryMatchOfficialUnique(item.Title, item.BaseType, out officialName, allowFuzzy)) return true;
            // Scan top raw header lines BEFORE item-body properties as fallback (recovers shifted Unique headers like Gatecrasher)
            if (item.RawLines != null) {
                int scanLim = Math.Min(10, item.RawLines.Count);
                for (int i = 0; i < scanLim; i++) {
                    string line = (item.RawLines[i] ?? "").Trim();
                    if (line.Length < 4 || line.Length > 45) continue;
                    string up = line.ToUpperInvariant();
                    if (up.StartsWith("REQUIRES") || up.StartsWith("QUALITY") || up.StartsWith("ARMOUR") ||
                        up.StartsWith("EVASION") || up.StartsWith("ENERGY SHIELD") || up.StartsWith("PHYSICAL DAMAGE") ||
                        up.Contains("ITEM LEVEL") || up.StartsWith("MONSTER LEVEL")) {
                        break;
                    }
                    if (line.IndexOf(':') >= 0) continue;
                    string next = (i + 1 < item.RawLines.Count) ? item.RawLines[i + 1] : item.BaseType;
                    if (TryMatchOfficialUnique(line, next, out officialName, allowFuzzy)) return true;
                }
            }
            return false;
        }

        private static int LevenshteinSmall(string a, string b, int maxDist) {
            int n = a.Length, m = b.Length;
            if (Math.Abs(n - m) > maxDist) return maxDist + 1;
            int[] prev = new int[m + 1];
            int[] curr = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++) {
                curr[0] = i;
                int rowMin = i;
                for (int j = 1; j <= m; j++) {
                    int cost = (a[i - 1] == b[j - 1]) ? 0 : 1;
                    int v = Math.Min(Math.Min(prev[j] + 1, curr[j - 1] + 1), prev[j - 1] + cost);
                    curr[j] = v;
                    if (v < rowMin) rowMin = v;
                }
                if (rowMin > maxDist) return maxDist + 1;
                var tmp = prev; prev = curr; curr = tmp;
            }
            return prev[m];
        }

        private double? QueryExchangeRatio(string exchangeUrl, string haveCurrency, string wantCurrency) {
            string body = "{\"query\":{\"status\":{\"option\":\"online\"},\"have\":[\"" + haveCurrency + "\"],\"want\":[\"" + wantCurrency + "\"]},\"sort\":{\"have\":\"asc\"},\"engine\":\"new\"}";
            string raw = HttpPostJsonWithRateLimit(exchangeUrl, body, "exchange");
            var root = Json.DeserializeObject(raw) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("result")) return null;
            var resDict = root["result"] as Dictionary<string, object>;
            if (resDict == null || resDict.Count == 0) return null;

            var ratios = new List<double>();
            foreach (var kv in resDict) {
                var entry = kv.Value as Dictionary<string, object>;
                if (entry == null || !entry.ContainsKey("listing")) continue;
                var listing = entry["listing"] as Dictionary<string, object>;
                if (listing == null || !listing.ContainsKey("offers")) continue;
                var offers = listing["offers"] as object[];
                if (offers == null || offers.Length == 0) continue;
                var offer = offers[0] as Dictionary<string, object>;
                if (offer == null || !offer.ContainsKey("exchange") || !offer.ContainsKey("item")) continue;
                var exObj = offer["exchange"] as Dictionary<string, object>;
                var itObj = offer["item"] as Dictionary<string, object>;
                if (exObj == null || itObj == null) continue;
                double haveAmt = Convert.ToDouble(exObj["amount"]);
                double wantAmt = Convert.ToDouble(itObj["amount"]);
                if (wantAmt > 0 && haveAmt > 0) {
                    ratios.Add(haveAmt / wantAmt);
                }
                if (ratios.Count >= 7) break;
            }
            if (ratios.Count == 0) return null;
            ratios.Sort();
            return ratios[ratios.Count / 2];
        }

        public Dictionary<string, string> LoadOrFetchStats() {
            if (_statIdToText != null) return _statIdToText;

            string cacheFile = Path.Combine(_cacheDir, "poe2_stats.json");
            string raw = null;
            if (File.Exists(cacheFile) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile)).TotalHours < 24) {
                string cached = File.ReadAllText(cacheFile, Encoding.UTF8);
                if (cached.Contains("\"result\"")) raw = cached;
            }
            if (string.IsNullOrEmpty(raw)) {
                raw = HttpGet("https://www.pathofexile.com/api/trade2/data/stats");
                if (!string.IsNullOrEmpty(raw) && raw.Contains("\"result\"")) {
                    File.WriteAllText(cacheFile, raw, Encoding.UTF8);
                }
            }

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var root = Json.DeserializeObject(raw) as Dictionary<string, object>;
            if (root != null && root.ContainsKey("result")) {
                var groups = root["result"] as object[];
                if (groups != null) {
                    foreach (object gObj in groups) {
                        var group = gObj as Dictionary<string, object>;
                        if (group == null || !group.ContainsKey("entries")) continue;
                        var entries = group["entries"] as object[];
                        if (entries == null) continue;
                        foreach (object eObj in entries) {
                            var entry = eObj as Dictionary<string, object>;
                            if (entry == null) continue;
                            string id = entry.ContainsKey("id") ? Convert.ToString(entry["id"]) : null;
                            string text = entry.ContainsKey("text") ? Convert.ToString(entry["text"]) : null;
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(text)) {
                                map[id] = text;
                            }
                        }
                    }
                }
            }
            _statIdToText = map;
            return _statIdToText;
        }

        public DecodedTradeRule DecodeTradeRule(RuleConfig cfg) {
            var statsMap = LoadOrFetchStats();
            var rule = new DecodedTradeRule {
                Name = string.IsNullOrEmpty(cfg.Name) ? "Trade Rule" : cfg.Name,
                MinMatchedForCheck = cfg.MinMatchedForCheck > 0 ? cfg.MinMatchedForCheck : 2
            };

            // Parse URL: https://pathofexile2.com/trade/search/poe2/<League>/<base64url_gzip>
            Uri uri = new Uri(cfg.TradeUrl);
            string[] segs = uri.AbsolutePath.Trim('/').Split('/');
            if (segs.Length < 5) {
                throw new InvalidOperationException("Unsupported PoE2 trade URL format: " + cfg.TradeUrl);
            }
            rule.League = Uri.UnescapeDataString(segs[3]);
            string payload = segs[4];

            string queryJson = DecodeGzipBase64Url(payload);
            rule.RawQueryJson = queryJson;

            var q = Json.DeserializeObject(queryJson) as Dictionary<string, object>;
            if (q == null) throw new InvalidOperationException("Failed to deserialize trade query JSON.");

            // Category filter
            if (q.ContainsKey("filters")) {
                var filters = q["filters"] as Dictionary<string, object>;
                if (filters != null && filters.ContainsKey("type_filters")) {
                    var tf = filters["type_filters"] as Dictionary<string, object>;
                    if (tf != null && tf.ContainsKey("filters")) {
                        var inner = tf["filters"] as Dictionary<string, object>;
                        if (inner != null && inner.ContainsKey("category")) {
                            var cat = inner["category"] as Dictionary<string, object>;
                            if (cat != null && cat.ContainsKey("option")) {
                                rule.CategoryOption = Convert.ToString(cat["option"]);
                            }
                        }
                    }
                }
            }

            // Stat filters
            if (q.ContainsKey("stats")) {
                var statGroups = q["stats"] as object[];
                if (statGroups != null) {
                    foreach (object sgObj in statGroups) {
                        var sg = sgObj as Dictionary<string, object>;
                        if (sg == null || !sg.ContainsKey("filters")) continue;
                        var fArr = sg["filters"] as object[];
                        if (fArr == null) continue;
                        foreach (object fObj in fArr) {
                            var f = fObj as Dictionary<string, object>;
                            if (f == null || !f.ContainsKey("id")) continue;
                            bool disabled = f.ContainsKey("disabled") && Convert.ToBoolean(f["disabled"]);
                            if (disabled) continue;

                            string id = Convert.ToString(f["id"]);
                            double? minVal = null;
                            double? maxVal = null;
                            if (f.ContainsKey("value")) {
                                var vDict = f["value"] as Dictionary<string, object>;
                                if (vDict != null) {
                                    if (vDict.ContainsKey("min") && vDict["min"] != null) minVal = Convert.ToDouble(vDict["min"]);
                                    if (vDict.ContainsKey("max") && vDict["max"] != null) maxVal = Convert.ToDouble(vDict["max"]);
                                }
                            }
                            string tpl = statsMap.ContainsKey(id) ? statsMap[id] : id;
                            rule.Filters.Add(new StatFilterSpec {
                                Id = id,
                                TemplateText = tpl,
                                MinValue = minVal,
                                MaxValue = maxVal,
                                Disabled = disabled
                            });
                        }
                    }
                }
            }

            return rule;
        }

        private PriceSnapshot TryLoadCachedRuleSnapshot(DecodedTradeRule rule) {
            try {
                string f = Path.Combine(_cacheDir, "rule_snapshot_cache.json");
                if (!File.Exists(f)) return null;
                if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalMinutes > 15) return null;
                var all = Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                if (all == null) return null;
                string key = (rule.League ?? "") + "|" + (rule.Name ?? "");
                if (!all.ContainsKey(key)) return null;
                var d = all[key] as Dictionary<string, object>;
                if (d == null) return null;
                var snap = new PriceSnapshot {
                    FetchedAt = File.GetLastWriteTime(f),
                    TotalListings = d.ContainsKey("totalListings") ? Convert.ToInt32(d["totalListings"]) : 0,
                    FloorPrice = d.ContainsKey("floorPrice") ? Convert.ToDouble(d["floorPrice"]) : 0,
                    MedianPrice = d.ContainsKey("medianPrice") ? Convert.ToDouble(d["medianPrice"]) : 0,
                    FloorPriceChaos = d.ContainsKey("floorPriceChaos") ? Convert.ToDouble(d["floorPriceChaos"]) : 0,
                    MedianPriceChaos = d.ContainsKey("medianPriceChaos") ? Convert.ToDouble(d["medianPriceChaos"]) : 0,
                    FloorCurrency = d.ContainsKey("floorCurrency") ? Convert.ToString(d["floorCurrency"]) : "",
                    Currency = d.ContainsKey("currency") ? Convert.ToString(d["currency"]) : ""
                };
                if (snap.TotalListings > 0 && !string.IsNullOrEmpty(snap.Currency)) {
                    snap.Samples.Add(new PriceListing {
                        Amount = snap.FloorPrice,
                        Currency = !string.IsNullOrEmpty(snap.FloorCurrency) ? snap.FloorCurrency : snap.Currency,
                        ChaosValue = snap.FloorPriceChaos
                    });
                    return snap;
                }
            } catch { }
            return null;
        }

        private void SaveCachedRuleSnapshot(DecodedTradeRule rule, PriceSnapshot snap) {
            try {
                if (snap == null || snap.Samples == null || snap.Samples.Count == 0) return;
                string f = Path.Combine(_cacheDir, "rule_snapshot_cache.json");
                Dictionary<string, object> all = null;
                if (File.Exists(f)) {
                    try { all = Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>; } catch { }
                }
                if (all == null) all = new Dictionary<string, object>();
                string key = (rule.League ?? "") + "|" + (rule.Name ?? "");
                all[key] = new Dictionary<string, object> {
                    { "totalListings", snap.TotalListings },
                    { "floorPrice", snap.FloorPrice },
                    { "medianPrice", snap.MedianPrice },
                    { "floorPriceChaos", snap.FloorPriceChaos },
                    { "medianPriceChaos", snap.MedianPriceChaos },
                    { "floorCurrency", snap.FloorCurrency ?? snap.Currency ?? "" },
                    { "currency", snap.Currency ?? "" }
                };
                File.WriteAllText(f, Json.Serialize(all), Encoding.UTF8);
            } catch { }
        }

        public PriceSnapshot FetchFreshPriceSnapshot(DecodedTradeRule rule, bool forceRefresh = false) {
            if (!forceRefresh) {
                var cached = TryLoadCachedRuleSnapshot(rule);
                if (cached != null) {
                    rule.Snapshot = cached;
                    return cached;
                }
            }
            var snap = new PriceSnapshot { FetchedAt = DateTime.Now };
            try {
                string leagueEsc = Uri.EscapeDataString(rule.League);
                string searchUrl = "https://www.pathofexile.com/api/trade2/search/poe2/" + leagueEsc;
                string postBody = "{\"query\":" + rule.RawQueryJson + ",\"sort\":{\"price\":\"asc\"}}";
                string searchRaw = HttpPostJsonWithRateLimit(searchUrl, postBody, "search");

                var searchObj = Json.DeserializeObject(searchRaw) as Dictionary<string, object>;
                if (searchObj == null || !searchObj.ContainsKey("result")) {
                    snap.Error = "Empty search response";
                    return snap;
                }

                snap.TotalListings = searchObj.ContainsKey("total") ? Convert.ToInt32(searchObj["total"]) : 0;
                string qid = searchObj.ContainsKey("id") ? Convert.ToString(searchObj["id"]) : "";
                var resultArr = searchObj["result"] as object[];
                if (resultArr == null || resultArr.Length == 0) {
                    return snap;
                }

                int take = Math.Min(6, resultArr.Length);
                var ids = new List<string>();
                for (int i = 0; i < take; i++) ids.Add(Convert.ToString(resultArr[i]));

                string fetchUrl = "https://www.pathofexile.com/api/trade2/fetch/" + string.Join(",", ids.ToArray())
                                + "?query=" + Uri.EscapeDataString(qid) + "&realm=poe2";
                string fetchRaw = HttpGetWithRateLimit(fetchUrl, "fetch");
                var fetchObj = Json.DeserializeObject(fetchRaw) as Dictionary<string, object>;
                if (fetchObj != null && fetchObj.ContainsKey("result")) {
                    var items = fetchObj["result"] as object[];
                    if (items != null) {
                        foreach (object itObj in items) {
                            var entry = itObj as Dictionary<string, object>;
                            if (entry == null) continue;
                            var listing = entry.ContainsKey("listing") ? entry["listing"] as Dictionary<string, object> : null;
                            var item = entry.ContainsKey("item") ? entry["item"] as Dictionary<string, object> : null;
                            if (listing == null || !listing.ContainsKey("price")) continue;
                            var price = listing["price"] as Dictionary<string, object>;
                            if (price == null || !price.ContainsKey("amount") || !price.ContainsKey("currency")) continue;

                            double amt = Convert.ToDouble(price["amount"]);
                            string curr = Convert.ToString(price["currency"]);
                            snap.Samples.Add(new PriceListing {
                                ItemName = item != null && item.ContainsKey("name") ? Convert.ToString(item["name"]) : "",
                                TypeLine = item != null && item.ContainsKey("typeLine") ? Convert.ToString(item["typeLine"]) : "",
                                Amount = amt,
                                Currency = curr,
                                ChaosValue = CurrentRates.ToChaos(amt, curr)
                            });
                        }
                    }
                }

                if (snap.Samples.Count > 0) {
                    var sortedSamples = new List<PriceListing>(snap.Samples);
                    sortedSamples.Sort((a, b) => a.ChaosValue.CompareTo(b.ChaosValue));
                    int medIdx = sortedSamples.Count / 2;
                    snap.FloorCurrency = sortedSamples[0].Currency;
                    snap.Currency = sortedSamples[medIdx].Currency;
                    snap.FloorPrice = sortedSamples[0].Amount;
                    snap.MedianPrice = sortedSamples[medIdx].Amount;
                    snap.FloorPriceChaos = sortedSamples[0].ChaosValue;
                    snap.MedianPriceChaos = sortedSamples[medIdx].ChaosValue;
                    SaveCachedRuleSnapshot(rule, snap);
                }
            } catch (Exception ex) {
                snap.Error = ex.Message;
            }
            rule.Snapshot = snap;
            return snap;
        }

        public PriceSnapshot LookupRollMatchedUniquePrice(ParsedItem item, MatrixAssessment assessment, string league, double strictTol, double relaxTol) {
            if (item == null || string.IsNullOrEmpty(item.Title) || string.IsNullOrEmpty(league)) return null;

            string titleCased = ToPoeTitleCase(item.Title);
            // Build deterministic cache key including rolled values & tablet uses so different rolls/charges get their OWN market price!
            int tabUses = item.TabletUsesRemaining.HasValue ? item.TabletUsesRemaining.Value : 0;
            var keyParts = new List<string> { league, "UNIQ", titleCased, "S" + item.SocketCount, "U" + tabUses, item.IsCorrupted ? "C1" : "C0" };
            var rollMods = new List<ScoredMod>();
            if (item.Category == "TABLET" && item.TabletUsesRemaining.HasValue && item.TabletUsesRemaining.Value > 0) {
                rollMods.Add(new ScoredMod {
                    Name = "Uses",
                    TradeStatId = "pseudo.pseudo_number_of_uses_remaining",
                    Tier = "T1",
                    RolledValue = item.TabletUsesRemaining.Value,
                    Weight = 99,
                    ExactRoll = true
                });
            }
            if (assessment != null) {
                foreach (var sm in assessment.ScoredMods) {
                    if (!string.IsNullOrEmpty(sm.TradeStatId)) {
                        rollMods.Add(sm);
                        keyParts.Add(sm.TradeStatId + "=" + Math.Floor(sm.RolledValue));
                    }
                }
            }
            string cacheKey = string.Join("|", keyParts.ToArray());
            lock (_uniqueLock) {
                if (_uniquePriceCache.ContainsKey(cacheKey)) return _uniquePriceCache[cacheKey];
            }

            // First fetch base floor (cached per unique name) so user can ALWAYS see roll premium vs floor!
            PriceSnapshot baseFloor = LookupUniquePriceCached(titleCased, league);
            if (baseFloor != null && baseFloor.CooldownSec > 0 && baseFloor.Samples.Count == 0) {
                return baseFloor;
            }
            string baseFloorTxt = (baseFloor != null && baseFloor.Samples.Count > 0)
                ? string.Format("{0:0.##} {1}", baseFloor.FloorPrice, baseFloor.Currency)
                : "";

            // Fast path: if unique floor is vendor trash (< 1c) and item isn't S-Tier (and not a Tablet with uses scaling), skip extra roll search!
            bool worthRollSearch = rollMods.Count > 0 &&
                (item.Category == "TABLET" || baseFloor == null || baseFloor.Samples.Count == 0 || baseFloor.FloorPriceChaos >= 1.0 || (assessment != null && assessment.Grade == "S"));

            // Single fast roll-matched search (top 3 highest-weight mods at ~85% tol) -> 1 API call instead of 4!
            PriceSnapshot snap = null;
            if (worthRollSearch) {
                var topMods = rollMods.GetRange(0, Math.Min(3, rollMods.Count));
                double tol = Math.Min(strictTol, 0.86);
                snap = ExecuteStatFilteredSearch(league, titleCased, null, item, topMods, tol, true);
                if (snap != null && snap.Samples.Count > 0) {
                    snap.IsRollMatched = true;
                    snap.MatchedFilterCount = topMods.Count;
                }
            }

            if (snap == null || snap.Samples.Count == 0) {
                // Fallback to base floor if no roll-matched listings found (or cooldown), flagging high rolls!
                int cd = snap != null ? snap.CooldownSec : 0;
                snap = new PriceSnapshot {
                    FetchedAt = DateTime.Now,
                    TotalListings = baseFloor != null ? baseFloor.TotalListings : 0,
                    FloorPrice = baseFloor != null ? baseFloor.FloorPrice : 0,
                    MedianPrice = baseFloor != null ? baseFloor.MedianPrice : 0,
                    FloorPriceChaos = baseFloor != null ? baseFloor.FloorPriceChaos : 0,
                    MedianPriceChaos = baseFloor != null ? baseFloor.MedianPriceChaos : 0,
                    FloorCurrency = baseFloor != null ? (baseFloor.FloorCurrency ?? baseFloor.Currency) : "",
                    Currency = baseFloor != null ? baseFloor.Currency : "",
                    Samples = baseFloor != null ? baseFloor.Samples : new List<PriceListing>(),
                    IsRollMatched = false,
                    IsAboveMarketRoll = (assessment != null && (assessment.Grade == "S" || assessment.Grade == "A")),
                    CooldownSec = cd
                };
            }

            snap.BaseFloorChaos = baseFloor != null ? baseFloor.FloorPriceChaos : 0;
            snap.BaseFloorText = baseFloorTxt;

            if (snap.Samples.Count > 0) {
                lock (_uniqueLock) {
                    _uniquePriceCache[cacheKey] = snap;
                }
            }
            return snap;
        }

        public PriceSnapshot LookupRollMatchedRarePrice(ParsedItem item, MatrixAssessment assessment, string league, double tol) {
            if (item == null || assessment == null || string.IsNullOrEmpty(league)) return null;

            string catOpt = MapCategoryToTradeOption(item.Category);
            var queryMods = new List<ScoredMod>();

            // EE2 Pseudo-Stat Aggregation for Rares:
            // Collapse individual elemental resistances into pseudo_total_elemental_resistance (much better market comps!)
            // and Life + 2*Str into pseudo_total_life!
            bool usePseudoEleRes = assessment.PseudoTotalEleRes >= 55;
            bool usePseudoLife = assessment.PseudoTotalLife >= 80;

            if (usePseudoEleRes) {
                queryMods.Add(new ScoredMod {
                    Name = "Total Ele Res",
                    TradeStatId = "pseudo.pseudo_total_elemental_resistance",
                    RolledValue = assessment.PseudoTotalEleRes,
                    Weight = 40,
                    ExactRoll = false
                });
            }
            if (usePseudoLife) {
                queryMods.Add(new ScoredMod {
                    Name = "Total Life",
                    TradeStatId = "pseudo.pseudo_total_life",
                    RolledValue = assessment.PseudoTotalLife,
                    Weight = 36,
                    ExactRoll = false
                });
            }

            foreach (var sm in assessment.ScoredMods) {
                if (string.IsNullOrEmpty(sm.TradeStatId)) continue;
                if (usePseudoEleRes && (sm.TradeStatId == "explicit.stat_2901986750" ||
                    sm.TradeStatId == "explicit.stat_3372524247" ||
                    sm.TradeStatId == "explicit.stat_4220027924" ||
                    sm.TradeStatId == "explicit.stat_1671376347")) continue;
                if (usePseudoLife && sm.TradeStatId == "explicit.stat_3299347043") continue;

                queryMods.Add(sm);
                if (queryMods.Count >= 4) break;
            }

            double effPdps = item.PhysicalDpsQ20 > 0 ? item.PhysicalDpsQ20 : item.PhysicalDps;
            double effDps = item.TotalDpsQ20 > 0 ? item.TotalDpsQ20 : item.TotalDps;
            int effDef = item.ArmourQ20 + item.EvasionQ20 + item.EnergyShieldQ20;
            if (queryMods.Count < 2 && effDps < 450 && effDef < 1500) {
                return null;
            }

            var keyParts = new List<string> { league, "RARE", catOpt, "PDPS" + Math.Floor(effPdps / 25.0), "DPS" + Math.Floor(effDps / 25.0) };
            foreach (var m in queryMods) keyParts.Add(m.TradeStatId + "=" + Math.Floor(m.RolledValue * tol));
            string cacheKey = string.Join("|", keyParts.ToArray());
            lock (_uniqueLock) {
                if (_uniquePriceCache.ContainsKey(cacheKey)) return _uniquePriceCache[cacheKey];
            }

            // Single fast roll-matched Rare search (no double retry loop that triggers 429s!)
            var snap = ExecuteStatFilteredSearch(league, null, catOpt, item, queryMods, tol, true);
            if (snap != null && snap.Samples.Count > 0) {
                snap.IsRollMatched = true;
                snap.MatchedFilterCount = queryMods.Count;
                lock (_uniqueLock) {
                    _uniquePriceCache[cacheKey] = snap;
                }
            }
            return snap;
        }

        // Smart On-Demand Price Check (Alt+W):
        // Picks ONLY market-valuable stats from StatMatrix (ignoring dead/filler/useless mods!),
        // uses relaxed roll thresholds (~85% -> ~78% -> ~75%) with progressive auto-relaxation so
        // real comparable listings are found instead of 0 exact-match results, and returns a live
        // pathofexile.com/trade2 URL ready to open with Alt+E!
        public class SmartFilterPlan {
            public List<ScoredMod> SelectedMods { get; set; }
            public int IgnoredModCount { get; set; }
            public string CategoryOption { get; set; }
            public string ExactBaseType { get; set; }
            public bool IncludePdps { get; set; }
            public double EffPdps { get; set; }
            public bool IncludeDps { get; set; }
            public double EffDps { get; set; }
            public bool IncludeDefenses { get; set; }
            public int EffAr { get; set; }
            public int EffEv { get; set; }
            public int EffEs { get; set; }

            public SmartFilterPlan() {
                SelectedMods = new List<ScoredMod>();
            }
        }

        public static SmartFilterPlan BuildSmartFilterPlan(ParsedItem item, MatrixAssessment assessment) {
            var plan = new SmartFilterPlan();
            if (item == null) return plan;

            plan.CategoryOption = MapCategoryToTradeOption(item.Category);
            plan.EffPdps = item.PhysicalDpsQ20 > 0 ? item.PhysicalDpsQ20 : item.PhysicalDps;
            plan.EffDps = item.TotalDpsQ20 > 0 ? item.TotalDpsQ20 : item.TotalDps;
            plan.EffAr = item.ArmourQ20 > 0 ? item.ArmourQ20 : item.Armour;
            plan.EffEv = item.EvasionQ20 > 0 ? item.EvasionQ20 : item.Evasion;
            plan.EffEs = item.EnergyShieldQ20 > 0 ? item.EnergyShieldQ20 : item.EnergyShield;
            plan.IncludePdps = plan.EffPdps >= 360;
            plan.IncludeDps = !plan.IncludePdps && plan.EffDps >= 420;
            bool isSmallArmour = plan.CategoryOption == "armour.helmet" || plan.CategoryOption == "armour.gloves" ||
                                 plan.CategoryOption == "armour.boots" || plan.CategoryOption == "armour.shield" ||
                                 plan.CategoryOption == "armour.buckler" || plan.CategoryOption == "armour.focus";
            int arMin = isSmallArmour ? 350 : 800;
            int evMin = isSmallArmour ? 350 : 800;
            int esMin = isSmallArmour ? 180 : 280;
            plan.IncludeDefenses = plan.EffAr >= arMin || plan.EffEv >= evMin || plan.EffEs >= esMin;

            if (assessment == null) return plan;

            // Sort scored mods by market weight descending so highest-value drivers come first!
            var ranked = new List<ScoredMod>();
            if (assessment.ScoredMods != null) {
                foreach (var sm in assessment.ScoredMods) {
                    if (string.IsNullOrEmpty(sm.TradeStatId)) continue;
                    // Ignore weak/filler mods (< 14 weight unless Unique or boolean/exact anchor)
                    bool isAnchor = sm.ExactRoll || sm.IsBoolean || sm.Tier == "T1" || sm.Tier == "T2" || sm.Weight >= 14.0;
                    if (!isAnchor && item.Rarity != ItemRarity.Unique) continue;
                    ranked.Add(sm);
                }
            }
            ranked.Sort((a, b) => b.Weight.CompareTo(a.Weight));

            // If item has Split-Identity (e.g. strong Attack + weak Caster filler), keep the dominant archetype only!
            string dropArchetype = null;
            if (assessment.HasSplitIdentity) {
                double atkW = 0, casW = 0;
                foreach (var sm in ranked) {
                    if (sm.Archetype == "attack") atkW += sm.Weight;
                    else if (sm.Archetype == "caster") casW += sm.Weight;
                }
                if (atkW >= casW * 1.25) dropArchetype = "caster";
                else if (casW >= atkW * 1.25) dropArchetype = "attack";
            }

            // Collapse resistances into Pseudo Total Ele Res (>= 28%) and Life+Str into Pseudo Total Life (>= 75)
            // so even single high Ele Res rolls (e.g. +32% Fire Res on GG boots) match ANY comparable Ele Res on Trade!
            bool usePseudoEleRes = item.Rarity == ItemRarity.Rare && assessment.PseudoTotalEleRes >= 28;
            bool usePseudoLife = item.Rarity == ItemRarity.Rare && assessment.PseudoTotalLife >= 75;
            var candidates = new List<ScoredMod>();

            if (usePseudoEleRes) {
                candidates.Add(new ScoredMod {
                    Name = "Total Ele Res",
                    TradeStatId = "pseudo.pseudo_total_elemental_resistance",
                    Tier = assessment.PseudoTotalEleRes >= 75 ? "T1" : (assessment.PseudoTotalEleRes >= 50 ? "T2" : "T2"),
                    Archetype = "defense",
                    RolledValue = assessment.PseudoTotalEleRes,
                    Weight = assessment.PseudoTotalEleRes >= 75 ? 44 : (assessment.PseudoTotalEleRes >= 50 ? 28 : 21),
                    ExactRoll = false
                });
            }
            if (usePseudoLife) {
                candidates.Add(new ScoredMod {
                    Name = "Total Life",
                    TradeStatId = "pseudo.pseudo_total_life",
                    Tier = assessment.PseudoTotalLife >= 115 ? "T1" : "T2",
                    Archetype = "defense",
                    RolledValue = assessment.PseudoTotalLife,
                    Weight = assessment.PseudoTotalLife >= 115 ? 40 : 25,
                    ExactRoll = false
                });
            }

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sm in ranked) {
                if (dropArchetype != null && string.Equals(sm.Archetype, dropArchetype, StringComparison.OrdinalIgnoreCase)) continue;
                if (usePseudoEleRes && (sm.TradeStatId == "explicit.stat_2901986750" ||
                    sm.TradeStatId == "explicit.stat_3372524247" ||
                    sm.TradeStatId == "explicit.stat_4220027924" ||
                    sm.TradeStatId == "explicit.stat_1671376347")) continue;
                if (usePseudoLife && sm.TradeStatId == "explicit.stat_3299347043") continue;
                // Keep local Phys % (explicit.stat_1509134228) so rune-inflated low-Phys% weapons don't dilute comps;
                // only suppress redundant local Flat Physical (explicit.stat_1940865751) when pDPS is already active.
                if (plan.IncludePdps && sm.TradeStatId == "explicit.stat_1940865751") continue;
                // On armour where equipment_filters.ev/ar/es is active, suppress redundant local Flat EV/AR/ES
                // (using slot-aware arMin/evMin/esMin!) so Chaos Res / Ele Res / Life / Armour->Ele are never evicted.
                if (plan.EffEv >= evMin && sm.TradeStatId == "explicit.stat_53045048") continue;
                if (plan.EffAr >= arMin && sm.TradeStatId == "explicit.stat_3484657501") continue;
                if (plan.EffEs >= esMin && sm.TradeStatId == "explicit.stat_4052037485") continue;
                // On small armour (Boots/Gloves/Helmet), equipment_filters.ar/ev/es ALREADY captures local % Armour/EV/ES;
                // suppressing redundant local % avoids double-filtering & frees a slot for resistances/rarity!
                if (isSmallArmour) {
                    if (plan.EffAr >= arMin && sm.TradeStatId == "explicit.stat_1062208444") continue;
                    if (plan.EffEv >= evMin && sm.TradeStatId == "explicit.stat_124859000") continue;
                    if (plan.EffEs >= esMin && sm.TradeStatId == "explicit.stat_4015621042") continue;
                }
                // On primarily Physical weapons (eDPS < 25% of pDPS), ignore minor stray Flat Elemental weapon rolls
                // so they don't steal Stat Filter slots from +Attack Skills / Bloodforged / Crit / Attack Speed!
                if (plan.IncludePdps && (plan.EffDps - plan.EffPdps) < plan.EffPdps * 0.25 &&
                    (sm.TradeStatId == "explicit.stat_3336890334" || sm.TradeStatId == "explicit.stat_709508406" || sm.TradeStatId == "explicit.stat_1037193709")) {
                    continue;
                }
                if (!seenIds.Add(sm.TradeStatId)) continue;

                ScoredMod picked = sm;
                // On Boots, Movement Speed is a discrete price tier (25% vs 30% vs 35%): keep exact tier in Step 1!
                if (string.Equals(item.Category, "BOOTS", StringComparison.OrdinalIgnoreCase) &&
                    sm.TradeStatId == "explicit.stat_2250533757" && sm.RolledValue >= 20) {
                    picked = new ScoredMod {
                        Name = sm.Name,
                        TradeStatId = sm.TradeStatId,
                        Tier = sm.Tier,
                        Archetype = sm.Archetype,
                        RolledValue = Math.Floor(sm.RolledValue / 5.0) * 5.0,
                        Weight = Math.Max(sm.Weight, 36),
                        ExactRoll = true,
                        IsBoolean = false,
                        RawLine = sm.RawLine
                    };
                } else if (isSmallArmour && (sm.TradeStatId == "explicit.stat_3484657501" || sm.TradeStatId == "explicit.stat_53045048")) {
                    // Even if OCR missed base AR/EV header on Boots/Gloves/Helmet, flat armour/evasion must rank below Chaos/Ele Res!
                    picked = new ScoredMod {
                        Name = sm.Name,
                        TradeStatId = sm.TradeStatId,
                        Tier = sm.Tier,
                        Archetype = sm.Archetype,
                        RolledValue = sm.RolledValue,
                        Weight = Math.Min(sm.Weight, 14.0),
                        ExactRoll = sm.ExactRoll,
                        IsBoolean = sm.IsBoolean,
                        RawLine = sm.RawLine
                    };
                }
                candidates.Add(picked);
            }

            candidates.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            bool isWeaponCat = !string.IsNullOrEmpty(plan.CategoryOption) && plan.CategoryOption.StartsWith("weapon.", StringComparison.OrdinalIgnoreCase);
            int maxStats = (item.Rarity == ItemRarity.Unique) ? 3 : (isWeaponCat ? 4 : 5);
            for (int i = 0; i < candidates.Count && plan.SelectedMods.Count < maxStats; i++) {
                plan.SelectedMods.Add(candidates[i]);
            }

            // Count how many item mods were deliberately ignored as useless/filler
            int totalItemMods = item.ModLines != null ? item.ModLines.Count : 0;
            int coveredMods = plan.SelectedMods.Count;
            if (usePseudoEleRes) coveredMods += 1;
            if (plan.IncludePdps) coveredMods += 1;
            plan.IgnoredModCount = Math.Max(assessment.DeadModsFound != null ? assessment.DeadModsFound.Count : 0, Math.Max(0, totalItemMods - coveredMods));
            return plan;
        }

        private static List<string> FormatAppliedFilters(SmartFilterPlan plan, List<ScoredMod> mods, double tol, bool includeEquip, string uniqueName, ParsedItem item, bool isCraftBase, string exactBaseUsed = null) {
            var labels = new List<string>();
            if (!string.IsNullOrEmpty(uniqueName)) {
                labels.Add(uniqueName);
            } else if (!string.IsNullOrEmpty(exactBaseUsed)) {
                labels.Add(exactBaseUsed);
            }
            if (isCraftBase && item != null) {
                labels.Add(item.BaseType ?? item.Category);
                if (item.ItemLevel.HasValue) labels.Add("iLvl>=" + item.ItemLevel.Value);
                return labels;
            }
            if (includeEquip && plan != null) {
                double eqTol = ComputeEquipTolerance(tol);
                bool isSmallArmour = plan.CategoryOption == "armour.helmet" || plan.CategoryOption == "armour.gloves" ||
                                     plan.CategoryOption == "armour.boots" || plan.CategoryOption == "armour.shield" ||
                                     plan.CategoryOption == "armour.buckler" || plan.CategoryOption == "armour.focus";
                int arMin = isSmallArmour ? 350 : 800;
                int evMin = isSmallArmour ? 350 : 800;
                int esMin = isSmallArmour ? 180 : 280;
                if (plan.IncludePdps) labels.Add("pDPS>=" + Math.Floor(plan.EffPdps * eqTol).ToString("0"));
                else if (plan.IncludeDps) labels.Add("DPS>=" + Math.Floor(plan.EffDps * eqTol).ToString("0"));
                if (plan.EffEs >= esMin) labels.Add("ES>=" + Math.Floor(plan.EffEs * eqTol).ToString("0"));
                if (plan.EffAr >= arMin) labels.Add("AR>=" + Math.Floor(plan.EffAr * eqTol).ToString("0"));
                if (plan.EffEv >= evMin) labels.Add("EV>=" + Math.Floor(plan.EffEv * eqTol).ToString("0"));
            }
            if (mods != null) {
                foreach (var sm in mods) {
                    string shortN = sm.Name
                        .Replace(" (Jewel)", "")
                        .Replace(" (Local)", "")
                        .Replace(" (Global)", "")
                        .Replace("+Level of All ", "+")
                        .Replace("Maximum Life", "Life")
                        .Replace("Maximum Energy Shield", "ES")
                        .Replace("Chaos Resistance", "Chaos Res")
                        .Replace("All Elemental Resistances", "All Res")
                        .Replace("Movement Speed", "MS")
                        .Replace("Attack Speed %", "Atk Spd")
                        .Replace("Cast Speed %", "Cast Spd")
                        .Replace("Critical Damage Bonus %", "Crit Dmg")
                        .Replace("Critical Hit Chance %", "Crit%")
                        .Replace("Flat Physical Damage to Attacks", "Flat Phys")
                        .Replace("Damage with Swords %", "Sword Dmg")
                        .Replace("Global Physical Damage %", "Phys Dmg")
                        .Replace("Elemental Damage with Attacks %", "Ele Atk%")
                        .Replace("Elemental Damage %", "Ele Dmg%")
                        .Replace("Lightning Damage %", "Light Dmg%")
                        .Replace("Fire Damage %", "Fire Dmg%")
                        .Replace("Cold Damage %", "Cold Dmg%")
                        .Replace("Chaos Damage %", "Chaos Dmg%")
                        .Replace("Bleeding Magnitude %", "Bleed%")
                        .Replace("Shock Magnitude %", "Shock%")
                        .Replace("Cooldown Recovery Rate %", "CDR%")
                        .Replace("Physical Attack Mana Leech %", "Mana Leech")
                        .Replace("Physical Attack Life Leech %", "Life Leech");
                    if (sm.IsBoolean) {
                        labels.Add(shortN);
                    } else {
                        double minV = sm.ExactRoll ? Math.Floor(sm.RolledValue) : Math.Max(1, Math.Floor(sm.RolledValue * tol));
                        labels.Add(string.Format("{0}>={1:0.#}", shortN, minV));
                    }
                }
            }
            return labels;
        }

        public PriceSnapshot SmartPriceCheckItem(ParsedItem item, MatrixAssessment assessment, string league) {
            var empty = new PriceSnapshot { FetchedAt = DateTime.Now, AppliedFilters = new List<string>() };
            if (item == null || string.IsNullOrEmpty(league)) {
                empty.Error = UiText.T("No item to price check", "Нет предмета для прайсчека");
                return empty;
            }

            EnsureUniqueCatalogLoaded();

            // Case 1: Unique item -> roll-matched search on top valued mods (~85%) with auto-fallback to base floor
            if (item.Rarity == ItemRarity.Unique) {
                string officialName;
                bool matchedCatalog = TryMatchOfficialUniqueFromItem(item, out officialName);
                if (!matchedCatalog && UniqueCatalogCount > 100) {
                    empty.Error = UiText.T(
                        "Unique name not verified in catalog ('" + (item.Title ?? "") + "') - re-hover and press F2",
                        "Имя уника не найдено в каталоге ('" + (item.Title ?? "") + "') — наведи точнее и повтори F2");
                    return empty;
                }
                string lookupName = matchedCatalog ? officialName : ToPoeTitleCase(item.Title);
                var plan = BuildSmartFilterPlan(item, assessment);
                PriceSnapshot baseFloor = LookupUniquePriceCached(lookupName, league);
                string baseFloorTxt = (baseFloor != null && baseFloor.Samples.Count > 0)
                    ? string.Format("{0:0.##} {1}", baseFloor.FloorPrice, baseFloor.Currency)
                    : "";

                var uniqueMods = new List<ScoredMod>();
                if (item.Category == "TABLET" && item.TabletUsesRemaining.HasValue && item.TabletUsesRemaining.Value > 0) {
                    uniqueMods.Add(new ScoredMod {
                        Name = "Uses",
                        TradeStatId = "pseudo.pseudo_number_of_uses_remaining",
                        Tier = "T1",
                        RolledValue = item.TabletUsesRemaining.Value,
                        Weight = 99,
                        ExactRoll = true
                    });
                }
                foreach (var sm in plan.SelectedMods) {
                    if (uniqueMods.Count >= 3) break;
                    uniqueMods.Add(sm);
                }

                if (uniqueMods.Count > 0) {
                    var rollMods = uniqueMods.GetRange(0, Math.Min(3, uniqueMods.Count));
                    var snap = ExecuteStatFilteredSearch(league, lookupName, null, item, rollMods, 0.85, true);
                    if (snap != null && snap.Samples.Count > 0) {
                        snap.IsRollMatched = true;
                        snap.MatchedFilterCount = rollMods.Count;
                        snap.AppliedFilters = FormatAppliedFilters(plan, rollMods, 0.85, true, lookupName, item, false);
                        snap.IgnoredModCount = plan.IgnoredModCount;
                        snap.ToleranceUsed = 0.85;
                        snap.RelaxationStep = 1;
                        snap.BaseFloorChaos = baseFloor != null ? baseFloor.FloorPriceChaos : 0;
                        snap.BaseFloorText = baseFloorTxt;
                        return snap;
                    }
                    // Step 2: drop to top 1–2 highest-weight rolls at 80%
                    if (rollMods.Count > 1 && (snap == null || snap.CooldownSec == 0)) {
                        var coreMods = rollMods.GetRange(0, Math.Min(2, rollMods.Count - 1));
                        var snap2 = ExecuteStatFilteredSearch(league, lookupName, null, item, coreMods, 0.80, false);
                        if (snap2 != null && snap2.Samples.Count > 0) {
                            snap2.IsRollMatched = true;
                            snap2.MatchedFilterCount = coreMods.Count;
                            snap2.AppliedFilters = FormatAppliedFilters(plan, coreMods, 0.80, false, lookupName, item, false);
                            snap2.IgnoredModCount = plan.IgnoredModCount;
                            snap2.ToleranceUsed = 0.80;
                            snap2.RelaxationStep = 2;
                            snap2.BaseFloorChaos = baseFloor != null ? baseFloor.FloorPriceChaos : 0;
                            snap2.BaseFloorText = baseFloorTxt;
                            return snap2;
                        }
                    }
                }
                if (baseFloor != null) {
                    baseFloor.AppliedFilters = new List<string> { lookupName + UiText.T(" (base)", " (база)") };
                    baseFloor.IgnoredModCount = plan.IgnoredModCount;
                    baseFloor.RelaxationStep = 3;
                    baseFloor.ToleranceUsed = 0;
                    return baseFloor;
                }
                empty.Error = UiText.T("Unique '" + lookupName + "' not found on trade", "Уник '" + lookupName + "' не найден на трейде");
                return empty;
            }

            // Case 1B: Waystone (Map) -> official PoE2 map_filters (Tier, IIR, Pack Size, Monster Rarity/Effectiveness, Revives)
            if (string.Equals(item.Category, "WAYSTONE", StringComparison.OrdinalIgnoreCase)) {
                return ExecuteSmartWaystoneSearch(league, item);
            }

            // Case 1C: Tablet (Normal/Magic/Rare across all 8 types) -> exact base type + Uses remaining + top valued mods!
            if (string.Equals(item.Category, "TABLET", StringComparison.OrdinalIgnoreCase)) {
                return ExecuteSmartTabletSearch(league, item, assessment);
            }

            // Case 2: Normal / Magic high-iLvl crafting base -> search exact base type + iLvl!
            if ((item.Rarity == ItemRarity.Normal || item.Rarity == ItemRarity.Magic) && !string.IsNullOrEmpty(item.BaseType)) {
                var baseSnap = ExecuteCraftBaseSearch(league, item);
                if (baseSnap != null) {
                    baseSnap.IsBaseCraftSearch = true;
                    if (baseSnap.AppliedFilters == null || baseSnap.AppliedFilters.Count == 0) {
                        baseSnap.AppliedFilters = FormatAppliedFilters(null, null, 1.0, false, null, item, true);
                    }
                    baseSnap.RelaxationStep = 1;
                    baseSnap.ToleranceUsed = 1.0;
                    return baseSnap;
                }
            }

            // Case 3: Rare (or mod-scored Magic) -> smart valued-stats search with 3-step progressive relaxation!
            var rPlan = BuildSmartFilterPlan(item, assessment);
            bool useRuBase = ShouldUseRussianTrade(item, item.BaseType);
            string officialBase;
            if (!string.IsNullOrEmpty(item.BaseType) &&
                TryMatchOfficialBaseType(item.BaseType, useRuBase, out officialBase) &&
                ShouldUseExactBaseType(rPlan.CategoryOption, officialBase)) {
                rPlan.ExactBaseType = officialBase;
            }
            if (rPlan.SelectedMods.Count == 0 && !rPlan.IncludePdps && !rPlan.IncludeDps && !rPlan.IncludeDefenses) {
                empty.Error = UiText.T("No valuable market stats found (all mods are filler)", "Нет ценных рыночных статов для поиска (все статы мусорные)");
                empty.IgnoredModCount = item.ModLines != null ? item.ModLines.Count : 0;
                return empty;
            }

            // Step 1: Exact Base Type (when relevant, e.g. Greatsword / Breach Ring) + top valuable stats (up to 4) at 85% + equipment pDPS/Def
            double tol1 = 0.85;
            var mods1 = new List<ScoredMod>(rPlan.SelectedMods);
            var s1 = ExecuteStatFilteredSearch(league, null, rPlan.CategoryOption, item, mods1, tol1, true, rPlan.ExactBaseType);
            if (s1 != null && (s1.Samples.Count > 0 || s1.CooldownSec > 0)) {
                s1.IsRollMatched = true;
                s1.MatchedFilterCount = mods1.Count;
                s1.AppliedFilters = FormatAppliedFilters(rPlan, mods1, tol1, true, null, item, false, rPlan.ExactBaseType);
                s1.IgnoredModCount = rPlan.IgnoredModCount;
                s1.RelaxationStep = 1;
                s1.ToleranceUsed = tol1;
                return s1;
            }

            // Step 2 (Auto-Relax): drop exact base -> category & drop weakest stat (keep top 2-3 core drivers) at 78% tolerance
            double tol2 = 0.78;
            var mods2 = mods1.Count >= 3 ? mods1.GetRange(0, mods1.Count - 1) : new List<ScoredMod>(mods1);
            var s2 = ExecuteStatFilteredSearch(league, null, rPlan.CategoryOption, item, mods2, tol2, true, null);
            if (s2 != null && (s2.Samples.Count > 0 || s2.CooldownSec > 0)) {
                s2.IsRollMatched = true;
                s2.MatchedFilterCount = mods2.Count;
                s2.AppliedFilters = FormatAppliedFilters(rPlan, mods2, tol2, true, null, item, false, null);
                s2.IgnoredModCount = rPlan.IgnoredModCount + (mods1.Count - mods2.Count);
                s2.RelaxationStep = 2;
                s2.ToleranceUsed = tol2;
                return s2;
            }

            // Step 3 (Broad Anchor Fallback): keep only top 1-2 highest-value anchor stats at 75%
            double tol3 = 0.75;
            int keepCnt = Math.Min(2, Math.Max(1, mods2.Count - 1));
            var mods3 = mods2.Count > 0 ? mods2.GetRange(0, keepCnt) : new List<ScoredMod>();
            bool useEq3 = rPlan.IncludePdps || rPlan.IncludeDps || rPlan.IncludeDefenses || mods3.Count <= 1;
            var s3 = ExecuteStatFilteredSearch(league, null, rPlan.CategoryOption, item, mods3, tol3, useEq3, null);
            if (s3 != null) {
                s3.IsRollMatched = s3.Samples.Count > 0;
                s3.MatchedFilterCount = mods3.Count;
                s3.AppliedFilters = FormatAppliedFilters(rPlan, mods3, tol3, useEq3, null, item, false, null);
                s3.IgnoredModCount = rPlan.IgnoredModCount + Math.Max(0, mods1.Count - mods3.Count);
                s3.RelaxationStep = 3;
                s3.ToleranceUsed = tol3;
                return s3;
            }

            return empty;
        }

        private PriceSnapshot ExecuteSmartWaystoneSearch(string league, ParsedItem item) {
            int tier = item.WaystoneTier > 0 ? item.WaystoneTier : (item.MonsterLevel >= 65 ? item.MonsterLevel - 64 : 15);
            bool useRu = ShouldUseRussianTrade(item, item.BaseType);
            string host = GetTradeBaseUrl(useRu);

            for (int step = 1; step <= 3; step++) {
                double tol = step == 1 ? 0.85 : (step == 2 ? 0.78 : 1.0);
                var mapParts = new List<string>();
                var labels = new List<string>();
                mapParts.Add(string.Format("\"map_tier\":{{\"min\":{0},\"max\":{0}}}", tier));
                labels.Add("T" + tier);

                if (step <= 2) {
                    if (item.MapItemRarity >= 30) {
                        int v = (int)Math.Floor(item.MapItemRarity * tol);
                        mapParts.Add("\"map_iir\":{\"min\":" + v + "}");
                        labels.Add("IIR>=" + v + "%");
                    }
                    if (item.MapPackSize >= 15) {
                        int v = (int)Math.Floor(item.MapPackSize * tol);
                        mapParts.Add("\"map_packsize\":{\"min\":" + v + "}");
                        labels.Add("Pack>=" + v + "%");
                    }
                }
                if (step == 1) {
                    if (item.MapMonsterRarity >= 40) {
                        int v = (int)Math.Floor(item.MapMonsterRarity * tol);
                        mapParts.Add("\"map_rare_monsters\":{\"min\":" + v + "}");
                        labels.Add("MRar>=" + v + "%");
                    }
                    if (item.MapMonsterEffectiveness >= 20) {
                        int v = (int)Math.Floor(item.MapMonsterEffectiveness * tol);
                        mapParts.Add("\"map_magic_monsters\":{\"min\":" + v + "}");
                        labels.Add("MEff>=" + v + "%");
                    }
                    if (item.MapRevives.HasValue && item.MapRevives.Value >= 2) {
                        mapParts.Add("\"map_revives\":{\"min\":" + item.MapRevives.Value + "}");
                        labels.Add("Rev>=" + item.MapRevives.Value);
                    }
                }

                // Skip redundant step 1/2 if no extra juice filters exist beyond tier
                if (step < 3 && mapParts.Count == 1) continue;

                var miscParts = new List<string> { "\"mirrored\":{\"option\":\"false\"}" };
                if (!item.IsCorrupted) miscParts.Add("\"corrupted\":{\"option\":\"false\"}");

                string postBody = "{\"query\":{\"status\":{\"option\":\"securable\"},\"stats\":[{\"type\":\"and\",\"filters\":[]}],\"filters\":{"
                    + "\"trade_filters\":{\"filters\":{\"collapse\":{\"option\":\"true\"}}},"
                    + "\"type_filters\":{\"filters\":{\"category\":{\"option\":\"map.waystone\"}}},"
                    + "\"map_filters\":{\"filters\":{" + string.Join(",", mapParts.ToArray()) + "}},"
                    + "\"misc_filters\":{\"filters\":{" + string.Join(",", miscParts.ToArray()) + "}}"
                    + "}},\"sort\":{\"price\":\"asc\"}}";

                var snap = new PriceSnapshot { FetchedAt = DateTime.Now, AppliedFilters = labels, RelaxationStep = step, ToleranceUsed = tol };
                try {
                    string searchUrl = host + "/api/trade2/search/poe2/" + Uri.EscapeDataString(league);
                    string searchRaw = HttpPostJsonWithRateLimit(searchUrl, postBody, "search");
                    var searchObj = Json.DeserializeObject(searchRaw) as Dictionary<string, object>;
                    if (searchObj != null && searchObj.ContainsKey("result")) {
                        snap.TotalListings = searchObj.ContainsKey("total") ? Convert.ToInt32(searchObj["total"]) : 0;
                        string qid = searchObj.ContainsKey("id") ? Convert.ToString(searchObj["id"]) : "";
                        snap.QueryId = qid;
                        if (!string.IsNullOrEmpty(qid)) {
                            snap.TradeUrl = host + "/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + Uri.EscapeDataString(qid);
                        }
                        var resultArr = searchObj["result"] as object[];
                        if (resultArr != null && resultArr.Length > 0) {
                            FetchTopListingsIntoSnapshot(qid, resultArr, "Waystone T" + tier, snap, host);
                            if (snap.Samples.Count > 0) {
                                snap.IsRollMatched = step < 3;
                                return snap;
                            }
                        }
                    }
                } catch (RateLimitCooldownException rlex) {
                    snap.CooldownSec = rlex.CooldownSeconds;
                    snap.Error = rlex.Message;
                    return snap;
                } catch (Exception ex) {
                    snap.Error = ex.Message;
                    Logger.Warn("Waystone search failed: " + ex.Message);
                    return snap;
                }
            }
            return new PriceSnapshot {
                FetchedAt = DateTime.Now,
                AppliedFilters = new List<string> { "T" + tier },
                Error = UiText.T("No comparable Waystone listings found", "Аналогичных карт на трейде не найдено")
            };
        }

        private PriceSnapshot ExecuteSmartTabletSearch(string league, ParsedItem item, MatrixAssessment assessment) {
            var plan = BuildSmartFilterPlan(item, assessment);
            bool useRu = ShouldUseRussianTrade(item, item.BaseType);
            string officialBase;
            string exactBase = TryMatchOfficialBaseType(item.BaseType, useRu, out officialBase)
                ? officialBase
                : (useRu ? (item.BaseType ?? "").Trim() : ToPoeTitleCase((item.BaseType ?? "").Trim()));
            if (string.IsNullOrEmpty(exactBase)) exactBase = null;

            int uses = item.TabletUsesRemaining.HasValue ? item.TabletUsesRemaining.Value : 0;
            Func<int, ScoredMod> makeUsesMod = (minU) => new ScoredMod {
                Name = "Uses",
                TradeStatId = "pseudo.pseudo_number_of_uses_remaining",
                Tier = "T1",
                RolledValue = Math.Max(1, minU),
                Weight = 99,
                ExactRoll = true
            };

            // Step 1: Exact Tablet type + exact Uses remaining + up to 3 top valued mods at 85%
            var mods1 = new List<ScoredMod>();
            if (uses > 0) mods1.Add(makeUsesMod(uses));
            for (int i = 0; i < plan.SelectedMods.Count && mods1.Count < 4; i++) mods1.Add(plan.SelectedMods[i]);
            if (mods1.Count > 0) {
                var s1 = ExecuteStatFilteredSearch(league, null, "map.tablet", item, mods1, 0.85, false, exactBase);
                if (s1 != null && (s1.Samples.Count > 0 || s1.CooldownSec > 0)) {
                    s1.IsRollMatched = plan.SelectedMods.Count > 0;
                    s1.MatchedFilterCount = mods1.Count;
                    s1.AppliedFilters = FormatAppliedFilters(plan, mods1, 0.85, false, null, item, false, exactBase);
                    s1.IgnoredModCount = plan.IgnoredModCount;
                    s1.RelaxationStep = 1;
                    s1.ToleranceUsed = 0.85;
                    return s1;
                }
            }

            // Step 2: Exact Tablet type + Uses (exact or -1 if >=4) + top 1-2 mods at 78%
            if (plan.SelectedMods.Count >= 1) {
                var mods2 = new List<ScoredMod>();
                int u2 = uses >= 4 ? uses - 1 : uses;
                if (u2 > 0) mods2.Add(makeUsesMod(u2));
                int takeM = Math.Max(1, Math.Min(2, plan.SelectedMods.Count - 1));
                for (int i = 0; i < takeM; i++) mods2.Add(plan.SelectedMods[i]);
                var s2 = ExecuteStatFilteredSearch(league, null, "map.tablet", item, mods2, 0.78, false, exactBase);
                if (s2 != null && (s2.Samples.Count > 0 || s2.CooldownSec > 0)) {
                    s2.IsRollMatched = true;
                    s2.MatchedFilterCount = mods2.Count;
                    s2.AppliedFilters = FormatAppliedFilters(plan, mods2, 0.78, false, null, item, false, exactBase);
                    s2.IgnoredModCount = plan.IgnoredModCount + Math.Max(0, plan.SelectedMods.Count - takeM);
                    s2.RelaxationStep = 2;
                    s2.ToleranceUsed = 0.78;
                    return s2;
                }
            }

            // Step 3: Base Tablet floor AT THE SAME REMAINING USES (never mix 1-use cheap tablets with 10-use!)
            var mods3 = new List<ScoredMod>();
            if (uses > 0) mods3.Add(makeUsesMod(uses));
            var s3 = ExecuteStatFilteredSearch(league, null, "map.tablet", item, mods3, 1.0, false, exactBase);
            if (s3 != null) {
                s3.IsBaseCraftSearch = true;
                s3.AppliedFilters = FormatAppliedFilters(plan, mods3, 1.0, false, null, item, false, exactBase);
                s3.IgnoredModCount = plan.IgnoredModCount + plan.SelectedMods.Count;
                s3.RelaxationStep = 3;
                s3.ToleranceUsed = 1.0;
                return s3;
            }
            return new PriceSnapshot {
                FetchedAt = DateTime.Now,
                AppliedFilters = new List<string> { exactBase ?? "Tablet" },
                Error = UiText.T("No comparable Tablet listings found", "Аналогичных табличек на трейде не найдено")
            };
        }

        private PriceSnapshot ExecuteCraftBaseSearch(string league, ParsedItem item) {
            var snap = new PriceSnapshot { FetchedAt = DateTime.Now, AppliedFilters = new List<string>() };
            try {
                bool useRu = ShouldUseRussianTrade(item, item.BaseType);
                string rawBase = (item.BaseType ?? "").Trim();
                string officialBase;
                bool matchedBase = TryMatchOfficialBaseType(rawBase, useRu, out officialBase);
                string catOpt = MapCategoryToTradeOption(item.Category);
                if (!matchedBase && string.IsNullOrEmpty(catOpt)) return null;

                string displayBase = matchedBase ? officialBase : (item.Category ?? rawBase);
                snap.AppliedFilters.Add(displayBase);
                if (item.ItemLevel.HasValue) snap.AppliedFilters.Add("iLvl>=" + item.ItemLevel.Value);

                var miscParts = new List<string>();
                miscParts.Add("\"mirrored\":{\"option\":\"false\"}");
                if (!item.IsCorrupted) miscParts.Add("\"corrupted\":{\"option\":\"false\"}");
                if (item.ItemLevel.HasValue && item.ItemLevel.Value >= 60) {
                    miscParts.Add("\"ilvl\":{\"min\":" + item.ItemLevel.Value + "}");
                }

                var typeFilterParts = new List<string> { "\"rarity\":{\"option\":\"nonunique\"}" };
                string typeField = "";
                if (matchedBase) {
                    string safeBase = officialBase.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    typeField = "\"type\":\"" + safeBase + "\",";
                } else {
                    typeFilterParts.Add("\"category\":{\"option\":\"" + catOpt + "\"}");
                }

                string host = GetTradeBaseUrl(useRu);
                string postBody = "{\"query\":{\"status\":{\"option\":\"securable\"}," + typeField + "\"stats\":[{\"type\":\"and\",\"filters\":[]}],\"filters\":{\"trade_filters\":{\"filters\":{\"collapse\":{\"option\":\"true\"}}},\"type_filters\":{\"filters\":{" + string.Join(",", typeFilterParts.ToArray()) + "}},\"misc_filters\":{\"filters\":{" + string.Join(",", miscParts.ToArray()) + "}}}},\"sort\":{\"price\":\"asc\"}}";
                string searchUrl = host + "/api/trade2/search/poe2/" + Uri.EscapeDataString(league);
                string searchRaw = HttpPostJsonWithRateLimit(searchUrl, postBody, "search");
                var searchObj = Json.DeserializeObject(searchRaw) as Dictionary<string, object>;
                if (searchObj == null || !searchObj.ContainsKey("result")) return snap;

                snap.TotalListings = searchObj.ContainsKey("total") ? Convert.ToInt32(searchObj["total"]) : 0;
                string qid = searchObj.ContainsKey("id") ? Convert.ToString(searchObj["id"]) : "";
                snap.QueryId = qid;
                if (!string.IsNullOrEmpty(qid)) {
                    snap.TradeUrl = host + "/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + Uri.EscapeDataString(qid);
                }
                var resultArr = searchObj["result"] as object[];
                if (resultArr == null || resultArr.Length == 0) return snap;

                FetchTopListingsIntoSnapshot(qid, resultArr, displayBase, snap, host);
            } catch (RateLimitCooldownException rlex) {
                snap.CooldownSec = rlex.CooldownSeconds;
                snap.Error = rlex.Message;
            } catch (Exception ex) {
                snap.Error = ex.Message;
                Logger.Warn("Craft base search failed: " + ex.Message);
            }
            return snap;
        }

        private void FetchTopListingsIntoSnapshot(string qid, object[] resultArr, string fallbackName, PriceSnapshot snap, string host = "https://www.pathofexile.com") {
            int take = Math.Min(6, resultArr.Length);
            var ids = new List<string>();
            for (int i = 0; i < take; i++) ids.Add(Convert.ToString(resultArr[i]));

            string fetchUrl = host + "/api/trade2/fetch/" + string.Join(",", ids.ToArray())
                            + "?query=" + Uri.EscapeDataString(qid) + "&realm=poe2";
            string fetchRaw = HttpGetWithRateLimit(fetchUrl, "fetch");
            var fetchObj = Json.DeserializeObject(fetchRaw) as Dictionary<string, object>;
            if (fetchObj != null && fetchObj.ContainsKey("result")) {
                var items = fetchObj["result"] as object[];
                var seenAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (items != null) {
                    foreach (object itObj in items) {
                        var entry = itObj as Dictionary<string, object>;
                        if (entry == null) continue;
                        var listing = entry.ContainsKey("listing") ? entry["listing"] as Dictionary<string, object> : null;
                        if (listing == null || !listing.ContainsKey("price")) continue;

                        if (listing.ContainsKey("account")) {
                            var acc = listing["account"] as Dictionary<string, object>;
                            if (acc != null && acc.ContainsKey("name")) {
                                string accName = Convert.ToString(acc["name"]);
                                if (!string.IsNullOrEmpty(accName) && !seenAccounts.Add(accName)) continue;
                            }
                        }

                        var price = listing["price"] as Dictionary<string, object>;
                        if (price == null || !price.ContainsKey("amount") || !price.ContainsKey("currency")) continue;
                        double amt = Convert.ToDouble(price["amount"]);
                        string curr = Convert.ToString(price["currency"]);
                        snap.Samples.Add(new PriceListing {
                            ItemName = fallbackName ?? "",
                            Amount = amt,
                            Currency = curr,
                            ChaosValue = CurrentRates.ToChaos(amt, curr)
                        });
                    }
                }
            }

            if (snap.Samples.Count > 0) {
                var sortedSamples = new List<PriceListing>(snap.Samples);
                sortedSamples.Sort((a, b) => a.ChaosValue.CompareTo(b.ChaosValue));
                int floorIdx = sortedSamples.Count >= 3 ? 1 : 0;
                int medIdx = sortedSamples.Count / 2;
                snap.FloorCurrency = sortedSamples[floorIdx].Currency;
                snap.Currency = sortedSamples[medIdx].Currency;
                snap.FloorPrice = sortedSamples[floorIdx].Amount;
                snap.FloorPriceChaos = sortedSamples[floorIdx].ChaosValue;
                snap.MedianPrice = sortedSamples[medIdx].Amount;
                snap.MedianPriceChaos = sortedSamples[medIdx].ChaosValue;
            }
        }

        private PriceSnapshot ExecuteStatFilteredSearch(
            string league,
            string uniqueName,
            string categoryOption,
            ParsedItem item,
            List<ScoredMod> mods,
            double tol,
            bool includeEquipFilters,
            string exactBaseType = null) {

            var snap = new PriceSnapshot { FetchedAt = DateTime.Now };
            try {
                var filterJsonParts = new List<string>();
                foreach (var sm in mods) {
                    if (string.IsNullOrEmpty(sm.TradeStatId)) continue;
                    int pipeIdx = sm.TradeStatId.IndexOf('|');
                    if (pipeIdx > 0) {
                        string baseId = sm.TradeStatId.Substring(0, pipeIdx);
                        string optVal = sm.TradeStatId.Substring(pipeIdx + 1);
                        filterJsonParts.Add(string.Format("{{\"id\":\"{0}\",\"value\":{{\"option\":{1}}}}}", baseId, optVal));
                    } else if (sm.IsBoolean) {
                        filterJsonParts.Add(string.Format("{{\"id\":\"{0}\"}}", sm.TradeStatId));
                    } else {
                        double minVal = sm.ExactRoll ? Math.Floor(sm.RolledValue) : Math.Max(1, Math.Floor(sm.RolledValue * tol));
                        filterJsonParts.Add(string.Format("{{\"id\":\"{0}\",\"value\":{{\"min\":{1}}}}}",
                            sm.TradeStatId, minVal.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    }
                }

                var queryParts = new List<string>();
                queryParts.Add("\"status\":{\"option\":\"securable\"}");
                if (!string.IsNullOrEmpty(uniqueName)) {
                    string safeName = uniqueName.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    queryParts.Add("\"name\":\"" + safeName + "\"");
                } else if (!string.IsNullOrEmpty(exactBaseType)) {
                    string safeBase = exactBaseType.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    queryParts.Add("\"type\":\"" + safeBase + "\"");
                }
                queryParts.Add("\"stats\":[{\"type\":\"and\",\"filters\":[" + string.Join(",", filterJsonParts.ToArray()) + "]}]");

                var nestedFilters = new List<string>();

                // EE2 Anti-Price-Fixer: server-side collapse listings by account!
                nestedFilters.Add("\"trade_filters\":{\"filters\":{\"collapse\":{\"option\":\"true\"}}}");

                // Type filters: category (when exactBaseType is not set) + nonunique for Rares (so cheap Uniques don't pollute Rare comps!)
                var typeParts = new List<string>();
                if (string.IsNullOrEmpty(exactBaseType) && !string.IsNullOrEmpty(categoryOption)) {
                    typeParts.Add("\"category\":{\"option\":\"" + categoryOption + "\"}");
                }
                if (string.IsNullOrEmpty(uniqueName) && item != null && item.Rarity == ItemRarity.Rare) {
                    typeParts.Add("\"rarity\":{\"option\":\"nonunique\"}");
                }
                if (typeParts.Count > 0) {
                    nestedFilters.Add("\"type_filters\":{\"filters\":{" + string.Join(",", typeParts.ToArray()) + "}}");
                }

                // Misc filters (EE2): exclude mirrored items; for clean uncorrupted Uniques exclude bricked corrupted listings!
                var miscParts = new List<string>();
                miscParts.Add("\"mirrored\":{\"option\":\"false\"}");
                if (!string.IsNullOrEmpty(uniqueName) && item != null && !item.IsCorrupted) {
                    miscParts.Add("\"corrupted\":{\"option\":\"false\"}");
                }
                nestedFilters.Add("\"misc_filters\":{\"filters\":{" + string.Join(",", miscParts.ToArray()) + "}}");

                // Equipment filters using Q20-normalized stats (unified eqTol so UI card == Trade API!)
                if (includeEquipFilters && item != null) {
                    double eqTol = ComputeEquipTolerance(tol);
                    var eqParts = new List<string>();
                    double effPdps = item.PhysicalDpsQ20 > 0 ? item.PhysicalDpsQ20 : item.PhysicalDps;
                    double effDps = item.TotalDpsQ20 > 0 ? item.TotalDpsQ20 : item.TotalDps;
                    int effAr = item.ArmourQ20 > 0 ? item.ArmourQ20 : item.Armour;
                    int effEv = item.EvasionQ20 > 0 ? item.EvasionQ20 : item.Evasion;
                    int effEs = item.EnergyShieldQ20 > 0 ? item.EnergyShieldQ20 : item.EnergyShield;

                    bool isSmallArmour = categoryOption == "armour.helmet" || categoryOption == "armour.gloves" ||
                                         categoryOption == "armour.boots" || categoryOption == "armour.shield" ||
                                         categoryOption == "armour.buckler" || categoryOption == "armour.focus";
                    int arMin = isSmallArmour ? 350 : 800;
                    int evMin = isSmallArmour ? 350 : 800;
                    int esMin = isSmallArmour ? 180 : 280;
                    if (effPdps >= 360) {
                        eqParts.Add("\"pdps\":{\"min\":" + Math.Floor(effPdps * eqTol).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                    } else if (effDps >= 420) {
                        eqParts.Add("\"dps\":{\"min\":" + Math.Floor(effDps * eqTol).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                    }
                    if (effAr >= arMin) {
                        eqParts.Add("\"ar\":{\"min\":" + Math.Floor(effAr * eqTol).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                    }
                    if (effEv >= evMin) {
                        eqParts.Add("\"ev\":{\"min\":" + Math.Floor(effEv * eqTol).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                    }
                    if (effEs >= esMin) {
                        eqParts.Add("\"es\":{\"min\":" + Math.Floor(effEs * eqTol).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                    }
                    if (item.SocketCount >= 2) {
                        eqParts.Add("\"rune_sockets\":{\"min\":" + item.SocketCount + "}");
                    }
                    if (eqParts.Count > 0) {
                        nestedFilters.Add("\"equipment_filters\":{\"filters\":{" + string.Join(",", eqParts.ToArray()) + "}}");
                    }
                }
                if (nestedFilters.Count > 0) {
                    queryParts.Add("\"filters\":{" + string.Join(",", nestedFilters.ToArray()) + "}");
                }

                bool useRu = ShouldUseRussianTrade(item, uniqueName);
                string host = GetTradeBaseUrl(useRu);
                string postBody = "{\"query\":{" + string.Join(",", queryParts.ToArray()) + "},\"sort\":{\"price\":\"asc\"}}";
                string searchUrl = host + "/api/trade2/search/poe2/" + Uri.EscapeDataString(league);
                string searchRaw = HttpPostJsonWithRateLimit(searchUrl, postBody, "search");

                var searchObj = Json.DeserializeObject(searchRaw) as Dictionary<string, object>;
                if (searchObj == null || !searchObj.ContainsKey("result")) return snap;

                snap.TotalListings = searchObj.ContainsKey("total") ? Convert.ToInt32(searchObj["total"]) : 0;
                string qid = searchObj.ContainsKey("id") ? Convert.ToString(searchObj["id"]) : "";
                snap.QueryId = qid;
                if (!string.IsNullOrEmpty(qid)) {
                    snap.TradeUrl = host + "/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + Uri.EscapeDataString(qid);
                }
                var resultArr = searchObj["result"] as object[];
                if (resultArr == null || resultArr.Length == 0) return snap;

                int take = Math.Min(6, resultArr.Length);
                var ids = new List<string>();
                for (int i = 0; i < take; i++) ids.Add(Convert.ToString(resultArr[i]));

                string fetchUrl = host + "/api/trade2/fetch/" + string.Join(",", ids.ToArray())
                                + "?query=" + Uri.EscapeDataString(qid) + "&realm=poe2";
                string fetchRaw = HttpGetWithRateLimit(fetchUrl, "fetch");
                var fetchObj = Json.DeserializeObject(fetchRaw) as Dictionary<string, object>;
                if (fetchObj != null && fetchObj.ContainsKey("result")) {
                    var items = fetchObj["result"] as object[];
                    var seenAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (items != null) {
                        foreach (object itObj in items) {
                            var entry = itObj as Dictionary<string, object>;
                            if (entry == null) continue;
                            var listing = entry.ContainsKey("listing") ? entry["listing"] as Dictionary<string, object> : null;
                            if (listing == null || !listing.ContainsKey("price")) continue;

                            // Client-side account dedupe (EE2 anti-price-fixer guard)
                            if (listing.ContainsKey("account")) {
                                var acc = listing["account"] as Dictionary<string, object>;
                                if (acc != null && acc.ContainsKey("name")) {
                                    string accName = Convert.ToString(acc["name"]);
                                    if (!string.IsNullOrEmpty(accName) && !seenAccounts.Add(accName)) continue;
                                }
                            }

                            var price = listing["price"] as Dictionary<string, object>;
                            if (price == null || !price.ContainsKey("amount") || !price.ContainsKey("currency")) continue;
                            double amt = Convert.ToDouble(price["amount"]);
                            string curr = Convert.ToString(price["currency"]);
                            snap.Samples.Add(new PriceListing {
                                ItemName = uniqueName ?? (item != null ? item.Title : ""),
                                Amount = amt,
                                Currency = curr,
                                ChaosValue = CurrentRates.ToChaos(amt, curr)
                            });
                        }
                    }
                }

                if (snap.Samples.Count > 0) {
                    var sortedSamples = new List<PriceListing>(snap.Samples);
                    sortedSamples.Sort((a, b) => a.ChaosValue.CompareTo(b.ChaosValue));
                    int floorIdx = sortedSamples.Count >= 3 ? 1 : 0;
                    int medIdx = sortedSamples.Count / 2;
                    snap.FloorCurrency = sortedSamples[floorIdx].Currency;
                    snap.Currency = sortedSamples[medIdx].Currency;
                    snap.FloorPrice = sortedSamples[floorIdx].Amount;
                    snap.FloorPriceChaos = sortedSamples[floorIdx].ChaosValue;
                    snap.MedianPrice = sortedSamples[medIdx].Amount;
                    snap.MedianPriceChaos = sortedSamples[medIdx].ChaosValue;
                }
            } catch (RateLimitCooldownException rlex) {
                snap.CooldownSec = rlex.CooldownSeconds;
                snap.Error = rlex.Message;
                Logger.Debug("Stat-filtered search skipped (cooldown " + rlex.CooldownSeconds + "s)");
            } catch (Exception ex) {
                snap.Error = ex.Message;
                Logger.Warn("Stat-filtered search failed: " + ex.Message);
            }
            return snap;
        }

        private static string MapCategoryToTradeOption(string cat) {
            if (string.IsNullOrEmpty(cat)) return "";
            switch (cat.ToUpperInvariant()) {
                case "RING": return "accessory.ring";
                case "AMULET": return "accessory.amulet";
                case "BELT": return "accessory.belt";
                case "BODY ARMOUR": return "armour.chest";
                case "HELMET": return "armour.helmet";
                case "GLOVES": return "armour.gloves";
                case "BOOTS": return "armour.boots";
                case "SHIELD": return "armour.shield";
                case "BUCKLER": return "armour.buckler";
                case "FOCUS": return "armour.focus";
                case "QUIVER": return "armour.quiver";
                case "BOW": return "weapon.bow";
                case "CROSSBOW": return "weapon.crossbow";
                case "ONE HAND SWORD": return "weapon.onesword";
                case "TWO HAND SWORD": return "weapon.twosword";
                case "ONE HAND MACE": return "weapon.onemace";
                case "TWO HAND MACE": return "weapon.twomace";
                case "ONE HAND AXE": return "weapon.oneaxe";
                case "TWO HAND AXE": return "weapon.twoaxe";
                case "QUARTERSTAFF": return "weapon.warstaff";
                case "WARSTAFF": return "weapon.warstaff";
                case "STAFF": return "weapon.staff";
                case "WAND": return "weapon.wand";
                case "SCEPTRE": return "weapon.sceptre";
                case "SPEAR": return "weapon.spear";
                case "FLAIL": return "weapon.flail";
                case "TALISMAN": return "weapon.talisman";
                case "DAGGER": return "weapon.dagger";
                case "CLAW": return "weapon.claw";
                case "JEWEL": return "jewel";
                case "WAYSTONE": return "map.waystone";
                case "TABLET": return "map.tablet";
                default: return "";
            }
        }

        public PriceSnapshot LookupUniquePriceCached(string uniqueName, string league) {
            if (string.IsNullOrEmpty(uniqueName) || string.IsNullOrEmpty(league)) return null;
            string key = league + "|" + uniqueName.Trim();
            lock (_uniqueLock) {
                if (_uniquePriceCache.ContainsKey(key)) return _uniquePriceCache[key];
            }

            var snap = new PriceSnapshot { FetchedAt = DateTime.Now };
            try {
                bool useRu = ShouldUseRussianTrade(null, uniqueName);
                string host = GetTradeBaseUrl(useRu);
                string leagueEsc = Uri.EscapeDataString(league);
                string searchUrl = host + "/api/trade2/search/poe2/" + leagueEsc;
                string titleCased = useRu ? uniqueName.Trim() : ToPoeTitleCase(uniqueName);
                string safeName = titleCased.Replace("\\", "\\\\").Replace("\"", "\\\"");
                string postBody = "{\"query\":{\"status\":{\"option\":\"securable\"},\"name\":\"" + safeName + "\",\"stats\":[{\"type\":\"and\",\"filters\":[]}],\"filters\":{\"trade_filters\":{\"filters\":{\"collapse\":{\"option\":\"true\"}}}}},\"sort\":{\"price\":\"asc\"}}";
                string searchRaw = HttpPostJsonWithRateLimit(searchUrl, postBody, "search");

                var searchObj = Json.DeserializeObject(searchRaw) as Dictionary<string, object>;
                if (searchObj != null && searchObj.ContainsKey("result")) {
                    snap.TotalListings = searchObj.ContainsKey("total") ? Convert.ToInt32(searchObj["total"]) : 0;
                    string qid = searchObj.ContainsKey("id") ? Convert.ToString(searchObj["id"]) : "";
                    snap.QueryId = qid;
                    if (!string.IsNullOrEmpty(qid)) {
                        snap.TradeUrl = host + "/trade2/search/poe2/" + Uri.EscapeDataString(league) + "/" + Uri.EscapeDataString(qid);
                    }
                    var resultArr = searchObj["result"] as object[];
                    if (resultArr != null && resultArr.Length > 0) {
                        int take = Math.Min(6, resultArr.Length);
                        var ids = new List<string>();
                        for (int i = 0; i < take; i++) ids.Add(Convert.ToString(resultArr[i]));
                        string fetchUrl = host + "/api/trade2/fetch/" + string.Join(",", ids.ToArray())
                                        + "?query=" + Uri.EscapeDataString(qid) + "&realm=poe2";
                        string fetchRaw = HttpGetWithRateLimit(fetchUrl, "fetch");
                        var fetchObj = Json.DeserializeObject(fetchRaw) as Dictionary<string, object>;
                        if (fetchObj != null && fetchObj.ContainsKey("result")) {
                            var items = fetchObj["result"] as object[];
                            if (items != null) {
                                foreach (object itObj in items) {
                                    var entry = itObj as Dictionary<string, object>;
                                    if (entry == null) continue;
                                    var listing = entry.ContainsKey("listing") ? entry["listing"] as Dictionary<string, object> : null;
                                    if (listing == null || !listing.ContainsKey("price")) continue;
                                    var price = listing["price"] as Dictionary<string, object>;
                                    if (price == null || !price.ContainsKey("amount") || !price.ContainsKey("currency")) continue;
                                    double amt = Convert.ToDouble(price["amount"]);
                                    string curr = Convert.ToString(price["currency"]);
                                    snap.Samples.Add(new PriceListing {
                                        ItemName = uniqueName,
                                        Amount = amt,
                                        Currency = curr,
                                        ChaosValue = CurrentRates.ToChaos(amt, curr)
                                    });
                                }
                            }
                        }
                        if (snap.Samples.Count > 0) {
                            var sortedSamples = new List<PriceListing>(snap.Samples);
                            sortedSamples.Sort((a, b) => a.ChaosValue.CompareTo(b.ChaosValue));
                            int medIdx = sortedSamples.Count / 2;
                            snap.FloorCurrency = sortedSamples[0].Currency;
                            snap.Currency = sortedSamples[medIdx].Currency;
                            snap.FloorPrice = sortedSamples[0].Amount;
                            snap.MedianPrice = sortedSamples[medIdx].Amount;
                            snap.FloorPriceChaos = sortedSamples[0].ChaosValue;
                            snap.MedianPriceChaos = sortedSamples[medIdx].ChaosValue;
                        }
                    }
                }
            } catch (RateLimitCooldownException rlex) {
                snap.CooldownSec = rlex.CooldownSeconds;
                snap.Error = rlex.Message;
                Logger.Debug("Unique floor lookup skipped for '" + uniqueName + "' (cooldown " + rlex.CooldownSeconds + "s)");
                return snap;
            } catch (Exception ex) {
                snap.Error = ex.Message;
                Logger.Warn("Unique lookup failed for '" + uniqueName + "': " + ex.Message);
            }

            if (snap.Samples.Count > 0) {
                lock (_uniqueLock) {
                    _uniquePriceCache[key] = snap;
                    SaveUniquePriceDiskCacheLocked();
                }
            }
            return snap;
        }

        private void LoadUniquePriceDiskCache() {
            try {
                string f = Path.Combine(_cacheDir, "unique_prices_cache.json");
                if (!File.Exists(f)) return;
                var all = Json.DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                if (all == null) return;
                DateTime nowUtc = DateTime.UtcNow;
                int loaded = 0;
                lock (_uniqueLock) {
                    foreach (var kv in all) {
                        var e = kv.Value as Dictionary<string, object>;
                        if (e == null || !e.ContainsKey("tsUtc")) continue;
                        DateTime ts;
                        if (!DateTime.TryParse(Convert.ToString(e["tsUtc"]), null, System.Globalization.DateTimeStyles.RoundtripKind, out ts)) continue;
                        if ((nowUtc - ts).TotalMinutes > 120) continue; // 2-hour TTL for Unique floor prices
                        var snap = new PriceSnapshot {
                            FetchedAt = ts.ToLocalTime(),
                            TotalListings = e.ContainsKey("total") ? Convert.ToInt32(e["total"]) : 0,
                            FloorPrice = e.ContainsKey("floor") ? Convert.ToDouble(e["floor"]) : 0,
                            MedianPrice = e.ContainsKey("median") ? Convert.ToDouble(e["median"]) : 0,
                            FloorPriceChaos = e.ContainsKey("floorChaos") ? Convert.ToDouble(e["floorChaos"]) : 0,
                            MedianPriceChaos = e.ContainsKey("medChaos") ? Convert.ToDouble(e["medChaos"]) : 0,
                            FloorCurrency = e.ContainsKey("floorCurr") ? Convert.ToString(e["floorCurr"]) : "",
                            Currency = e.ContainsKey("curr") ? Convert.ToString(e["curr"]) : "",
                            TradeUrl = e.ContainsKey("url") ? Convert.ToString(e["url"]) : ""
                        };
                        if (snap.FloorPrice > 0) {
                            snap.Samples.Add(new PriceListing {
                                ItemName = kv.Key,
                                Amount = snap.FloorPrice,
                                Currency = string.IsNullOrEmpty(snap.FloorCurrency) ? snap.Currency : snap.FloorCurrency,
                                ChaosValue = snap.FloorPriceChaos
                            });
                            _uniquePriceCache[kv.Key] = snap;
                            loaded++;
                        }
                    }
                }
                if (loaded > 0) {
                    Logger.Info("Loaded Unique floor disk cache: " + loaded + " uniques (2h TTL, 0 API calls)");
                }
            } catch { }
        }

        private void SaveUniquePriceDiskCacheLocked() {
            try {
                string f = Path.Combine(_cacheDir, "unique_prices_cache.json");
                var outDict = new Dictionary<string, object>();
                DateTime now = DateTime.Now;
                foreach (var kv in _uniquePriceCache) {
                    // Persist only base unique floor lookups (league|UniqueName), not roll-matched rare keys
                    if (kv.Key.Contains("|RARE|") || kv.Key.Contains("|ROLL|")) continue;
                    var s = kv.Value;
                    if (s == null || s.Samples == null || s.Samples.Count == 0) continue;
                    if ((now - s.FetchedAt).TotalMinutes > 120) continue;
                    outDict[kv.Key] = new Dictionary<string, object> {
                        { "tsUtc", s.FetchedAt.ToUniversalTime().ToString("o") },
                        { "total", s.TotalListings },
                        { "floor", s.FloorPrice },
                        { "median", s.MedianPrice },
                        { "floorChaos", s.FloorPriceChaos },
                        { "medChaos", s.MedianPriceChaos },
                        { "floorCurr", s.FloorCurrency ?? s.Currency ?? "" },
                        { "curr", s.Currency ?? "" },
                        { "url", s.TradeUrl ?? "" }
                    };
                }
                File.WriteAllText(f, Json.Serialize(outDict), Encoding.UTF8);
            } catch { }
        }

        private static string ToPoeTitleCase(string s) {
            if (string.IsNullOrEmpty(s)) return s;
            if (ContainsCyrillic(s)) return s.Trim();
            string[] words = s.Trim().ToLowerInvariant().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++) {
                string w = words[i];
                if (i > 0 && (w == "of" || w == "the" || w == "in" || w == "to" || w == "and" || w == "from" || w == "for" || w == "a" || w == "an")) {
                    words[i] = w;
                } else {
                    words[i] = char.ToUpperInvariant(w[0]) + (w.Length > 1 ? w.Substring(1) : "");
                }
            }
            return string.Join(" ", words);
        }

        private static string DecodeGzipBase64Url(string b64url) {
            string b64 = b64url.Replace('-', '+').Replace('_', '/');
            int mod = b64.Length % 4;
            if (mod == 2) b64 += "==";
            else if (mod == 3) b64 += "=";
            byte[] gz = Convert.FromBase64String(b64);
            using (var ms = new MemoryStream(gz))
            using (var gzs = new GZipStream(ms, CompressionMode.Decompress))
            using (var sr = new StreamReader(gzs, Encoding.UTF8)) {
                return sr.ReadToEnd();
            }
        }

        private string HttpGetWithRateLimit(string url, string pool) {
            int cd;
            if (!_rateLimiter.TryWaitTurn(pool, 2200, out cd)) {
                throw new RateLimitCooldownException(pool, cd);
            }
            try {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "PoE2-Loot-Companion/0.5 (passive-overlay)";
                req.Accept = "application/json";
                req.Timeout = 8000;
                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    _rateLimiter.UpdateFromHeaders(pool, resp.Headers);
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                        return sr.ReadToEnd();
                    }
                }
            } catch (WebException wex) {
                var hResp = wex.Response as HttpWebResponse;
                if (hResp != null && (int)hResp.StatusCode == 429) {
                    int retrySec = _rateLimiter.Record429(pool, hResp.Headers);
                    throw new RateLimitCooldownException(pool, retrySec);
                }
                throw;
            }
        }

        private string HttpPostJsonWithRateLimit(string url, string jsonBody, string pool) {
            int cd;
            if (!_rateLimiter.TryWaitTurn(pool, 2200, out cd)) {
                throw new RateLimitCooldownException(pool, cd);
            }
            try {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.UserAgent = "PoE2-Loot-Companion/0.5 (passive-overlay)";
                req.Accept = "application/json";
                req.ContentType = "application/json";
                req.Timeout = 8000;
                byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                req.ContentLength = bytes.Length;
                using (var s = req.GetRequestStream()) {
                    s.Write(bytes, 0, bytes.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse()) {
                    _rateLimiter.UpdateFromHeaders(pool, resp.Headers);
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                        return sr.ReadToEnd();
                    }
                }
            } catch (WebException wex) {
                var hResp = wex.Response as HttpWebResponse;
                if (hResp != null && (int)hResp.StatusCode == 429) {
                    int retrySec = _rateLimiter.Record429(pool, hResp.Headers);
                    throw new RateLimitCooldownException(pool, retrySec);
                }
                throw;
            }
        }

        private static string HttpGet(string url) {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "PoE2-Loot-Companion/0.1 (passive-overlay)";
            req.Accept = "application/json";
            req.Timeout = 15000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                return sr.ReadToEnd();
            }
        }

        private static string HttpPostJson(string url, string jsonBody) {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.UserAgent = "PoE2-Loot-Companion/0.1 (passive-overlay)";
            req.Accept = "application/json";
            req.ContentType = "application/json";
            req.Timeout = 15000;
            byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
            req.ContentLength = bytes.Length;
            using (var s = req.GetRequestStream()) {
                s.Write(bytes, 0, bytes.Length);
            }
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                return sr.ReadToEnd();
            }
        }
    }
}
