using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Poe2LootCompanion {
    public static class ClipboardItemParser {
        private static readonly Regex RxItemClass = new Regex(@"^(?:Item Class|Класс предмета):\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxRarity = new Regex(@"^(?:Rarity|Редкость):\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxItemLevel = new Regex(@"^(?:Item Level|Уровень предмета):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxReqLevel = new Regex(@"^(?:Level|Уровень):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxInlineReqLevel = new Regex(@"^(?:Requires|Требуется):\s*(?:Level|Уровень)\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxModTagSuffix = new Regex(@"\s*\((implicit|enchant|crafted|fractured|desecrated|rune|augmented|unmet|собственное|зачаровано|улучшение|ремесленное|расколотое|очерн[её]нное|руна|усилено|невыполнено)\)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // Strips PoE2 Ctrl+Alt+C advanced roll ranges like "+134(120-139)" -> "+134" and "253(150-250)%" -> "253%"
        private static readonly Regex RxAdvancedRollRange = new Regex(@"(\d+(?:\.\d+)?)\(\s*-?\d+(?:\.\d+)?\s*-\s*-?\d+(?:\.\d+)?\s*\)", RegexOptions.Compiled);
        private static readonly Regex RxModifierHeaderBrace = new Regex(@"^\{.*\}$", RegexOptions.Compiled);
        private static readonly Regex RxArmour = new Regex(@"^(?:Armour|Броня):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxEvasion = new Regex(@"^(?:Evasion Rating|Уклонение):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxEnergyShield = new Regex(@"^(?:Energy Shield|Энергетический щит):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxRunicWard = new Regex(@"^(?:Runic Ward|Рунический барьер):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxQuality = new Regex(@"^(?:Quality|Качество):\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxDmgRange = new Regex(@"^(?:(?:Physical|Fire|Cold|Lightning|Chaos)\s+Damage|Физический\s+урон|Урон\s+от\s+(?:огня|холода|молнии)|Урон\s+хаосом):\s*(\d+)\s*[\-–]\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxEleDmgLine = new Regex(@"^(?:Elemental\s+Damage|Урон\s+от\s+стихий):\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxInlineRange = new Regex(@"(\d+)\s*[\-–]\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxAps = new Regex(@"^(?:Attacks per Second|Атак в секунду):\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxSockets = new Regex(@"^(?:Sockets|Гн[её]зда):\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxWaystoneTier = new Regex(@"(?:Waystone\s*\(\s*Tier\s*(\d+)\s*\)|Путевой\s+камень\s*\(\s*(?:уровень|тир)\s*(\d+)\s*\))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMonsterLevel = new Regex(@"^(?:Monster Level|Уровень монстров):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapRevives = new Regex(@"^(?:Revives Available|Доступно возрождений):\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapIir = new Regex(@"^(?:Item Rarity|Редкость предметов):\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapPackSize = new Regex(@"^(?:Pack Size|Размер групп монстров):\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapMonRar = new Regex(@"^(?:Monster Rarity|Редкость монстров):\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapMonEff = new Regex(@"^(?:Monster Effectiveness|Эффективность монстров):\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapWaystoneDrop = new Regex(@"^(?:Waystone Drop Chance|Шанс выпадения путевых камней):\s*\+?(\d+)%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxMapDelirium = new Regex(@"(\d+)%\s+(?:Delirious|Делириум)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxTabletUses = new Regex(@"(?:(\d+)\s+uses?\s+remaining|Осталось\s+(?:зарядов|использований)\s*[\-–:]?\s*(\d+)|(\d+)\s+осталось\s+использований)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxCaptureRollBounds = new Regex(@"(\d+(?:\.\d+)?)\(\s*(-?\d+(?:\.\d+)?)\s*-\s*(-?\d+(?:\.\d+)?)\s*\)", RegexOptions.Compiled);

        public static bool LooksLikePoeItem(string text) {
            if (string.IsNullOrEmpty(text) || text.Length < 20 || text.Length > 12000) return false;
            bool en = text.IndexOf("Item Class:", StringComparison.OrdinalIgnoreCase) >= 0 &&
                      text.IndexOf("Rarity:", StringComparison.OrdinalIgnoreCase) >= 0;
            bool ru = text.IndexOf("Класс предмета:", StringComparison.OrdinalIgnoreCase) >= 0 &&
                      text.IndexOf("Редкость:", StringComparison.OrdinalIgnoreCase) >= 0;
            return en || ru;
        }

        public static ParsedItem ParseClipboardText(string rawText) {
            var item = new ParsedItem();
            if (!LooksLikePoeItem(rawText)) return item;

            if (rawText.IndexOf("Класс предмета:", StringComparison.OrdinalIgnoreCase) >= 0) {
                item.IsRussian = true;
            }

            string normalized = rawText.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] sections = normalized.Split(new string[] { "\n--------\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (sections.Length == 0) return item;

            // Section 0: Item Class, Rarity, Title, BaseType
            string[] headerLines = sections[0].Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var nameLines = new List<string>();
            foreach (string rawLine in headerLines) {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                item.RawLines.Add(line);

                if (line.StartsWith("You cannot use this item", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("Вы не можете использовать этот предмет", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                var mClass = RxItemClass.Match(line);
                if (mClass.Success) {
                    item.Category = NormalizeItemClass(mClass.Groups[1].Value.Trim());
                    continue;
                }
                var mRar = RxRarity.Match(line);
                if (mRar.Success) {
                    item.Rarity = ParseRarity(mRar.Groups[1].Value.Trim());
                    continue;
                }
                nameLines.Add(line);
            }

            // If Section 0 was ONLY "You cannot use this item..." before a "--------" separator, scan Section 1!
            int startSection = 1;
            if (string.IsNullOrEmpty(item.Category) && sections.Length > 1) {
                string[] sec1Lines = sections[1].Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                nameLines.Clear();
                foreach (string rawLine in sec1Lines) {
                    string line = rawLine.Trim();
                    if (line.Length == 0) continue;
                    item.RawLines.Add(line);
                    if (line.StartsWith("You cannot use this item", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Вы не можете использовать этот предмет", StringComparison.OrdinalIgnoreCase)) continue;
                    var mClass = RxItemClass.Match(line);
                    if (mClass.Success) { item.Category = NormalizeItemClass(mClass.Groups[1].Value.Trim()); continue; }
                    var mRar = RxRarity.Match(line);
                    if (mRar.Success) { item.Rarity = ParseRarity(mRar.Groups[1].Value.Trim()); continue; }
                    nameLines.Add(line);
                }
                startSection = 2;
            }

            if (nameLines.Count >= 2) {
                item.Title = nameLines[0];
                item.BaseType = nameLines[1];
            } else if (nameLines.Count == 1) {
                item.Title = nameLines[0];
                item.BaseType = nameLines[0];
            }

            if (string.IsNullOrEmpty(item.Category)) return item;

            int sw, sh;
            ItemParser.GetCategorySlotSize(item.Category, out sw, out sh);
            item.SlotWidth = sw;
            item.SlotHeight = sh;
            item.HasItemBodyIndicators = true;

            // Waystones & Tablets don't have an Item Level line in PoE2; treat mod sections after properties as active!
            bool isMapOrTablet = (item.Category == "WAYSTONE" || item.Category == "TABLET");
            if (item.Category == "WAYSTONE") {
                var mWt = RxWaystoneTier.Match((item.Title ?? "") + " " + (item.BaseType ?? ""));
                if (mWt.Success) {
                    int t;
                    string g = !string.IsNullOrEmpty(mWt.Groups[1].Value) ? mWt.Groups[1].Value : mWt.Groups[2].Value;
                    if (int.TryParse(g, out t)) item.WaystoneTier = t;
                }
            }
            bool seenItemLevel = isMapOrTablet;
            bool inRequirements = false;
            double physAvgDmg = 0;
            double totalAvgDmg = 0;
            double aps = 0;
            double pctSum = 0;
            int pctCount = 0;

            for (int s = startSection; s < sections.Length; s++) {
                string[] lines = sections[s].Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0) continue;

                string firstTrim = lines[0].Trim();
                if (firstTrim.Equals("Requirements:", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.Equals("Требования:", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.Equals("Требования", StringComparison.OrdinalIgnoreCase)) {
                    inRequirements = true;
                } else {
                    inRequirements = false;
                }

                // Parse sockets count before skipping sockets section
                var mSock = RxSockets.Match(firstTrim);
                if (mSock.Success) {
                    string[] toks = mSock.Groups[1].Value.Trim().Split(new char[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
                    item.SocketCount = toks.Length;
                    continue;
                }

                // Skip pure note / price / instruction blocks
                if (firstTrim.StartsWith("Note:", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Примечание:", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Place into ", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Поместите ", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Can be used in a ", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Можно использовать в ", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Right click ", StringComparison.OrdinalIgnoreCase) ||
                    firstTrim.StartsWith("Нажмите ПКМ", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                // Check if this whole section is Unique flavor text
                if (seenItemLevel && item.Rarity == ItemRarity.Unique && IsFlavorTextSection(lines)) {
                    continue;
                }

                foreach (string rawLine in lines) {
                    string line = rawLine.Trim();
                    if (line.Length == 0) continue;
                    item.RawLines.Add(line);

                    if (line.Equals("Corrupted", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("Осквернено", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("Дважды осквернено", StringComparison.OrdinalIgnoreCase)) {
                        item.IsCorrupted = true;
                        continue;
                    }
                    if (line.Equals("Mirrored", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("Отражено", StringComparison.OrdinalIgnoreCase)) {
                        item.IsMirrored = true;
                        continue;
                    }
                    if (line.Equals("Unidentified", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Неопознано", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("Requirements:", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("Требования:", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("Требования", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("You cannot use this item", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Вы не можете использовать этот предмет", StringComparison.OrdinalIgnoreCase) ||
                        RxModifierHeaderBrace.IsMatch(line)) {
                        continue;
                    }

                    // Capture exact roll percentile from Ctrl+Alt+C ranges like "253(150-250)%" before normalizing!
                    if (seenItemLevel) {
                        foreach (Match rm in RxCaptureRollBounds.Matches(line)) {
                            double rv, rmin, rmax;
                            if (double.TryParse(rm.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rv) &&
                                double.TryParse(rm.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rmin) &&
                                double.TryParse(rm.Groups[3].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rmax) &&
                                rmax > rmin) {
                                double pct = Math.Max(0.0, Math.Min(120.0, ((rv - rmin) / (rmax - rmin)) * 100.0));
                                pctSum += pct;
                                pctCount++;
                            }
                        }
                    }

                    // Normalize Ctrl+Alt+C advanced roll ranges like "+134(120-139)" -> "+134"
                    string normLine = RxAdvancedRollRange.Replace(line, "$1");

                    // Parse Waystone & Tablet dedicated properties before generic mod extraction
                    if (isMapOrTablet) {
                        var mMl = RxMonsterLevel.Match(normLine);
                        if (mMl.Success) { int v; if (int.TryParse(mMl.Groups[1].Value, out v)) { item.MonsterLevel = v; if (item.WaystoneTier <= 0 && v >= 65) item.WaystoneTier = v - 64; } continue; }
                        var mRev = RxMapRevives.Match(normLine);
                        if (mRev.Success) { int v; if (int.TryParse(mRev.Groups[1].Value, out v)) item.MapRevives = v; continue; }
                        var mIir = RxMapIir.Match(normLine);
                        if (mIir.Success) { int v; if (int.TryParse(mIir.Groups[1].Value, out v)) item.MapItemRarity = v; continue; }
                        var mPs = RxMapPackSize.Match(normLine);
                        if (mPs.Success) { int v; if (int.TryParse(mPs.Groups[1].Value, out v)) item.MapPackSize = v; continue; }
                        var mMr = RxMapMonRar.Match(normLine);
                        if (mMr.Success) { int v; if (int.TryParse(mMr.Groups[1].Value, out v)) item.MapMonsterRarity = v; continue; }
                        var mMe = RxMapMonEff.Match(normLine);
                        if (mMe.Success) { int v; if (int.TryParse(mMe.Groups[1].Value, out v)) item.MapMonsterEffectiveness = v; continue; }
                        var mWd = RxMapWaystoneDrop.Match(normLine);
                        if (mWd.Success) { int v; if (int.TryParse(mWd.Groups[1].Value, out v)) item.MapWaystoneDropChance = v; continue; }
                        var mUses = RxTabletUses.Match(normLine);
                        if (mUses.Success) {
                            string ug = !string.IsNullOrEmpty(mUses.Groups[1].Value) ? mUses.Groups[1].Value : (!string.IsNullOrEmpty(mUses.Groups[2].Value) ? mUses.Groups[2].Value : mUses.Groups[3].Value);
                            int uv;
                            if (int.TryParse(ug, out uv)) item.TabletUsesRemaining = uv;
                            continue;
                        }
                        var mDel = RxMapDelirium.Match(normLine);
                        if (mDel.Success) { int dv; if (int.TryParse(mDel.Groups[1].Value, out dv) && dv > item.MapDeliriumPct) item.MapDeliriumPct = dv; }
                        if (normLine.StartsWith("Waystone Tier:", StringComparison.OrdinalIgnoreCase) ||
                            normLine.StartsWith("Уровень путевого камня:", StringComparison.OrdinalIgnoreCase)) {
                            var mt = Regex.Match(normLine, @"(\d+)");
                            int tv;
                            if (mt.Success && int.TryParse(mt.Groups[1].Value, out tv)) item.WaystoneTier = tv;
                            continue;
                        }
                        // Skip Tablet implicit header ("Adds Irradiated to a Map" / "Empowers the Map Boss...") from explicit mods, but infer canonical base type!
                        if (item.Category == "TABLET") {
                            string inferredTab = ItemParser.InferTabletBaseType(normLine);
                            if (!string.IsNullOrEmpty(inferredTab) &&
                                (string.IsNullOrEmpty(item.BaseType) || item.BaseType.IndexOf(" of ", StringComparison.OrdinalIgnoreCase) >= 0)) {
                                item.BaseType = inferredTab;
                            }
                            if (normLine.StartsWith("Adds ", StringComparison.OrdinalIgnoreCase) && normLine.EndsWith("to a Map", StringComparison.OrdinalIgnoreCase)) continue;
                            if (normLine.StartsWith("Empowers the Map Boss", StringComparison.OrdinalIgnoreCase)) continue;
                            if (normLine.StartsWith("Добавляет ", StringComparison.OrdinalIgnoreCase) && normLine.IndexOf("на карту", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            if (normLine.StartsWith("Усиливает босса карты", StringComparison.OrdinalIgnoreCase)) continue;
                        }
                    }

                    var mIlvl = RxItemLevel.Match(normLine);
                    if (mIlvl.Success) {
                        int lv;
                        if (int.TryParse(mIlvl.Groups[1].Value, out lv)) item.ItemLevel = lv;
                        seenItemLevel = true;
                        continue;
                    }

                    if (inRequirements) {
                        var mReq = RxReqLevel.Match(normLine);
                        if (mReq.Success) {
                            int lv;
                            if (int.TryParse(mReq.Groups[1].Value, out lv)) item.RequiresLevel = lv;
                        }
                        continue;
                    }

                    var mInReq = RxInlineReqLevel.Match(normLine);
                    if (mInReq.Success) {
                        int lv;
                        if (int.TryParse(mInReq.Groups[1].Value, out lv)) item.RequiresLevel = lv;
                        continue;
                    }

                    if (!seenItemLevel) {
                        var mQ = RxQuality.Match(normLine);
                        if (mQ.Success) { int v; if (int.TryParse(mQ.Groups[1].Value, out v)) item.Quality = v; continue; }
                        var mAr = RxArmour.Match(normLine);
                        if (mAr.Success) { int v; if (int.TryParse(mAr.Groups[1].Value, out v)) item.Armour = v; continue; }
                        var mEv = RxEvasion.Match(normLine);
                        if (mEv.Success) { int v; if (int.TryParse(mEv.Groups[1].Value, out v)) item.Evasion = v; continue; }
                        var mEs = RxEnergyShield.Match(normLine);
                        if (mEs.Success) { int v; if (int.TryParse(mEs.Groups[1].Value, out v)) item.EnergyShield = v; continue; }
                        var mRw = RxRunicWard.Match(normLine);
                        if (mRw.Success) { int v; if (int.TryParse(mRw.Groups[1].Value, out v)) item.RunicWard = v; continue; }
                        var mEleDmg = RxEleDmgLine.Match(normLine);
                        if (mEleDmg.Success) {
                            foreach (Match rm in RxInlineRange.Matches(mEleDmg.Groups[1].Value)) {
                                double a, b;
                                if (double.TryParse(rm.Groups[1].Value, out a) && double.TryParse(rm.Groups[2].Value, out b)) {
                                    totalAvgDmg += (a + b) / 2.0;
                                }
                            }
                            continue;
                        }
                        var mDmg = RxDmgRange.Match(normLine);
                        if (mDmg.Success) {
                            double a, b;
                            if (double.TryParse(mDmg.Groups[1].Value, out a) && double.TryParse(mDmg.Groups[2].Value, out b)) {
                                double avg = (a + b) / 2.0;
                                totalAvgDmg += avg;
                                if (normLine.StartsWith("Physical Damage", StringComparison.OrdinalIgnoreCase) ||
                                    normLine.StartsWith("Физический урон", StringComparison.OrdinalIgnoreCase)) {
                                    physAvgDmg += avg;
                                }
                            }
                            continue;
                        }
                        var mAps = RxAps.Match(normLine);
                        if (mAps.Success) {
                            double.TryParse(mAps.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out aps);
                            continue;
                        }
                        if (normLine.IndexOf("Charm Slot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            normLine.IndexOf("оберег", StringComparison.OrdinalIgnoreCase) >= 0) {
                            string cm = RxModTagSuffix.Replace(normLine, "").Trim();
                            item.ModLines.Add(cm);
                        }
                    } else {
                        bool isRuneTag = normLine.EndsWith("(rune)", StringComparison.OrdinalIgnoreCase) ||
                                         normLine.EndsWith("(руна)", StringComparison.OrdinalIgnoreCase);
                        bool isEnchantTag = normLine.EndsWith("(enchant)", StringComparison.OrdinalIgnoreCase) ||
                                            normLine.EndsWith("(зачаровано)", StringComparison.OrdinalIgnoreCase) ||
                                            normLine.EndsWith("(улучшение)", StringComparison.OrdinalIgnoreCase);
                        if (normLine.EndsWith("(crafted)", StringComparison.OrdinalIgnoreCase) ||
                            normLine.EndsWith("(ремесленное)", StringComparison.OrdinalIgnoreCase)) item.HasCraftedMod = true;
                        if (normLine.EndsWith("(fractured)", StringComparison.OrdinalIgnoreCase) ||
                            normLine.EndsWith("(расколотое)", StringComparison.OrdinalIgnoreCase)) item.HasFracturedMod = true;
                        if (normLine.EndsWith("(desecrated)", StringComparison.OrdinalIgnoreCase) ||
                            normLine.EndsWith("(очернённое)", StringComparison.OrdinalIgnoreCase) ||
                            normLine.EndsWith("(очерненное)", StringComparison.OrdinalIgnoreCase)) item.HasDesecratedMod = true;

                        string cleanMod = RxModTagSuffix.Replace(normLine, "").Trim();
                        // Strip PoE2 unscalable suffix (EN + RU)
                        cleanMod = Regex.Replace(cleanMod, @"\s*[—–\-]+\s*(?:Unscalable\s+Value|Неизменяемое\s+значение)\b.*$", "", RegexOptions.IgnoreCase).Trim();
                        if (cleanMod.Length > 0 &&
                            !cleanMod.StartsWith("Grants Skill:", StringComparison.OrdinalIgnoreCase) &&
                            !cleanMod.StartsWith("Дарует умение:", StringComparison.OrdinalIgnoreCase)) {
                            if (isRuneTag) {
                                item.RuneLines.Add(cleanMod);
                            } else if (isEnchantTag) {
                                item.EnchantLines.Add(cleanMod);
                            } else {
                                item.ModLines.Add(cleanMod);
                            }
                        }
                    }
                }
            }

            // PoE2 Q20 normalization (from Exiled-Exchange-2 calc-q20.ts)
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

            if (pctCount > 0) {
                item.AvgRollPercentile = Math.Round(pctSum / pctCount, 0);
                item.RollPercentileSamples = pctCount;
            }

            return item;
        }

        private static bool IsFlavorTextSection(string[] lines) {
            foreach (string raw in lines) {
                string l = raw.Trim();
                if (l.Equals("Corrupted", StringComparison.OrdinalIgnoreCase) ||
                    l.Equals("Unidentified", StringComparison.OrdinalIgnoreCase) ||
                    l.Equals("Осквернено", StringComparison.OrdinalIgnoreCase) ||
                    l.Equals("Дважды осквернено", StringComparison.OrdinalIgnoreCase) ||
                    l.StartsWith("Неопознано", StringComparison.OrdinalIgnoreCase)) return false;
                if (Regex.IsMatch(l, @"\d")) return false;
                if (l.IndexOf("Cannot be", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Grants ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Trigger ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Не может быть", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Дарует ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("Вызывает ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    l.IndexOf("На вас нельзя", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            return true;
        }

        private static ItemRarity ParseRarity(string r) {
            string up = r.Trim().ToUpperInvariant();
            if (up == "NORMAL" || up == "ОБЫЧНЫЙ") return ItemRarity.Normal;
            if (up == "MAGIC" || up == "ВОЛШЕБНЫЙ") return ItemRarity.Magic;
            if (up == "RARE" || up == "РЕДКИЙ") return ItemRarity.Rare;
            if (up == "UNIQUE" || up.StartsWith("УНИКАЛЬНЫЙ")) return ItemRarity.Unique;
            return ItemRarity.Unknown;
        }

        public static string NormalizeItemClass(string itemClass) {
            if (string.IsNullOrEmpty(itemClass)) return "";
            string up = itemClass.Trim().ToUpperInvariant().Replace('Ё', 'Е');
            // English
            if (up == "RINGS") return "RING";
            if (up == "AMULETS") return "AMULET";
            if (up == "BELTS") return "BELT";
            if (up == "BODY ARMOURS") return "BODY ARMOUR";
            if (up == "HELMETS") return "HELMET";
            if (up == "GLOVES") return "GLOVES";
            if (up == "BOOTS") return "BOOTS";
            if (up == "SHIELDS") return "SHIELD";
            if (up == "BUCKLERS") return "BUCKLER";
            if (up == "FOCI" || up == "FOCUS") return "FOCUS";
            if (up == "QUIVERS") return "QUIVER";
            if (up == "TALISMANS") return "TALISMAN";
            if (up == "WANDS") return "WAND";
            if (up == "STAVES") return "STAFF";
            if (up == "WARSTAVES") return "WARSTAFF";
            if (up == "QUARTERSTAVES") return "QUARTERSTAFF";
            if (up == "BOWS") return "BOW";
            if (up == "CROSSBOWS") return "CROSSBOW";
            if (up == "ONE HAND SWORDS") return "ONE HAND SWORD";
            if (up == "TWO HAND SWORDS") return "TWO HAND SWORD";
            if (up == "ONE HAND MACES") return "ONE HAND MACE";
            if (up == "TWO HAND MACES") return "TWO HAND MACE";
            if (up == "ONE HAND AXES") return "ONE HAND AXE";
            if (up == "TWO HAND AXES") return "TWO HAND AXE";
            if (up == "SCEPTRES") return "SCEPTRE";
            if (up == "SPEARS") return "SPEAR";
            if (up == "FLAILS") return "FLAIL";
            if (up == "DAGGERS") return "DAGGER";
            if (up == "CLAWS") return "CLAW";
            if (up == "JEWELS") return "JEWEL";
            if (up == "CHARMS") return "CHARM";
            if (up == "WAYSTONES") return "WAYSTONE";
            if (up.Contains("TABLET")) return "TABLET";
            if (up.Contains("FLASK")) return "FLASK";
            if (up.Contains("CURRENCY")) return "CURRENCY";

            // Russian (singular & plural PoE2 client Item Class names)
            if (up == "КОЛЬЦА" || up == "КОЛЬЦО") return "RING";
            if (up == "АМУЛЕТЫ" || up == "АМУЛЕТ") return "AMULET";
            if (up == "ПОЯСА" || up == "ПОЯС" || up == "РЕМНИ" || up == "РЕМЕНЬ") return "BELT";
            if (up == "ДОСПЕХИ" || up == "НАТЕЛЬНЫЕ ДОСПЕХИ" || up == "НАТЕЛЬНАЯ БРОНЯ") return "BODY ARMOUR";
            if (up == "ШЛЕМЫ" || up == "ШЛЕМ") return "HELMET";
            if (up == "ПЕРЧАТКИ") return "GLOVES";
            if (up == "САПОГИ" || up == "ОБУВЬ") return "BOOTS";
            if (up == "ЩИТЫ" || up == "ЩИТ") return "SHIELD";
            if (up == "БАКЛЕРЫ" || up == "БАКЛЕР") return "BUCKLER";
            if (up == "ФОКУСЫ" || up == "ФОКУС") return "FOCUS";
            if (up == "КОЛЧАНЫ" || up == "КОЛЧАН") return "QUIVER";
            if (up == "ТАЛИСМАНЫ" || up == "ТАЛИСМАН") return "TALISMAN";
            if (up == "ЖЕЗЛЫ" || up == "ЖЕЗЛ") return "WAND";
            if (up == "БОЕВЫЕ ПОСОХИ" || up == "БОЕВОЙ ПОСОХ") return "QUARTERSTAFF";
            if (up == "ПОСОХИ" || up == "ПОСОХ") return "STAFF";
            if (up == "ЛУКИ" || up == "ЛУК") return "BOW";
            if (up == "САМОСТРЕЛЫ" || up == "САМОСТРЕЛ" || up == "АРБАЛЕТЫ" || up == "АРБАЛЕТ") return "CROSSBOW";
            if (up == "ОДНОРУЧНЫЕ МЕЧИ" || up == "ОДНОРУЧНЫЙ МЕЧ") return "ONE HAND SWORD";
            if (up == "ДВУРУЧНЫЕ МЕЧИ" || up == "ДВУРУЧНЫЙ МЕЧ") return "TWO HAND SWORD";
            if (up == "ОДНОРУЧНЫЕ БУЛАВЫ" || up == "ОДНОРУЧНАЯ БУЛАВА") return "ONE HAND MACE";
            if (up == "ДВУРУЧНЫЕ БУЛАВЫ" || up == "ДВУРУЧНАЯ БУЛАВА") return "TWO HAND MACE";
            if (up == "ОДНОРУЧНЫЕ ТОПОРЫ" || up == "ОДНОРУЧНЫЙ ТОПОР") return "ONE HAND AXE";
            if (up == "ДВУРУЧНЫЕ ТОПОРЫ" || up == "ДВУРУЧНЫЙ ТОПОР") return "TWO HAND AXE";
            if (up == "СКИПЕТРЫ" || up == "СКИПЕТР") return "SCEPTRE";
            if (up == "КОПЬЯ" || up == "КОПЬЕ") return "SPEAR";
            if (up == "КИСТЕНИ" || up == "КИСТЕНЬ") return "FLAIL";
            if (up == "КИНЖАЛЫ" || up == "КИНЖАЛ") return "DAGGER";
            if (up == "КОГТИ" || up == "КОГОТЬ") return "CLAW";
            if (up == "САМОЦВЕТЫ" || up == "САМОЦВЕТ") return "JEWEL";
            if (up == "ОБЕРЕГИ" || up == "ОБЕРЕГ") return "CHARM";
            if (up.Contains("ПУТЕВ")) return "WAYSTONE";
            if (up.Contains("ПЛИТК") || up.Contains("СКРИЖАЛ")) return "TABLET";
            if (up.Contains("ФЛАКОН")) return "FLASK";
            if (up.Contains("ВАЛЮТ")) return "CURRENCY";
            return up;
        }
    }
}
