# Рыночный аудит Path of Exile 2 (лига Conquerors of Wraeclast / Patch 1.0) для калибровки `poe2-loot-companion`

> **Дата аудита:** 2026-12-24  
> **Лига:** `Conquerors of Wraeclast` (Patch 1.0)  
> **Рыночный курс (из `cache/rates_cache.json`):** `1 Divine ≈ 25–30 Chaos` (базовый ориентир `27c`), `1 Chaos ≈ 12–15 Exalted` (`1 Divine ≈ 360–405 Exalted`).  
> **Область аудита:** калибровка `stat_matrix.json` и `config.json` (без модификации исходного кода `src/*.cs` на данном этапе). Все `tradeStatId` сверены с актуальным локальным дампом `cache/poe2_stats.json` и `cache/poe2_items.json`.

---

## 1. Макроэкономика и мета билдов Conquerors of Wraeclast (Patch 1.0)

### 1.1. Лидеры меты и драйверы спроса
По данным софткор-ладдера `Conquerors of Wraeclast` спрос на редкие предметы сильно смещён в сторону нескольких доминирующих архетипов:

1. **Master at Arms (Duelist) — ~23–24% эндгейм-ладдера (безусловный лидер)**
   - **Eviscerate (Engage + Eviscerate) и Cyclone:** используют высокоуровневые **Two-Handed Swords** (`Greatsword`, `Balanced Longsword`, `Tyrant Blade`, `Vampiric Longsword`) с максимальным **pDPS**, `+Level of all Attack/Melee Skills`, а также **Sand Disks / Blood Pool / Flesh Chunks** синергии. В офф-сет берут уники вроде `Greentusk`.
   - Защита: **Life + Armour (20k+) + Armour applies to Elemental Damage**, гибрид **Armour/Evasion + Deflection**, а также Life/Mana Leech.
2. **Acolyte of Chayula — ~14% ладдера**
   - Chaos / Poison / Low-Life / ES-гибрид (луки, мечи, когти, кастеры, Viper Strike). Высокий спрос на **Energy Shield**, **Chaos Resistance**, **Flat Chaos/Ele Damage**, **Poison / Ailment Magnitude**, **Spirit**.
3. **Infiltrator — ~9–12% ладдера**
   - Высокая мобильность, ловушки (`+Trap Skills`), кинжалы/атаки, гибридная защита **Evasion + Deflection + Runic Ward** (один из немногих классов, осознанно собирающих Runeforged/Runic Ward).
4. **Прочие сильные ниши:**
   - **Infernalist / Blood Mage / Stormweaver (Casters & Minions):** `Comet`, `Arc`, `Imminent Doom`, Minion-билды — драйверы цен на **Wands / Staves / Sceptres / Foci** с `+4..+7 Spell/Minion Skills`, **Spirit**, **Max ES**, **Cast Speed**, **Mana / Mana Regen**.
   - **Deadeye / Mercenary (Bows & Crossbows):** `Ice Shot`, `Snipe`, `Galvanic Rounds`, `Shockburst` — драйверы цен на **Bows / Crossbows / Quivers** (pDPS/Tri-Ele DPS, `+Projectile/Attack Skills`, `Additional Arrows`, `Bonuses from Equipped Quiver`, `Attack Speed`, `Crit Damage Bonus`).
   - **Titan (Slams / Warcries):** 2H Maces, `+Melee/Warcry Skills`, High Armour, `Armour also applies to Elemental Damage`, Life + Str.
   - **Druid Shapeshifter (Bear / Wolf / Wyvern):** драйвер спроса на **Talismans** (`Magi`, `Jade`, `Thunder`, `Ashbark`, `Vicious`) с 2–3 сокетами, high pDPS, `Gain % as Extra Ele`, `+Attack Skills`, `Attack Speed`, `Max Rage`.

### 1.2. Ключевые структурные сдвиги Patch 1.0, влияющие на цены
- **Ослабление универсального Crit-стакинга:** чистый крит занимает лишь ~15% ладдера; основной объём ликвидности приходится на **Physical**, **Fire/Ele**, **Chaos/Poison** и **+Level of Skills**. Крит по-прежнему дорог, но только в связке с базовым DPS / Spell-уровнями.
- **Крафт > дроп с пола:** благодаря **Greater / Perfect Orbs**, **Essences**, **Omens (Sinistral/Dextral/Greater)**, **Desecration (Well of Souls)**, **Forgemarks (Fractured)** и **Bloodvials (Bloodforged)** рынок перенасыщен «середнячками». Средние 3–4-модовые рарки без пиковых тиров и синергии стоят `< 1c` (от 1–10 Exalted).
- **Пороги `iLvl`:**
  - `iLvl 82+` — обязателен для T1 **Movement Speed (35%)**, топового локального `% Physical Damage` и T1-резистов/баз оружия.
  - `iLvl 80–81` — достаточен для большинства T1 кастер-модов на Wands/Staves/Amulets.
- **Item Rarity (MF):** по-прежнему влияет на качество валюты и дропа, но сообществом подтверждён **софткап около ~150% суммарной Rarity**. Поэтому одиночный средний ролл `15–18% Rarity` без сильных боевых/защитных статов не продаётся, а вот **22–30%+ Rarity на кольцах/амулетах/шлемах/перчатках с T1 Life + Double Res / Flat Damage** стабильно добавляет кратную премию.
- **Charm Slots (кап 6 слотов в 1.0):** на обычных поясах максимум снижен до **2 Charm Slots** (раньше было 3). **3-й слот на поясе возможен только через `Bloodvial of Sevira` (`+1 Charm Slots`)**, что делает 3-слотовые пояса и Bloodforged-пояса премиум-товаром.
- **Runeforged / Runic Ward (ловушка оценки!):** на базах `iLvl 55+` Runeforging режет базовые AR/EV/ES вплоть до **-65% на iLvl 80** ради пула Runic Ward. Для большинства ES/Armour-билдов это **ухудшает** предмет (снижает EHP), поэтому `Runic Ward` нельзя оценивать так же высоко, как чистый ES/Life — он ценен только при высоких значениях и/или на профильных гибридах с `Deflection` / `missing Runic Ward` синергиями.
- **Самоцветы (Jewels):** с обычных самоцветов в 1.0 убран базовый `Critical Hit Chance`; основной спрос сместился на **Critical Damage Bonus**, **Attack/Cast Speed**, **Max Life / Max ES**, **Penetration / Magnitude** и особенно **Time-Lost Jewels** (`Upgrades Radius to Medium/Large` + `% increased Effect of Small Passive Skills in Radius`).

### 1.3. Эмпирическое подтверждение из реальных логов (`logs/companion_2026-12-24.log`)
Анализ реальных проверок в текущей лиге показывает критические расхождения текущей матрицы с рынком:

| Предмет из лога | Текущая оценка `StatMatrix` | Реальный рынок (CoW) | Причина расхождения |
| :--- | :--- | :--- | :--- |
| **OBLIVION CIRCLE** (`Amethyst Ring`: Chaos implicit + Flat Cold 13–21 + Flat Fire 11–24 + 134 Life + 18% Rarity + 15% All Res + 32% Light Res) | `Rule 5/5 [S-Tier]` | **4–14 Divine (108–350c)** | Эталонная синергия: Dual Flat Attack + T1 Life + Rarity + High Ele/Chaos Res. |
| **BEHEMOTH BAND** (`Amethyst Ring`: Chaos implicit + Flat Light 2–33 + 133 Life + 16% Rarity + 14% All Res + 27 Int + 23% Light Res) | **`S-Tier` / `A-Tier`** | **0.5–0.6c (JUNK!)** | Только 1 слабый Flat Damage (avg 17.5 = T3/T4), слабая Rarity (16%) и низкий 2-й рез (23%). Нет 2-го дамаг-префикса и нет T1-стака. |
| **APOCALYPSE SLICER** (`Greatsword` 2H: 562.5 pDPS + 155% Phys + Flat Phys + Flat Light + **Vampiric Sand Disks** + **Blood Pool** + +3 Attack Skills) | `Grade S (240pts+SYN)` | **2+ Divine (50c+)** | Синергия pDPS + `+3 Attack Skills` + CoW Sand Disks/Blood Pool. |
| **DEMON SKEWER** (`Greatsword` 2H: 611.5 pDPS + **Trigger Flesh Chunks on kill** + Mana Leech + +3 Attack Skills) | `Grade S (114pts)` | **~45c (~1.7 Div)** | 600+ pDPS + Bloodforged Komaki (`Flesh Chunks`) + `+3 Attack Skills`. |
| **ONSLAUGHT SPIKER** (`Greatsword` 2H: ~200 pDPS, **нет `% Phys`** + `Break 73% increased Armour` + Flat Phys + 23% AS) | **`Grade S (100pts+SYN)`** | **< 1c (JUNK!)** | **Баг regex:** `(\d+)%\s+increased\s+(?:Energy\s+Shield\|Evasion\|Armour)` сработал внутри строки `Break 73% increased Armour` на двуручном мече! |
| **IRON RING** (`+120 Mana` + `9–20 Flat Phys to Attacks` + `19% Cast Speed` + `+7 Str`) | **`Grade B (40pts -> CHECK)`** | **< 1c (JUNK!)** | **Split Identity:** `Cast Speed` + `Flat Phys to Attacks` не нужны ни одному билду одновременно. |

---

## 2. Детальный аудит по слотам

### 2.1. Кольца (Rings)
- **Топ-базы (`iLvl 78–82+`):** `Breach Ring`, `Refined Breach Ring` (абсолютный топ под катализаторы!), `Amethyst Ring` (Chaos Res implicit), `Prismatic Ring` (All Ele Res), `Pearl Ring` (Cast Speed), `Dusk/Gloam/Tenebrous Ring`, `Ruby/Sapphire/Topaz Ring` (только с T1-модами).
- **Что стоит 1+ Divine:**
  1. **Attack Rings (самый ликвидный сегмент CoW):** `2–3x T1/T2 Flat Damage to Attacks` (особенно **Flat Physical** + **Flat Cold/Fire/Lightning**) + `T1 Life (110+)` ИЛИ `T1/T2 All Ele Res / Chaos Res / Rarity (22%+) / High Attribute (30+)`. На `Breach Ring` с 3x Flat + Life/Res цена улетает в **10–50+ Div**.
  2. **Caster / Mana / ES Rings:** `T1 Cast Speed (18%+)` + `T1 Mana (140+)` + `T1 Mana Regen (55%+)` + `Life/ES` + `Res/Rarity/Int (30+)`.
  3. **MF / Defensive Fixer Rings:** `T1 Life (120+)` + `Total Ele Res >= 95%` + `Chaos Res (22%+)` + `Item Rarity (22%+)` (или `All Attributes 16+`).
  4. **Bloodforged Rings (`Bloodvial of Rithva`):** `(5-10)% increased Reservation Efficiency of Skills` (S-tier, особенно с Life/Res/Rarity), `+1 to Level of all Wind Skill Gems`, `Enemies in your Storms have (-25 to -15)% to all Elemental Resistances`.
- **Что НЕ продаётся (< 1c):**
  - Одиночный T1 Life + 1–2 средних резиста (`22–30%`) без 2-го дамаг-префикса, Chaos Res или высокой Rarity (пример: `BEHEMOTH BAND` = 0.5c).
  - Смесь **Cast Speed / Spell / Mana Regen** с **Flat Attack Damage / Accuracy / Leech** (Split Identity).
  - Одиночный T1 Accuracy, Life Regen, Light Radius, Low-tier % Ele Damage (13–18%).
- **Важный нюанс по Flat Phys to Attacks:** у `Adds # to # Physical Damage to Attacks` численные диапазоны **ниже**, чем у элементального урона (T1 на кольцах ~`14–26`, среднее ~`20`, тогда как у Lightning T1 среднее `35+`). В текущей матрице общий порог `min: 24` несправедливо режет T1 Flat Phys до T2!

---

### 2.2. Амулеты (Amulets)
Амулет — один из самых дорогих слотов в игре из-за экстремального дефицита префиксов (`+Skills`, `Spirit`, `% Max ES`, `Life`, `Rarity`).
- **Топ-базы (`iLvl 75–82+`):** `Stellar Amulet` (All Attributes — крафт + chancing), `Solar Amulet` (Spirit implicit!), `Gold Amulet` (Rarity), `Lunar Amulet` (ES), `Bloodstone/Enriched Bloodstone Amulet`, `Dusk/Tenebrous Amulet`.
- **Что стоит 1+ Divine:**
  1. **`+2` / `+3 to Level of all [Spell / Projectile / Melee / Minion / Chaos / Lightning / Fire / Cold / Trap] Skills`** — **главный мультипликатор цены**.
     - `+3` (на соответствующих категориях/амулетах) с любыми 2 полезными статами (Life/ES/Spirit/Res/Crit/Cast Speed) = **5–50+ Div**.
     - `+2` + `Spirit (40+)` или `T1 Life/ES%` + `Res/Crit/Rarity` = **1–15+ Div**.
  2. **`+40..+50+ to Spirit`** — массовый спрос у всех билдов (ауры, Heralds, Minions, Cast on X). `Spirit 45+` + `+2/+3 Skills` или `T1 Life/ES%` + `Res/Rarity` = **2–30+ Div**.
  3. **`45–50%+ increased maximum Energy Shield`** (`explicit.stat_2482852589`, **глобальный!**) + `Flat ES` + `Spirit` / `+Spell Skills` / `Int` / `Res` = **2–25+ Div**.
  4. **Attribute / Crit / Rarity Stackers:** `% increased Attributes` / `All Attributes (16+)` + `Crit Damage Bonus (30%+)` + `Crit Chance` + `Life/ES`.
  5. **Bloodforged Amulets (`Rithva` / `Sevira`):**
     - `+(2-3) to Level of all Warcry Skill Gems` (Titan/Slams), `Grants Skill: Unleash / Sigil of Power / Spellslinger`, `Skills which can be boosted by Elemental Ground Surfaces can also be Boosted by Blood Ground` (Sevira — топ под Blood Pool/Sand Disks!), `Gain 1 Darkness on Hit with Chaos Skills` (Acolyte of Chayula!).
- **Что НЕ продаётся (< 1c):**
  - Амулет БЕЗ `+Skills`, БЕЗ `Spirit (35+)`, БЕЗ `40%+ Max ES` и БЕЗ `Crit + T1 Life + Double T1 Res + Rarity`. Даже `T1 Life + T1 Fire Res + T1 Cold Res` на амулете без `+Skills/Spirit/ES%` обычно стоит `1–5c` (а с T2 роллами `< 1c`), т.к. слот слишком важен для урона и Spirit.

---

### 2.3. Пояса (Belts)
- **Топ-базы (`iLvl 78–82+`):** `Heavy Belt` (Strength -> Life), `Utility Belt` (instant flask recovery), `Ornate Belt` (Reduced Charm Charges Used — резко вырос в цене в 1.0!), `Fine Belt` (Flask charges), `Double Belt` / `Plate Belt`.
- **Что стоит 1+ Divine:**
  1. **Charm-мета (Patch 1.0):**
     - **3 Charm Slots** (`Has 2 Charm Slots` + Bloodforged `+1 Charm Slots` от Sevira) — **S-tier (5–40+ Div)**.
     - **2 Charm Slots** (`Has 2 Charm Slots`) — **обязательный минимум** для дорогого редкого пояса (пояс с 1 слотом теряет 60–80% стоимости, если только не имеет god-tier 5x T1 Life+Str+Triple Res+Chaos Res).
     - `Reduced Charm Charges Used` + `Increased Charm Charges Gained` в связке с 2 Charm Slots + Life + Res.
  2. **Bloodforged Belts (`Bloodvial of Sevira` — супер-чейз!):**
     - `(15-20)% increased bonuses gained from left/right Equipped Ring` (`explicit.stat_513747733`, `explicit.stat_3885501357`) — мини-Ingenuity на редком поясе! С `Life + Res + 2 Charm Slots` стоит **5–50+ Div**.
     - `+1 Charm Slots` (доводит пояс до 3 слотов).
  3. **Классический Heavy Tank Belt:** `Has 2 Charm Slots` + `T1 Life (140+)` + `T1 Strength (30+)` (псевдо-Life 200+!) + `Total Ele Res >= 90%` + `Chaos Res (22%+)`.
  4. **Flask Utility Belt:** `T1 Life` + `Reduced Flask Charges Used` / `Flask Life Recovery Rate` + `2 Charm Slots` + `Double/Triple T1 Res`.
- **Что НЕ продаётся (< 1c):**
  - 1 Charm Slot пояс с 2–3 средними резистами и средним Life/Mana/Thorns/Armour (пример из лога: `ARMAGEDDON TRAP` — в лучшем случае 1–3c, чаще мусор).
  - Пояса с `Flat Armour`, `Thorns`, `Stun Threshold`, `Low Mana` даже при T1.

---

### 2.4. Броня: Сапоги, Перчатки, Шлемы, Нагрудники (AR / EV / ES / Runic Ward / Deflection)

#### A. Сапоги (Boots)
- **ЖЁСТКОЕ ПРАВИЛО РЫНКА (Hard Gate):** Сапоги **без `>= 25% Movement Speed`** практически **не продаются (< 1–3c)**, даже если на них `T1 Life + Triple T1 Res + T1 Chaos Res`!
  - `35% Movement Speed` (требует `iLvl 82`!) + `T1 Life / High ES` + `Double Res / Chaos Res / Rarity` = **2–30+ Div**.
  - `30% Movement Speed` + `T1 Life/ES` + `Total Ele Res >= 75%` + `Chaos Res` = **1–6 Div**.
  - `25% Movement Speed` — только бюджет (1–15c), если нет идеальных 4x T1 остальных статов.
  - **Bloodforged Boots (`Eldra`):** `Cannot be Frozen` (`explicit.stat_876831634`) + `30–35% MS` + `Life/ES + Res` = **S-tier (5–25+ Div)**!
  - **Топ-базы:** `Sekhema Sandals` (ES), `Dragonscale/Serpentscale Boots` (EV), `Bastion/Blacksteel Sabatons` (AR/EV), `Monument/Totemic Greaves` (AR).

#### B. Перчатки (Gloves)
Перчатки — второй по важности атакующий слот после оружия и амулета.
- **Что стоит 1+ Divine:**
  1. **Melee / Attack Gloves (огромный спрос от Master at Arms!):**
     - **`+2 to Level of all Melee Skills`** (`explicit.stat_9187492`) — на перчатках это **T1 S-tier**! В связке с `Attack Speed (12–16%)` + `T1 Flat Phys/Ele to Attacks` + `Life/Res` = **3–35+ Div**.
     - `Attack Speed (14%+)` + `2x Flat Damage to Attacks` + `T1 Life / High ES` + `Res/Rarity/Crit Damage Bonus` = **1–15 Div**.
  2. **Caster / ES Gloves:** `High Flat ES + % ES (250–350+ ES Q20)` + `Cast Speed` / `Int` / `Res` / `Rarity` / `Mana`.
  3. **Bloodforged Gloves (`Eldra`):** `Critical Strikes have Culling Strike` (`explicit.stat_2996445420`) — огромный спрос на крит-атакерах и кастерах!
- **Что НЕ продаётся (< 1c):** перчатки с `T1 Life + Double Res`, но без `Attack Speed`, без `+Melee Skills`, без `Flat Attack` и без `300+ ES` (обычно 1–5c).

#### C. Шлемы (Helmets)
- **Что стоит 1+ Divine:**
  1. **Pure ES Helmets (топ ликвидность под CI / Hybrid / Acolyte / Infernalist):** `400–550+ Energy Shield (Q20)` + `Int / Res / Chaos Res / Item Rarity (22%+)` = **2–25+ Div**. Базы: `Kamasan Tiara`, `Ancestral Tiara`, `Sandsworn Tiara`.
  2. **Minion / Aura / Rarity Helmets:** `+2 to Level of all Minion Skills` + `High ES/Life` + `Res/Rarity` = **2–20+ Div**.
  3. **Armour / Hybrid Helmets (Master at Arms / Titan):** `T1 Life (120+)` + `High AR / AR+EV (700–1000+ Q20)` + `% of Armour also applies to Elemental Damage` (`explicit.stat_3362812763`) или `Gain Deflection Rating equal to % of Evasion/Armour` + `Chaos Res / Double Res / Rarity` = **1–10+ Div**.
  4. **Bloodforged Helmets (`Eldra`):** `Skills generate (3-5) Glory when you Warcry` (нишево под Titan), `Curse Skills have reduced Duration` (нишево).
- **Что НЕ продаётся (< 1c):** шлемы с < 300 ES или < 600 AR/EV и просто `Life + 2x mid Res` без Rarity/Chaos Res/Minion Levels/Ele Armour/Deflection.

#### D. Нагрудники (Body Armour)
Конкуренция с мощными униками (`Pragmatism`, `Temporalis`, и др.) задаёт **высокую планку** к редким нагрудникам.
- **Что стоит 1+ Divine:**
  1. **High Pure ES Chest:** `800–1100+ Energy Shield (Q20)` + `Spirit (45+)` или `Chaos Res + Double T1 Res / Int` = **3–40+ Div** (базы: `Vile Robe`, `Altar Robe`, `Elementalist Robe`).
  2. **Spirit + High Defense Chest:** `Spirit (45–60+)` + `High EV / AR+EV / ES (1800+ AR/EV или 600+ ES)` + `T1 Life (140+)` + `Double/Triple Res / Chaos Res` = **2–25+ Div**.
  3. **Armour / Deflection Tank Chest (Master at Arms / Titan / Infiltrator):** `2200–3200+ AR / AR+EV (Q20)` + `T1 Life (150+)` + **`% of Armour also applies to Elemental Damage`** (30–40%+) или **`Gain Deflection Rating equal to % of Evasion/Armour`** + `Chaos Res / All Ele Res` = **2–20+ Div**.
  4. **Bloodforged Chest (`Eldra`):**
     - `Corrupted Blood cannot be inflicted on you` (`explicit.stat_1658498488`) — S-tier суффикс!
     - `Gain (5-10)% of maximum Life as Extra maximum Energy Shield` (`explicit.stat_1228337241`) — S-tier для гибридов!
     - `(10-15)% of Evasion Rating also grants Elemental Damage reduction` (`explicit.stat_2733471571`) — A-tier для EV/Infiltrator/Deadeye.
     - `(15-20)% of Elemental Damage taken Recouped as Life` (`explicit.stat_3348123876`) — A-tier.
- **Runeforged / Runic Ward — критическая калибровка:**
  - `Runeforged` базы получают `Runic Ward`, но теряют до **65% AR/EV/ES** на `iLvl 80+`.
  - **Вывод для оценки:** Не давать бонус «за само слово Runeforged». Ценить **только** если есть синергия: высокий `Runic Ward` (`# to maximum Runic Ward` + `% increased Runic Ward`) + `Life + Chaos/Ele Res` + специфический мод вроде `Gain Deflection Rating` / `Gain % of Damage as Extra Ele while missing Runic Ward` / `Increased Attack Speed while missing Runic Ward`. Иначе полу-убитая Runeforged-броня с 400 AR вместо 1800 AR — это **ложный позитив (< 1c)**.
- **Бонусные оффхенды (Shields / Focus / Quivers):**
  - **Focus (очень высокий спрос!):** `+2 to Level of all Spell Skills` + `High ES (300–450+ Q20)` + `Spell Damage % (80%+)` + `Cast Speed / Crit / Res` = **3–40+ Div**.
  - **Quiver (Deadeye/Bow):** `+2 to Level of all Projectile Skills` + `Attack Speed` + `Flat Damage to Attacks` + `Projectile Speed` + `Crit Chance / Crit Damage Bonus` + `Increased Damage with Bow Skills` = **2–50+ Div**.
  - **Shield:** `High Block Chance` + `T1 Life / High ES` + `High AR` + `All Ele Res / Chaos Res / Max Res / Armour applies to Ele` = **1–15+ Div**.

---

### 2.5. Оружие (Weapons)
Главный принцип рынка оружия в PoE 2: **разделять 1H и 2H по порогам DPS**, и **разделять Attack vs Caster оружие**.

#### A. Two-Handed Swords (Король лиги CoW — Master at Arms!)
- **Топ-базы (`iLvl 81–82`):** `Greatsword`, `Tyrant Blade`, `Vampiric Longsword`, `Balanced Longsword`, `Dread Longsword`, `Claymore`.
- **Пороги pDPS (Q20):**
  - `< 500 pDPS` — **мусор (< 1c)** (даже если есть 1–2 T1 мода без `% Phys`).
  - `550–650 pDPS` — **средний сегмент (15–50c / 0.5–2 Div)**, если есть `+3..+5 Attack/Melee Skills` или Bloodforged / Sand Disks (подтверждено логами: `APOCALYPSE SLICER` 562 pDPS = ~2 Div, `DEMON SKEWER` 611 pDPS = ~45c).
  - `700–850+ pDPS` — **1.5–15+ Div**; с `+4..+6 Attack/Melee Skills` + `Attack Speed (20%+)` / `Crit` / `Gain % Extra Ele` / `Effect of Socketed Augment Items` = **15–100+ Div**.
- **Коронные CoW-моды на 2H Swords:**
  - `Your Sand Disks are Vampiric` (`explicit.stat_2092597503`) + `Trigger Blood Pool when your Sand Disks expire` (`explicit.stat_4084872391`) — сильный премиум-множитель на 550+ pDPS мечах!
  - `Trigger Flesh Chunks on kill` (`explicit.stat_1549421412`), `Strikes deal Splash Damage` (`explicit.stat_3675300253`), `Trigger Impaling Blade when you Heavy Stun an enemy` (`explicit.stat_3566888924`).
  - `% increased effect of Socketed Augment Items` (`explicit.stat_2081918629`) — **S-tier крафтовый/эндгейм префикс/суффикс** на 2–3-сокетном оружии!

#### B. One-Handed Swords / Maces / Axes / Spears / Daggers
- **Пороги pDPS (Q20):** для **1H оружия** пороги существенно ниже 2H!
  - `350–440 pDPS` (или `420–500 eDPS`) + `Attack Speed / Crit / +Skills` = **1–4 Div**.
  - `450–550+ pDPS` (1H) = **5–30+ Div**.
- **2H Maces (Titan Slam):** требуют `750–950+ pDPS` + **`+5..+7 to Level of all Melee/Attack Skills`** (абсолютный топ для слэмов!) + `Attack Speed` / `Reduced Attribute Requirements` (нишево для Giant's Blood) / Bloodforged `Impales on Hit with Slam` / `Trigger Crater` / `Trigger Skittering Stone`.

#### C. Bows & Crossbows
- **Топ-базы:** `Gemini Bow` (+1 Arrow implicit), `Warmonger Bow`, `Bombard Crossbow` (+1 Grenade/Bolt), `Siege Crossbow`.
- **Пороги (Q20):**
  - `550–680 pDPS` или `650–800 Tri-Ele DPS` + `+4..+5 Projectile/Attack Skills` + `Attack Speed` = **2–10 Div**.
  - `750+ pDPS` или `850+ eDPS` + **`Bow Attacks fire # additional Arrows`** (`explicit.stat_3885405204`) / `Surpassing chance to fire additional Projectile` + `Crit Chance (local)` + `Crit Damage Bonus` = **15–100+ Div**.
  - **Bloodforged (`Komaki`):** `Always Poison on Hit with Attacks` (Bows, Acolyte/Pathfinder), `Repeatable Attacks have (15-25)% chance to Repeat an additional time`, `(15-25)% chance to double Projectiles of Merging Skills` (Crossbows), `Trigger Ice Fragments when you Hit a Frozen enemy`.

#### D. Talismans (2H Martial Weapon для Druid Shapeshifter)
- **Топ-базы (`iLvl 81–82`):** `Magi Talisman` (high crit + AS + Max Rage implicit), `Jade Talisman` (highest base phys), `Thunder Talisman`, `Ashbark Talisman`, `Vicious Talisman`. **2–3 сокета критически повышают цену базы.**
- **Что стоит 1+ Divine:**
  - `600–800+ pDPS` (или `700+ total DPS` с `Gain % of Physical Damage as Extra Cold/Lightning/Fire`) + **`+4..+6 to Level of all Attack Skills`** + `Attack Speed (15%+)` + `Crit Damage Bonus` / `Onslaught` / `Str/Dex`.
- **Мусор (< 1c):** Талисманы с `< 400 DPS` или со Spell-модами / случайными Flammability/Ailment без высокого Phys/Ele урона.

#### E. Wands, Sceptres, Staves (Caster & Minion Weapons)
Здесь **pDPS / Flat Attack / Local Phys = ПОЛНЫЙ МУСОР (0 ценности)**.
- **Wands (1H Caster):**
  - **`+4` / `+5 to Level of all [Lightning/Fire/Cold/Chaos/Physical] Spell Skills`** или **`+2..+3 to Level of all Spell Skills`** — обязательный якорь!
  - Синергия на **2–30+ Div:** `+4/+5 [Element] Spell Skills` + `Spell Damage % (80%+)` / `Elemental Damage % (70%+)` + `Gain % of Damage as Extra [Element/Chaos]` (`explicit.stat_3278136794`, `3015669065`, `2505884597`, `3398787959`) + `Cast Speed (20%+)` + `Crit Chance for Spells / Crit Damage Bonus / Max Mana`.
  - Без `+3..+5 Skills` жезл почти никогда не стоит 1+ Div (даже с T1 Spell Damage + T1 Cast Speed).
- **Staves (2H Caster):**
  - Конкурируют со связкой `Wand + Focus` (которые вместе дают до `+7 Spell Skills` + огромный ES!). Поэтому посох стоит `1+ Div` **ТОЛЬКО** при **`+5..+7 to Level of all [Element] Spell Skills`** (или `+3..+4 all Spell Skills`) + `120%+ Spell Damage` + `Gain Extra Damage` + `Cast Speed (25%+)`. Посох с `+2/+3` — почти всегда **мусор (< 1c)**.
- **Sceptres (Minion / Aura / Spirit):**
  - **`+4` / `+5 to Level of all Minion Skills`** (`explicit.stat_2162097452`) + **`% increased Spirit (45–65%+)`** (`explicit.stat_3984865854` / `1416406066`) — это база ценой **3–50+ Div**!
  - Добивающие моды: `Allies in your Presence deal #% increased Damage` (`explicit.stat_1798257884`), `Allies in your Presence have #% increased Attack/Cast Speed`, `Allies in your Presence Gain #% of Damage as Extra Fire/Cold/Lightning/Chaos`, `Minions have #% increased Max Life / Crit`.
  - **Критично:** В текущей матрице НЕТ `% increased Spirit` и НЕТ `Allies in your Presence` — то есть бот сейчас **полностью слеп** к топовым Sceptres за 10–40 Div!

---

### 2.6. Самоцветы (Jewels: Ruby / Emerald / Sapphire / Time-Lost)

> **Важно:** В текущем `TradeService.cs` категория `JEWEL` даже не замаплена в `MapCategoryToTradeOption`, а в `stat_matrix.json` вообще отсутствуют почти все jewel-специфичные статы (оценка держится только на слепом `extraGameT1 * 24`!).

- **Обычные редкие самоцветы (4 мода максимум; 5 с Desecration/Fracture):**
  - В 1.0 **Critical Hit Chance не роллится** на обычных самоцветах — главный фокус на **Critical Damage Bonus**, **Attack/Cast Speed**, **Max ES**, **Max Life**, **Penetration / Magnitude / Quiver Bonus / Block / Rage**.
  - **1–2 полезных мода = мусор (< 1c)** (крафт Transmute+Aug+Regal+Exalt дешёвый).
  - **3 синергичных T1/T2 мода = 0.5–3 Div**; **4 синергичных мода = 3–15+ Div**.
  - **Ruby (Str / Melee / Fire / Armour / Rage):** `Max Life %` (если доступно) / `Armour %` + `Melee/Physical/Fire Damage` + `Attack Speed (Melee/Swords/Maces)` + `Rage on Melee Hit / Max Rage` + `Block Chance` + `Ignite Magnitude` + `Fire Penetration`.
  - **Emerald (Dex / Bow / Crossbow / Poison / EV):** **`% increased Bonuses gained from Equipped Quiver`** (`explicit.stat_1200678966` — S-tier!) + `Attack Speed` + `Critical Damage Bonus` + `Projectile/Bow/Crossbow Damage` + `Movement Speed` + `Evasion %` + `Poison/Ailment Magnitude`.
  - **Sapphire (Int / Spell / Cold / Chaos / ES):** **`% increased maximum Energy Shield`** (`explicit.stat_2482852589` — S-tier!) + `Faster start of ES Recharge` + `Spell / Cold / Chaos Damage` + `Cast Speed` + `Critical Damage Bonus` + `Cold/Elemental Penetration` + `Minion Damage`.
- **Time-Lost Jewels (`Time-Lost Ruby / Emerald / Sapphire`):**
  - **S-tier якоря (моментально 1–50+ Div при хорошей комбинации):**
    1. `Upgrades Radius to Large` (`explicit.stat_3891355829|2`) или `Upgrades Radius to Medium` (`explicit.stat_3891355829|1`).
    2. `#% increased Effect of Small Passive Skills in Radius` (`explicit.stat_1060572482`, особенно `20–30%`).
    3. Сильные `Small Passive Skills in Radius also grant ...`: `Maximum Energy Shield`, `Elemental/Cold/Fire/Lightning/Spell/Attack/Projectile/Chaos Damage`, `Resistance Penetration`, `Mana Regen`.
    4. Сильные `Notable Passive Skills in Radius also grant ...`: `+1 to Maximum Rage`, `Spirit`, `Movement Speed`, `Attack/Cast Speed`, `Critical Damage Bonus`, `Sand Disk Area/Travel Distance`, `Additional Projectile when Forking`.

---

### 2.7. Лиговые моды Conquerors of Wraeclast и специальные теги

| Система / Тег | Как попадает на предмет | Рыночный эффект и самые дорогие моды |
| :--- | :--- | :--- |
| **Forgemark / `(fractured)`** | Varric's Reforging Bench (залоченный мод) | **Огромная ценность на чистых базах `iLvl 81–82+`**, если зафрактурен S-tier стат: `35% MS` на сапогах, `T1 % Phys` (155%+) на 2H Sword/Bow/Crossbow/Talisman, `+3/+5 Skills`, `T1 Spirit`, `T1 % Max ES`, `T1 Attack Speed`. Мусорный fractured-мод (Light Radius/Thorns) = **убивает базу (0c)**. |
| **Bloodforged — `Bloodvial of Komaki` (Weapons)** | Суффикс оружия после Reforging | **S/A-tier:** `Strikes deal Splash Damage` (`stat_3675300253`), `Trigger Flesh Chunks on kill` (`stat_1549421412`), `Trigger Impaling Blade when you Heavy Stun` (`stat_3566888924`), `Always Poison on Hit with Attacks` (Bows), `Repeatable Attacks have (15-25)% chance to Repeat` (`stat_3182919012`), `Double Projectiles of Merging Skills` (Crossbows), `Trigger Ice Fragments` (`stat_4172329735`). |
| **Bloodforged — `Bloodvial of Eldra` (Armour)** | Суффикс брони после Reforging | **S-tier:** `Cannot be Frozen` (Boots, `stat_876831634`), `Corrupted Blood cannot be inflicted on you` (Chest, `stat_1658498488`), `Gain (5-10)% of maximum Life as Extra maximum ES` (Chest, `stat_1228337241`), `Critical Strikes have Culling Strike` (Gloves, `stat_2996445420`). **A-tier:** `(10-15)% of Evasion also grants Ele Damage reduction` (`stat_2733471571`), `(15-20)% of Ele Damage taken Recouped as Life` (`stat_3348123876`). |
| **Bloodforged — `Bloodvial of Rithva` (Rings/Amulets)** | Суффикс бижутерии после Reforging | **S-tier:** `(5-10)% increased Reservation Efficiency of Skills` (Ring, `stat_2587176568`), `+(2-3) to Level of all Warcry Skill Gems` (Amulet). **A-tier:** `Grants Skill: Unleash / Sigil of Power / Spellslinger`, `+1 Wind Skill Gems`. |
| **Bloodforged — `Bloodvial of Sevira` (Amulets/Belts)** | Pinnacle Boss Sevira — самый дорогой пул! | **S+-tier (Multi-Divine!):** `(15-20)% increased bonuses gained from left/right Equipped Ring` (Belt, `stat_513747733` / `stat_3885501357`), `+1 Charm Slots` (Belt, `stat_554899692`), `Boosted by Blood Ground` (Amulet, `stat_1094683419`), `Gain 1 Darkness on Hit with Chaos Skills` (Amulet). |
| **Sand Disks & Blood Pool** | Спец-моды Duelist/CoW (2H Swords / Jewels) | **A/S-tier в связке с 550+ pDPS:** `Your Sand Disks are Vampiric` (`stat_2092597503`), `Trigger Blood Pool when your Sand Disks expire` (`stat_4084872391`). Без базового pDPS на мече — Low/Craft-only. |
| **Desecrated (`desecrated.*`)** | Well of Souls / Abyssal Bones | Позволяет получать 5-й мод на самоцветах или таргетные префиксы/суффиксы (`+Skills`, `Additional Projectile`, `Spirit Reservation Efficiency`, `Armour applies to Ele`, `Deflection`). |
| **Runeforged / Runic Ward** | Verisium Anvil | **Нишевый B/Low-tier** (анти-паттерн на чистых ES/AR базах из-за -65% штрафа). Ценен только при `Runic Ward` стаке + `Deflection` / `while missing Runic Ward` (`Extra Damage` / `Attack Speed`). |

---

## 3. Сводная таблица рыночной востребованности статов (CoW 1.0)

| Стат / Мод | Demand Tier | Точный `tradeStatId` (`poe2_stats.json`) | Где реально ценится (и пороги) | Где бесполезен / вреден | Ключевые синергии (скачок до 1–50+ Div) |
| :--- | :---: | :--- | :--- | :--- | :--- |
| **`+Level of all Spell / [Ele/Chaos/Phys] Spell Skills`** | **S** | `explicit.stat_124131830` (Spell), `1545858329` (Light), `591105508` (Fire), `2254480358` (Cold), `4226189338` (Chaos), `1600707273` (Phys) | **Amulet** (`+2..+3`), **Focus** (`+2`), **Wand** (`+4..+5`), **Staff** (`+5..+7`) | На 2H Staff `+2..+3` = почти мусор; на Attack-базах не бывает | `+Skills` + `Spell Dmg %` + `Gain Extra Ele/Chaos` + `Cast Speed` (Wand/Staff); `+Skills` + `Spirit` + `Max ES %` (Amulet) |
| **`+Level of all Melee / Attack / Projectile Skills`** | **S** | `explicit.stat_9187492` (Melee), `3035140377` (Attack), `1202301673` (Proj) | **Gloves** (`+2 Melee` = T1!), **Amulet** (`+2..+3`), **Quiver** (`+2 Proj`), **2H/1H Weapons & Talismans** (`+4..+7`; `+3` = T2) | На 2H оружии без pDPS (`<500`) — мусор; `+1` почти везде Low | `+Melee` + `AS` + `Flat Phys` + `Life` (Gloves); `+4..+6 Attack` + `700+ pDPS` + `AS/Crit` (2H Sword/Mace/Bow/Talisman) |
| **`+Level of all Minion Skills`** | **S** | `explicit.stat_2162097452` | **Sceptre** (`+4..+5`), **Amulet** (`+2..+3`), **Helmet** (`+2`) | Без `Spirit %` на Sceptre цена ниже в 3–5x | `+4..+5 Minion` + `45%+ Spirit` + `Allies in Presence Dmg/AS` (Sceptre); `+2` + `400+ ES` (Helmet) |
| **`Movement Speed %`** | **S** | `explicit.stat_2250533757` | **Boots** (T1 `35%` = iLvl 82, T2 `30%`, T3 `25%`), **Time-Lost/Emerald Jewels** | На Boots `< 25%` = авто-дегрейд предмета до мусора! | `35% MS` + `T1 Life / 250+ ES` + `Double Res + Chaos Res` (или `Cannot be Frozen`) |
| **`Spirit` (Flat & `% increased Spirit`)** | **S** | `explicit.stat_3981240776` (Flat), `explicit.stat_3984865854` (`%`) | **Amulet** (`40–50+`), **Body Armour** (`45–60+`), **Sceptre** (`% Spirit 45%+`) | На остальных слотах почти не роллится | `Spirit 45+` + `+2/+3 Skills` + `ES%/Life` (Amulet); `Spirit 50+` + `800+ ES / 2200+ AR-EV` (Chest) |
| **`Sevira Ring Bonus %` / `+1 Charm Slot` (Bloodforged)** | **S** | `explicit.stat_513747733` (Left), `3885501357` (Right), `554899692` (+Charm) | **Belts** (`15–20%` Ring bonus; 3rd Charm Slot) | — (эксклюзив поясов) | `Ring Bonus 18–20%` + `2 Charm Slots` + `T1 Life` + `Res` = **10–50+ Div** |
| **`Has 2 Charm Slots` (Belt)** | **S (gate)** | `explicit.stat_2582079000` | **Belts** (2 слота = базовый стандарт эндгейма; 3 = Bloodforged S+) | 1 слот резко обесценивает пояс | `2 Charm Slots` + `T1 Life` + `Str` + `90%+ Ele Res` + `Chaos Res` |
| **`Additional Arrows / Projectiles`** | **S** | `explicit.stat_3885405204`, `explicit.stat_2463230181` | **Bows** (`+1/+2 Arrows`), **Crossbows** (Double Merging) | На луке с `< 400 DPS` только как крафт-база | `+1/+2 Arrows` + `650+ pDPS/eDPS` + `Crit/AS` + `+Proj Skills` |
| **`% increased effect of Socketed Augment Items`** | **S** | `explicit.stat_2081918629` | **2H/1H Weapons (2–3 сокета)**, **Armour (2 сокета)** | На 0–1 сокет предметах почти бесполезен | `Socketed Effect` + `2–3 Sockets` + `High pDPS` / `High ES` |
| **`Time-Lost Radius (Med/Large)` & `% Effect of Small Passives`** | **S** | `explicit.stat_3891355829\|2`, `3891355829\|1`, `explicit.stat_1060572482` | **Time-Lost Jewels** (Ruby / Emerald / Sapphire) | Обычные слоты не имеют | `Large Radius` + `20–30% Small Passive Effect` + `ES / Ele Pen / Max Rage / Dmg` |
| **`Gain % of Damage as Extra [Fire/Cold/Light/Chaos]`** | **S / A** | `explicit.stat_3015669065`, `2505884597`, `3278136794`, `3398787959` | **Wands, Staves, Talismans, Bows, Sceptres (Allies)** (`20–35%+`) | На чистом Phys-оружии с плохим pDPS не спасает | `Gain Extra` + `+4/+5 Spell Skills` + `Spell Dmg %` + `Cast Speed`; на Talisman + `pDPS` |
| **`% increased maximum Energy Shield` (Global)** | **S / A** | `explicit.stat_2482852589` *(исправить в матрице!)* | **Amulets** (`40–50%+`), **Sapphire Jewels** (`12–20%`) | Не путать с локальным `stat_4015621042`! | `45%+ Max ES` + `Flat ES` + `Spirit / +Spell Skills` (Amulet); `Max ES %` + `Dmg + Cast Speed` (Sapphire) |
| **`Bloodforged S-Suffixes` (`Cannot be Frozen`, `CB Immune`, `Crit Cull`, `Life as Extra ES`, `Reservation Eff`)** | **S / A** | `explicit.stat_876831634`, `1658498488`, `2996445420`, `1228337241`, `2587176568` | **Boots / Chest / Gloves / Rings** (слот-специфично) | На предмете с плохими префиксами не продаётся дорого | Любой Bloodforged S-суффикс + 2–3 T1 базовых префикса своего слота |
| **`Local Physical Damage %` + `Flat Phys Weapon`** | **S (Weapons)** | `explicit.stat_1509134228`, `explicit.stat_1940865751` | **2H/1H Swords, Maces, Bows, Crossbows, Talismans, Quarterstaves** | **Dead** на Wands/Sceptres/Staves; одиночный без пары = мусор | Оба префикса (`150%+ Phys` + `T1 Flat Phys` + Hybrid) + `AS` + `+Attack Skills` |
| **`Flat Damage to Attacks` (Phys / Cold / Fire / Light / Chaos)** | **A (S при 2–3x)** | `explicit.stat_3032590688` (Phys), `4067062424` (Cold), `1573130764` (Fire), `1754445556` (Light), `674553446` (Chaos) | **Rings, Gloves, Quivers** (особенно **2–3x стак**!) | **Dead** на кастер-бижутерии (с Cast Speed/Spell); 1 слабый ролл на кольце = 0.5c | **2–3x Flat Attack** + `T1 Life` + `Res/Rarity` (Ring); `Flat` + `+2 Melee` + `AS` (Gloves) |
| **`Maximum Life`** | **A** | `explicit.stat_3299347043` | **Все слоты брони и бижутерии** (T1: `110–150+` по слотам) | **Dead** на Pure ES/CI базах (`Vile Robe`, `Kamasan Tiara`) — занимает префикс ES! | `T1 Life` + `Triple Res / Chaos Res` + слотовый якорь (MS / Spirit / 2x Flat / 2 Charm Slots) |
| **`Maximum Energy Shield` (Local Flat + Local %)** | **A (S при high total)** | `explicit.stat_4052037485` (Flat Local), `explicit.stat_4015621042` (`% Local`) | **Body Armour** (`750+`), **Helmet** (`400+`), **Focus** (`300+`), **Boots/Gloves** (`220+`) | На AR/EV базах не бывает; одиночный T2 без пары = Low | `T1 Flat ES` + `T1 % ES` + `Hybrid ES` (3x ES префикс) + `Int / Chaos Res / Rarity / Spirit` |
| **`Chaos Resistance`** | **A** | `explicit.stat_2923486259` | **Rings, Amulets, Belts, Boots, Gloves, Helmets, Chest** (T1 `22–27%`) | На CI-базах (Pure ES) ценится меньше, но всё равно продаётся гибридам | `Chaos Res 22%+` + `Total Ele Res >= 80%` + `T1 Life` + слотовый якорь |
| **`All Elemental Resistances`** | **A** | `explicit.stat_2901986750` | **Rings, Amulets, Belts, Chest, Shields** (T1 `14–16%` = `42–48%` pseudo) | Само по себе без Life/урон-якоря = мусор | `All Ele Res 14%+` + `Single T1 Res` + `Chaos Res` + `Life` |
| **`Item Rarity of Items Found %`** | **A** | `explicit.stat_3917489142` | **Rings, Amulets, Helmets, Gloves, Boots** (T1 `22–28%+`; двойной P+S ролл = `40%+`!) | Роллы `< 16%` почти не влияют на цену; **Dead** на оружии | `Rarity 22%+` (или 35%+ double) + `T1 Life/ES` + `High Res / Dual Flat / 35% MS` |
| **`Attack Speed %` (Local Weapon vs Global)** | **A** | `explicit.stat_210067635` (Local), `explicit.stat_681332047` (Global) | **Weapons** (`18–25%`), **Gloves** (`12–16%`), **Quivers**, **Jewels** | **Dead** на Caster Weapons/Gloves с Cast Speed | `Local AS 20%+` + `High pDPS` (Weapon); `AS 14%+` + `+2 Melee` + `Flat` (Gloves) |
| **`Cast Speed %`** | **A** | `explicit.stat_2891184298` | **Wands, Staves, Focus, Amulets, Rings, Sapphire Jewels** (`18–28%`) | **Dead** на Attack Rings/Weapons (Split Identity!) | `Cast Speed 20%+` + `+Spell Skills` + `Spell Dmg` (Wand/Focus); `Cast Speed` + `Mana` + `Mana Regen` (Ring) |
| **`% of Armour also applies to Elemental Damage`** | **A** | `explicit.stat_3362812763` | **Body Armour, Helmets, Shields, Boots, Gloves** (STR / STR-DEX базы, `25–40%+`) | **Dead** на Pure ES / Pure EV базах без Armour | `Ele Armour 30%+` + `High AR (1800+)` + `T1 Life` + `Chaos/Ele Res` |
| **`Gain Deflection Rating equal to % of EV / AR`** | **A / B** | `explicit.stat_3033371881` (EV), `explicit.stat_1752419596` (AR) | **EV / AR-EV Body Armour, Boots, Gloves, Helmets** (`20%+`) | Бесполезен на Pure ES базах | `Deflection` + `High EV/AR` + `Life` + `Res` (Infiltrator / Deadeye / Hybrid Tank) |
| **`Sand Disks Vampiric` / `Trigger Blood Pool` / `Flesh Chunks`** | **A (CoW)** | `explicit.stat_2092597503`, `4084872391`, `1549421412` | **2H Swords / 1H Swords** (Master at Arms / Sand & Blood Duelist) | Без `500+ pDPS` на 2H мече цена низкая | `Vampiric Sand Disks` + `Blood Pool` + `550–750+ pDPS` + `+Attack Skills` |
| **`Critical Damage Bonus %` / `Local Crit Chance`** | **A / B** | `explicit.stat_3556824919` / `2694482655` (Bonus), `explicit.stat_518292764` (Flat Local Crit), `737908626` (Spell Crit) | **Weapons** (`+#% to Critical Hit Chance` = local base crit!), **Amulets, Quivers, Gloves, Jewels** | В 1.0 общий `% increased Crit Chance` (не local) слабее — не переоценивать в соло | `Base Crit +3–4%` + `Crit Damage Bonus` + `High DPS / +Skills` |
| **`% increased Bonuses from Equipped Quiver`** | **S (Jewel)** | `explicit.stat_1200678966` | **Emerald Jewels** (`10–15%`) | Не бывает на др. слотах | `Quiver Bonus` + `Bow/Proj Dmg` + `AS` + `Crit Damage Bonus` |
| **`Single Elemental Resistance (Fire/Cold/Light)`** | **B** | `explicit.stat_3372524247`, `4220027924`, `1671376347` | Все слоты брони/бижутерии (T1 `36–45%`) | 1 одиночный рез = **мусор**; ценится **сумма** (`PseudoTotalEleRes >= 85–100%+`) | `2–3x T1 Res` (`90%+ total`) + `Chaos Res` + `T1 Life/ES` + слотовый якорь |
| **`Spell Damage %` / `Elemental Damage with Attacks %`** | **B** | `explicit.stat_2974417149`, `explicit.stat_387439868` | **Wands/Staves/Focus** (`Spell % 80%+`); **Bows/Crossbows/Quivers/Belts/Weapons** (`WED 80%+` при наличии Ele DPS) | **Dead** на Pure Phys 2H Swords (пример из лога `OBLIVION BITE` / `ONSLAUGHT SPIKER`!); на Wands без `+Skills` = Low | `Spell %` + `+4/+5 Spell Skills` + `Gain Extra`; `WED %` + `Tri-Ele Bow/Crossbow` |
| **`Attributes (Str / Dex / Int / All Attr)`** | **B** | `explicit.stat_4080418644` (Str), `3261801346` (Dex), `328541901` (Int), `1379411836` (All), `3143208761` (`% Attr`) | **Amulets, Rings, Gloves, Helmets, Belts** (`Str 30+` = `+60 Life`!; `Int 30+` = Mana/ES; `All 16+`) | На оружии единичный атрибут — лишь приятный бонус, не драйвер цены | `Str 30+` + `T1 Life` (200+ pseudo-Life); `Int 30+` + `High ES`; `% Attr` + `All Attr` (Stackers) |
| **`Maximum Mana` & `Mana Regeneration Rate %`** | **B** | `explicit.stat_1050105434`, `explicit.stat_789117908` | **Rings, Amulets, Wands, Focus** (Caster / Archmage / MoM — `Mana 140+`, `Regen 55%+`) | **Dead** на Attack-броне/сапогах/поясах и Pure Phys мечах | `Mana 140+` + `Mana Regen 55%+` + `Cast Speed` + `Int / ES / +Spell Skills` |
| **`Allies in your Presence (Damage / AS / CS / Extra Ele)`** | **A (Sceptre)** | `explicit.stat_1798257884`, `1998951374`, `289128254` | **Sceptres** (Minion / Party / Companion) | Не бывает / бесполезно на других слотах | `Allies Damage / AS` + `+4/+5 Minion Skills` + `% Spirit` |
| **`Armour % / Evasion % / AR+EV %`** | **B** | `explicit.stat_2866361420`, `2106365538`, `2451402625` | **Body Armour, Shields, Helmets** (только в связке с T1 Flat -> высокий итоговый Q20 AR/EV) | **Анти-паттерн:** сейчас в матрице `AR+EV %` имеет вес `42` (как T1 Phys %!), что раздувает мусорную броню | `High Q20 AR/EV (2200+)` + `T1 Life` + `Spirit` / `Ele Armour` / `Deflection` + `Res` |
| **`Runic Ward` (Flat / % / Regen)** | **Low (B в нише)** | `explicit.stat_774059442`, `3336230913`, `830161081`, `4273473110` | **Runeforged Armour** (только для Infiltrator / Ward-билдов) | Вреден на обычных ES/AR базах из-за штрафа до -65% к базовой защите на iLvl 80 | `High Runic Ward` + `Deflection` + `Extra Damage / AS while missing Runic Ward` |
| **`Life/Mana Leech`, `Flask/Charm Recovery`** | **Low** | — | Приятный 5–6-й суффикс на Phys-оружии / кольцах / поясах | Никогда не делает предмет дорогим сам по себе | Только как доп. суффикс к уже готовому 3–4 T1 ядру |
| **`Light Radius`, `Thorns`, `Reduced Attribute Req`, `Stun Threshold / Duration`, `Life/Mana on Kill`, `Life Regen` (на оружии/бижутерии), `Accuracy` (соло), `Break % Armour` (соло), `Item Stun Buildup`** | **Dead** | — | **Нигде** (за редким исключением `Reduced Attr Req` на Giant's Blood 2H Mace — всё равно Low) | **Везде!** Занимают слот аффикса, часто провоцируют ложные срабатывания через `extraGameT1` | **Никаких** — при оценке вес `0`, и **не засчитывать** в `extraGameT1`! |

---

## 4. Аудит проблем текущих `stat_matrix.json`, `StatMatrix.cs`, `TradeService.cs` и `config.json`

В ходе сверки кода проекта с реальным рынком CoW 1.0 выявлено **10 критических перекосов и багов**:

1. **Regex-баг в `Energy Shield / Evasion / Armour %` (подтверждён в логе `ONSLAUGHT SPIKER`!):**
   - Текущий regex: `(\d+)%\s+increased\s+(?:Energy\s+Shield|Evasion|Armour)` без якоря `^`.
   - Ложно матчит **`Break 73% increased Armour`** на двуручном мече как T2 броню (+18 pts), вызывая `Grade S (100pts+SYN)` на мусорном мече за 0c!
   - **Фикс:** обязательный якорь `^` (или `^\+?`) у всех `% increased Armour / Evasion / Energy Shield` и запрет оценки этих модов на слотах `WEAPON` / `RING` / `AMULET` / `BELT`.

2. **Неверный `tradeStatId` для `Maximum Energy Shield % (Amulet)`:**
   - В `stat_matrix.json:267` указан `explicit.stat_4015621042` (`#% increased Energy Shield` — локальный мод брони!), хотя глобальный мод амулетов и самоцветов — **`explicit.stat_2482852589`** (`#% increased maximum Energy Shield`).
   - Аналогично для плоского `Maximum Energy Shield`: локальный мод брони `explicit.stat_4052037485`, а глобальный на бижутерии — **`explicit.stat_3489782002`**.

3. **Пустые `tradeStatId: ""` у 6 ключевых записей в `stat_matrix.json`:**
   - `+Level of All Spell/Projectile/Melee/Minion Skills`, `Flat Attack Damage (Other)`, `Attack / Cast Speed %`, `Energy Shield / Evasion / Armour %`, `Attributes (Str / Dex / Int)`, `Critical Chance / Damage Bonus`.
   - Из-за пустого ID `TradeService` не включает эти моды в live-запрос к API trade2 — цены либо занижаются, либо ищутся по неверным фильтрам! Их нужно **разбить на отдельные записи с точными `explicit.stat_*` ID** (все ID приведены в таблице раздела 3).

4. **Отсутствие слот-зависимых порогов для `+Level of Skills`:**
   - Сейчас `T1: min 4, T2: min 3, T3: min 2` едины для всех слотов.
   - Последствия: `+2 Melee Skills` на перчатках или `+2 Projectile Skills` на колчане (оба — топовые T1 S-tier моды!) получают жалкие `22 pts (T3)`, `+3 Spell Skills` на амулете (10–50+ Div!) получает только T2 (`40 pts`), а мусорный `+2 Spell Skills` на 2H Staff незаслуженно получает `22 pts`.

5. **Нет Hard-Gates (обязательных условий слота):**
   - **Boots без `Movement Speed >= 25%`:** сейчас `T1 Life + 3x T1 Res` на сапогах без MS набирает `152 pts (Grade S!)`, хотя реально стоит `< 2c`.
   - **2H Weapons с низким pDPS/eDPS:** сейчас `T1 Flat Phys + T1 Attack Speed + багнутый Armour %` дают `Grade S` на мече с `200 pDPS`!
   - **Wands / Staves / Sceptres без `+Skills`:** набирают `Grade A/B` за счёт `Spell Damage % + Mana`, хотя без `+3..+5 Skills` почти не продаются.
   - **Belts с 1 Charm Slot:** должны получать штраф (множитель `0.6x` или запрет на `Grade S`, если нет 5x T1 Life+Str+Res).

6. **Единые пороги DPS для 1H и 2H оружия (`StatMatrix.cs:209-215`):**
   - Сейчас `effPdps >= 500 || effDps >= 580` даёт `+38 pts` и для 1H, и для 2H.
   - На рынке CoW 1.0:
     - **1H Weapon:** `360+ pDPS` = A-tier (`+24`), `460+ pDPS` = S-tier (`+45`).
     - **2H Weapon (Sword/Mace/Bow/Crossbow/Talisman/Quarterstaff):** `550+ pDPS` = B/A-tier (`+20`), `700+ pDPS` = S-tier (`+42`), `850+ pDPS` = S+ (`+58`); для Ele DPS: `650+` / `800+`.

7. **Слепой бонус `extraGameT1 * 24.0` (`StatMatrix.cs:228-237`):**
   - Сейчас любой T1 мод, показанный игрой при Alt-Inspect, получает `+24 pts` и `+1 T1Count`, даже если это **T1 Light Radius, T1 Thorns, T1 Reduced Attribute Requirements, T1 Life on Kill, T1 Stun Threshold**!
   - Два мёртвых T1 + один T2 Life автоматически триггерят `HasSynergyBonus (x1.25)` и отправляют мусор в `Grade A/S`!

8. **Переоценка `Armour & Evasion %` (`weight: 42` за T1!) и `Has Charm Slots (min: 3)`:**
   - `Armour & Evasion %` оценен выше `T1 Life (32)` и `T1 Spirit (40)` — из-за этого любая средняя броня с 200% AR/EV без Life/Spirit/Res/Ele-Armour завышается.
   - `Has Charm Slots (Belt)` имеет `T1: min 3 (weight 42)`, но в Patch 1.0 пояса нативно роллят **максимум 2 слота** (`Has 2 Charm Slots`), а 3-й слот приходит отдельным модом `+1 Charm Slots` (Sevira). Нужно считать `Has 2 Charm Slots` как базу (`weight 20–24` на поясе, а `Has 1` — штраф!), а `+1 Charm Slots` / `Has 3` как S-tier (`weight 50`).

9. **Отсутствие штрафа за Split Identity (анти-синергию):**
   - Предметы со смешением несовместимых архетипов (например, `IRON RING` из лога: `Cast Speed + Flat Phys to Attacks`; или `OBLIVION BITE`: `Elemental Damage with Attacks %` на чистом Phys Greatsword без Ele DPS; или `Maximum Life` на Pure ES `Vile Robe`) сейчас просто суммируют очки, плодя ложные `Grade B/A`.

10. **Слепые зоны по CoW 1.0, Sceptres, Jewels и `highValueBases`:**
    - В матрице полностью отсутствуют: **Bloodforged-моды** (Sevira Ring Bonus, Komaki Splash/Flesh Chunks/Impaling Blade, Eldra CB Immune / Cannot be Frozen / Crit Cull / Life as Extra ES, Rithva Reservation Efficiency), **Sand Disks / Blood Pool**, **Armour applies to Elemental Damage**, **Deflection Rating**, **Gain % as Extra Ele/Chaos**, **Effect of Socketed Augment Items**, **% increased Spirit**, **Allies in Presence**, **Additional Arrows**, **Quiver Bonus**, **Time-Lost Jewel Radius / Small Passive Effect**.
    - В `TradeService.cs:MapCategoryToTradeOption` пропущены `"JEWEL"` (`"jewel"`), `"DAGGER"` (`"weapon.dagger"`), `"CLAW"` (`"weapon.claw"`).
    - В `ClipboardItemParser.cs` / `ItemParser.cs` нет парсинга свойства `Runic Ward:`.

---

## 5. Рекомендуемые изменения для `stat_matrix.json` и `config.json`

Ниже — конкретный план редизайна схемы `stat_matrix.json` (обратно-совместимый при расширении парсера `StatMatrix.cs`), разделённый на веса, новые записи, слот-множители и анти-паттерны.

### 5.1. Расширение схемы `stat_matrix.json` (рекомендуемые новые поля)
Добавить опциональные поля на уровне каждой записи `stats[]`:
- `"slots": ["BOOTS"]` — список разрешённых категорий (пусто = все). Предотвращает срабатывание модов брони на оружии и т.д.
- `"slotMultipliers": { "AMULET": 1.4, "GLOVES": 1.3, "RING": 0.0 }` — слот-специфичные множители веса.
- `"slotTiers": { "AMULET": [...], "GLOVES": [...], "TWO HAND SWORD": [...] }` — переопределение порогов тиров для слота (критично для `+Level of Skills` и `Flat Phys to Attacks`!).
- `"archetype": "attack" | "caster" | "minion" | "defense" | "utility"` — для детекции **Split Identity** (если на предмете смешаны `attack` и `caster`, применять штраф `0.70x` к меньшему архетипу и не засчитывать общую синергию `x1.25`).
- `"isDeadMod": true` (или отдельный массив `"deadModPatterns"`) — чёрный список для блокировки `extraGameT1` на мёртвых T1-статах.

### 5.2. Рекомендуемые новые и исправленные записи для `stat_matrix.json`

| Группа / Название стата | Рекомендуемый `tradeStatId` | Безопасный `regex` (с якорями) | Рекомендуемые пороги и веса | Слот-правила / Примечание |
| :--- | :--- | :--- | :--- | :--- |
| **`+Level of All Melee Skills`** | `explicit.stat_9187492` | `^\+?(\d+)\s+to\s+Level\s+of\s+all\s+Melee\s+Skills$` | **Gloves/Amulet:** T1 `>=2` (`55`), T2 `>=1` (`22`)<br>**2H Weapon:** T1 `>=5` (`58`), T2 `>=4` (`42`), T3 `>=3` (`26`)<br>**1H Weapon:** T1 `>=4` (`52`), T2 `>=3` (`36`), T3 `>=2` (`18`) | Разбить из общего `+Skills` |
| **`+Level of All Spell Skills`** | `explicit.stat_124131830` | `^\+?(\d+)\s+to\s+Level\s+of\s+all\s+Spell\s+Skills$` | **Amulet/Focus:** T1 `>=3` (`65`), T2 `>=2` (`48`), T3 `>=1` (`20`)<br>**Wand:** T1 `>=3` (`55`), T2 `>=2` (`38`)<br>**Staff:** T1 `>=4` (`58`), T2 `>=3` (`36`) | Топ-якорь кастеров |
| **`+Level of All [Fire/Cold/Light/Chaos/Phys] Spell Skills`** | Отдельные записи по ID (`591105508`, `2254480358`, `1545858329`, `4226189338`, `1600707273`) | `^\+?(\d+)\s+to\s+Level\s+of\s+all\s+Lightning\s+Spell\s+Skills$` (по элементу) | **Wand:** T1 `>=5` (`62`), T2 `>=4` (`46`), T3 `>=3` (`24`)<br>**Staff:** T1 `>=6` (`64`), T2 `>=5` (`48`), T3 `>=4` (`26`) | Позволит live-pricing по элементу! |
| **`+Level of All Projectile Skills`** | `explicit.stat_1202301673` | `^\+?(\d+)\s+to\s+Level\s+of\s+all\s+Projectile\s+Skills$` | **Amulet/Quiver:** T1 `>=2` (`55`), T2 `>=1` (`22`)<br>**Bow/Crossbow:** T1 `>=5` (`58`), T2 `>=4` (`40`), T3 `>=3` (`22`) | Критично для Quivers/Bows/Amulets |
| **`+Level of All Minion Skills`** | `explicit.stat_2162097452` | `^\+?(\d+)\s+to\s+Level\s+of\s+all\s+Minion\s+Skills$` | **Helmet/Amulet:** T1 `>=3` (`60`), T2 `>=2` (`46`)<br>**Sceptre:** T1 `>=5` (`62`), T2 `>=4` (`46`), T3 `>=3` (`24`) | С Sceptre `% Spirit` = S+ |
| **`+Level of All Attack Skills`** | `explicit.stat_3035140377` | `^\+?(\d+)\s+to\s+Level\s+of\s+all\s+Attack\s+Skills$` | **2H Sword/Mace/Bow/Xbow/Talisman:** T1 `>=5` (`58`), T2 `>=4` (`42`), T3 `>=3` (`26`)<br>**1H:** T1 `>=4` (`52`), T2 `>=3` (`36`) | Убрать начисление за `+2` на 2H |
| **`Spirit % (Sceptre)`** | `explicit.stat_3984865854` | `^(\d+)%\s+increased\s+Spirit$` | T1 `>=50` (`48`), T2 `>=38` (`32`), T3 `>=25` (`16`) | `slots: ["SCEPTRE"]` |
| **`Allies in Presence Damage %`** | `explicit.stat_1798257884` | `^Allies\s+in\s+your\s+Presence\s+deal\s+(\d+)%\s+increased\s+Damage$` | T1 `>=50` (`34`), T2 `>=35` (`22`), T3 `>=20` (`10`) | `slots: ["SCEPTRE"]` |
| **`Maximum Energy Shield % (Global)`** | **`explicit.stat_2482852589`** *(fix!)* | `^(\d+)%\s+increased\s+maximum\s+Energy\s+Shield$` | **Amulet:** T1 `>=45` (`42`), T2 `>=35` (`28`), T3 `>=25` (`14`)<br>**Jewel:** T1 `>=15` (`34`), T2 `>=11` (`22`) | `slots: ["AMULET", "JEWEL"]` |
| **`Maximum Energy Shield (Global Flat)`** | `explicit.stat_3489782002` | `^\+?(\d+)\s+to\s+maximum\s+Energy\s+Shield$` | **Amulet/Ring:** T1 `>=55` (`28`), T2 `>=40` (`18`), T3 `>=28` (`9`) | Разделить с локальным ES брони (`stat_4052037485`) |
| **`Local ES / EV / AR %`** | Отдельно: `4015621042` (ES), `2106365538` (EV), `2866361420` (AR), `2451402625` (AR+EV), `3321629045` (AR+ES), `1999113824` (EV+ES) | `^(\d+)%\s+increased\s+Energy\s+Shield$` *(строго `^` и `$`!)* | **ES %:** T1 `>=100` (`32`), T2 `>=75` (`20`)<br>**AR/EV/Hybrid %:** снизить вес до T1 `>=120` (`22`), T2 `>=85` (`13`) | `slots: [ARMOUR/SHIELD/FOCUS]`. Убирает баг `Break % Armour` и завышение AR+EV! |
| **`Armour applies to Elemental Damage %`** | `explicit.stat_3362812763` | `^(\d+)%\s+of\s+Armour\s+also\s+applies\s+to\s+Elemental\s+Damage$` | T1 `>=35` (`38`), T2 `>=25` (`24`), T3 `>=18` (`12`) | `slots: ["BODY ARMOUR", "HELMET", "BOOTS", "GLOVES", "SHIELD"]` |
| **`Deflection Rating from EV / AR %`** | `explicit.stat_3033371881` / `1752419596` | `^Gain\s+Deflection\s+Rating\s+equal\s+to\s+(\d+)%\s+of\s+(?:Evasion\s+Rating\|Armour)$` | T1 `>=22` (`32`), T2 `>=15` (`18`), T3 `>=10` (`9`) | `slots: [ARMOUR/SHIELD]` |
| **`Gain % Damage as Extra Ele/Chaos`** | Отдельно: `3015669065` (Fire), `2505884597` (Cold), `3278136794` (Light), `3398787959` (Chaos) | `^Gain\s+(\d+)%\s+of\s+Damage\s+as\s+Extra\s+(?:Fire\|Cold\|Lightning\|Chaos)\s+Damage$` | T1 `>=25` (`38`), T2 `>=18` (`24`), T3 `>=12` (`12`) | `slots: ["WAND", "STAFF", "TALISMAN", "BOW", "CROSSBOW", "SCEPTRE"]` |
| **`Effect of Socketed Augment Items %`** | `explicit.stat_2081918629` | `^(\d+)%\s+increased\s+effect\s+of\s+Socketed\s+Augment\s+Items$` | T1 `>=30` (`48`), T2 `>=20` (`32`), T3 `>=12` (`18`) | Сильный бонус при `SocketCount >= 2` |
| **`Additional Arrows (Bow)`** | `explicit.stat_3885405204` | `^Bow\s+Attacks\s+fire\s+(\d+)\s+additional\s+Arrows?$` | T1 `>=2` (`65`), T2 `>=1` (`44`) | `exactRoll: true`, `slots: ["BOW"]` |
| **`Flat Physical Damage to Attacks`** | `explicit.stat_3032590688` | `^Adds\s+(\d+)\s+to\s+(\d+)\s+Physical\s+Damage\s+to\s+Attacks$` | **Снизить порог под Phys:** T1 `>=18` (`34`), T2 `>=13` (`22`), T3 `>=9` (`11`) | `isRange: true`, `slots: ["RING", "GLOVES", "QUIVER"]` |
| **`Flat Fire / Light / Chaos to Attacks`** | `1573130764` (Fire), `1754445556` (Light), `674553446` (Chaos) | Отдельные regex по стихии | T1 `>=26` (`30`), T2 `>=18` (`18`), T3 `>=13` (`9`) | `isRange: true`, `slots: ["RING", "GLOVES", "QUIVER"]` |
| **`Attack Speed % (Local vs Global)`** | `210067635` (Local), `681332047` (Global) | `^(\d+)%\s+increased\s+Attack\s+Speed$` | **Weapon:** T1 `>=20` (`34`), T2 `>=15` (`22`), T3 `>=11` (`10`)<br>**Gloves/Quiver/Ring:** T1 `>=14` (`34`), T2 `>=10` (`20`), T3 `>=7` (`10`)<br>**Jewel:** T1 `>=5` (`26`), T2 `>=4` (`16`) | `archetype: "attack"` |
| **`Cast Speed %`** | `explicit.stat_2891184298` | `^(\d+)%\s+increased\s+Cast\s+Speed$` | **Wand/Staff:** T1 `>=24` (`34`), T2 `>=18` (`22`)<br>**Ring/Amulet/Focus/Gloves:** T1 `>=18` (`32`), T2 `>=13` (`19`)<br>**Jewel:** T1 `>=5` (`26`), T2 `>=4` (`16`) | `archetype: "caster"` |
| **`Critical Hit Chance (Local Flat)`** | `explicit.stat_518292764` | `^\+?(\d+(?:\.\d+)?)%\s+to\s+Critical\s+Hit\s+Chance$` | T1 `>=3.5` (`38`), T2 `>=2.5` (`24`), T3 `>=1.5` (`12`) | `slots: [WEAPONS]` (намного ценнее `% increased Crit Chance`!) |
| **`Critical Damage Bonus %`** | `explicit.stat_3556824919` / `2694482655` | `^\+?(\d+)%\s+(?:to\|increased)\s+Critical\s+Damage\s+Bonus` | **Weapon/Amulet/Quiver:** T1 `>=32` (`32`), T2 `>=24` (`19`)<br>**Jewel:** T1 `>=14` (`30`), T2 `>=10` (`18`) | Важнейший суффикс на Jewels в 1.0 |
| **`CoW Bloodforged — Sevira Ring Bonus`** | `explicit.stat_513747733` / `3885501357` | `^(\d+)%\s+increased\s+bonuses\s+gained\s+from\s+(?:left\|right)\s+Equipped\s+Ring$` | T1 `>=18` (`65`), T2 `>=15` (`52`) | `slots: ["BELT"]` (мгновенный S-tier!) |
| **`CoW Bloodforged — Unscalable Chase`** | `stat_876831634` (Cannot be Frozen), `1658498488` (CB Immune), `2996445420` (Crit Cull), `3675300253` (Splash), `1549421412` (Flesh Chunks), `2092597503` (Vampiric Sand Disks), `4084872391` (Blood Pool), `1094683419` (Blood Ground) | Булевы/фиксированные regex (в `StatMatrix.cs` добавить поддержку `isBoolean: true`, без числа в regex!) | `weight: 42–55` (на 2H Swords `Sand Disks / Blood Pool / Flesh Chunks` только при `pDPS >= 480`!) | Сейчас `StatMatrix.cs:157` требует `\d+` в группе 1 и **пропускает все безчисловые Bloodforged/Sand Disk моды!** |
| **`CoW Bloodforged — Life as Extra ES / Reservation Eff / EV->Ele`** | `1228337241` (`Life->ES`), `2587176568` (`Res Eff`), `2733471571` (`EV->Ele`) | Соответствующие точные regex | `Life->ES >=8%` (`48`), `Res Eff >=8%` (`48`), `EV->Ele >=12%` (`38`) | Премиум-суффиксы Chest/Ring |
| **`Jewel — Quiver Bonus / Time-Lost Radius / Small Passive Effect`** | `1200678966`, `3891355829\|2`, `1060572482` | `^(\d+)%\s+increased\s+Bonuses\s+gained\s+from\s+Equipped\s+Quiver$` и др. | `Large Radius`: `55`, `Medium Radius`: `32`, `Small Passive Effect >=20%`: `48`, `Quiver Bonus >=12%`: `36` | `slots: ["JEWEL"]` |
| **`Belt Charm Slots` (перекалибровка 1.0)** | `explicit.stat_2582079000` (`Has #`), `explicit.stat_554899692` (`+# Global`) | `^Has\s+(\d+)\s+Charm\s+Slots?$` / `^\+(\d+)\s+Charm\s+Slots?$` | `Has 3` / `+1 Global` = `52` (S-tier!); `Has 2` = `22` (норма пояса); `Has 1` = штраф `-20`! | Соответствует капу 2 базовых + 1 Sevira в Patch 1.0 |

### 5.3. Слот-гейты и анти-паттерны (рекомендуемые правила для `StatMatrix.cs`)
1. **Boots Movement Speed Gate:** если `Category == "BOOTS"` и `Movement Speed < 25%`, обрезать итог: `TotalScore = Math.Min(TotalScore, 45)` и запрещать `Grade S / A` (максимум `B`, а при `MS == 0%` — `JUNK`, кроме Bloodforged `Cannot be Frozen` + 3x T1).
2. **Weapon DPS / Caster Gate:**
   - Для **Attack 2H Weapons** (`TWO HAND SWORD`, `TWO HAND MACE`, `TWO HAND AXE`, `BOW`, `CROSSBOW`, `TALISMAN`, `QUARTERSTAFF`): если `effPdps < 450 && effDps < 520`, **запретить `Grade S/A`** (кроме чистых Magic/Fractured крафт-баз с T1 `% Phys`). Перекалибровать бонус: `>= 700 pDPS / >= 800 DPS` -> `+44 (T1)`, `>= 550 pDPS / >= 650 DPS` -> `+22 (T2)`.
   - Для **Attack 1H Weapons** (`ONE HAND SWORD/MACE/AXE`, `SPEAR`, `DAGGER`, `CLAW`): `>= 450 pDPS / >= 520 DPS` -> `+44 (T1)`, `>= 350 pDPS / >= 420 DPS` -> `+22 (T2)`.
   - Для **Caster Weapons** (`WAND`, `STAFF`, `SCEPTRE`): если нет `+Level of Skills` (минимум `+3` на Wand/Sceptre, `+4` на Staff), ограничить оценку (`TotalScore *= 0.55`, запрет на `Grade S`).
3. **Ring Anti-Noise Gate (фикс `BEHEMOTH BAND`):**
   - На `RING` одиночный слабый Flat Damage (`< T2`) + Life + 2 средних резиста больше не должен давать `Grade S`. Повысить порог синергии колец: бонус `x1.25` давать только если есть **(2+ T1/T2 Flat Attack)** ИЛИ **(Cast Speed + Mana/Mana Regen)** ИЛИ **(T1 Life/ES + PseudoEleRes >= 95% + Chaos Res/Rarity T1)**.
4. **Amulet Anchor Gate:**
   - На `AMULET` без якорного мода (`+Skills`, `Spirit >= 35`, `Max ES % >= 35`, `% Attributes`, `Bloodforged`) применять множитель `0.65x`, чтобы обычные `Life + Res` амулеты не завышались до `Grade A/S`.
5. **Split-Identity Penalty:**
   - Если на одном предмете (`RING`, `AMULET`, `GLOVES`, `WEAPON`) одновременно присутствуют скоренные моды `attack` (Flat to Attacks, Attack Speed, Phys %, WED) и `caster` (Cast Speed, Spell Damage, +Spell Skills), **не включать `HasSynergyBonus`** и умножать вклад меньшей группы на `0.35x`.
6. **Безопасный `extraGameT1` (только не-Dead моды):**
   - Вместо слепого `extraGameT1 * 24.0` начислять бонус **только на `JEWEL`** (где много специфичных модов) либо **исключать строки**, совпадающие с Dead-листом (`Light Radius`, `Thorns`, `Reduced Attribute Requirements`, `Stun Threshold`, `Stun Buildup`, `Life per Enemy Killed`, `Mana per Enemy Killed`, `Life Regeneration`, `Break .* Armour`, `Accuracy Rating` соло). Снизить вес неизвестного `extraGameT1` с `24` до `12`.
7. **Отдельный расчёт порогов `effDef` по слотам и базе:**
   - Вместо общего `effDef >= 2200` (который работает только на нагрудниках!) ввести слот-пороги Q20:
     - **Body Armour:** `ES >= 750` (`+40`), `ES >= 550` (`+22`); `AR/EV >= 2200` (`+28`), `>= 1600` (`+14`).
     - **Helmet:** `ES >= 400` (`+38`), `>= 300` (`+20`); `AR/EV >= 800` (`+18`).
     - **Focus / Shield:** `Focus ES >= 300` (`+36`); `Shield AR >= 900` или `ES >= 300` (`+24`).
     - **Boots / Gloves:** `ES >= 220` (`+24`).

### 5.4. Рекомендуемое обновление `config.json` -> `crafting.highValueBases`
Текущие 8 баз (`Stellar Amulet`, `Solar Amulet`, `Gold Amulet`, `Breach Ring`, `Amethyst Ring`, `Prismatic Ring`, `Pearl Ring`, `Heavy Belt`) следует расширить под актуальные базы `Conquerors of Wraeclast` (`iLvl 81–82+`):
- **Кольца / Амулеты / Пояса:** добавить `Refined Breach Ring`, `Dusk Ring`, `Tenebrous Ring`, `Dusk Amulet`, `Tenebrous Amulet`, `Lunar Amulet`, `Ornate Belt`, `Utility Belt`, `Fine Belt`.
- **Оружие (CoW Meta):** `Greatsword`, `Tyrant Blade`, `Vampiric Longsword`, `Balanced Longsword` (Master at Arms), `Magi Talisman`, `Jade Talisman`, `Thunder Talisman`, `Ashbark Talisman` (Druid), `Gemini Bow`, `Bombard Crossbow`.
- **Броня (ES / Boots / Helm):** `Vile Robe`, `Altar Robe`, `Kamasan Tiara`, `Ancestral Tiara`, `Sekhema Sandals`, `Spired Greathelm`.
- **Самоцветы:** `Time-Lost Ruby`, `Time-Lost Emerald`, `Time-Lost Sapphire`.

---

## 6. Чек-лист приоритетов при последующей реализации в коде

1. **P0 (немедленно убирает главные ложные срабатывания):**
   - Добавить якоря `^...$` в regex `stat_matrix.json` (фикс бага `Break 73% increased Armour` на мечах).
   - Исправить `explicit.stat_4015621042` -> `explicit.stat_2482852589` для `% increased maximum Energy Shield` и разбить записи с пустыми `tradeStatId`.
   - Ввести Boots MS Gate (`< 25% MS`), Weapon 1H/2H DPS Gate, Belt 2-Charm Gate и фильтр Dead-модов для `extraGameT1`.
2. **P1 (резко повышает точность выявления 1–50+ Div предметов CoW 1.0):**
   - Добавить слот-зависимые тиры `slotTiers` для `+Level of Skills` (Gloves `+2 Melee`, Amulet `+2/+3`, Quiver `+2 Proj`, Wand `+4/+5`, Staff `+5/+7`, Sceptre `+4/+5`).
   - Добавить поддержку безчисловых (`isBoolean`) модов для **Bloodforged** (`Cannot be Frozen`, `Corrupted Blood Immune`, `Crit Culling`, `Splash`, `Flesh Chunks`, `Vampiric Sand Disks`, `Blood Pool`) и числовых **Sevira Ring Bonus / Ele Armour / Deflection / Gain Extra / Socketed Augment Effect / Sceptre `% Spirit`**.
   - Добавить Split-Identity штраф (`attack` vs `caster`) и маппинг `"JEWEL"` / `"DAGGER"` / `"CLAW"` в `TradeService.MapCategoryToTradeOption`.
3. **P2 (углублённая калибровка):**
   - Добавить парсинг `Runic Ward:` в `ItemParser` / `ClipboardItemParser` (с учётом штрафа к базовым защитам на Runeforged).
   - Обновить `config.json` -> `crafting.highValueBases` под `iLvl 81–82+` базы CoW 1.0.
