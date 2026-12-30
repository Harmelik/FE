using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FE.Core.Config;

namespace FE.Core
{
    /// <summary>
    /// Live campaign progression state for a single playable character:
    /// - Engage-exact Fixed Growth accumulators (seeded from personal growth rates)
    /// - Scheme C binary weapon proficiencies & symmetrical reclassing
    /// - Class mastery progress & cross-class equippable mastery passives
    /// - 5-slot backpack (weapons + battle consumables)
    /// - Trauma state (Scheme B)
    /// </summary>
    public sealed class CharacterProgressionState
    {
        private readonly HashSet<WeaponCategoryCfg> unlockedProficiencies = new HashSet<WeaponCategoryCfg>();
        private readonly Dictionary<int, int> classMasteryExp = new Dictionary<int, int>();
        private readonly HashSet<int> masteredClassIds = new HashSet<int>();
        private readonly List<int> unlockedMasteryPassiveIds = new List<int>();
        private readonly List<int> weaponIds = new List<int>();
        private readonly List<ConsumableBackpackEntry> consumables = new List<ConsumableBackpackEntry>();
        private readonly List<int> consumableItemIds = new List<int>();
        private readonly List<int> equippedCrossClassPassiveIds = new List<int>();

        public int CharacterId { get; }
        public int Level { get; private set; }
        public int CurrentExp { get; private set; }
        public int CurrentClassId { get; private set; }
        public StatBlock9Runtime CurrentStats { get; private set; }
        public StatBlock9Runtime GrowthAccumulators { get; private set; }
        public bool HasTrauma { get; private set; }

        public IReadOnlyCollection<WeaponCategoryCfg> UnlockedProficiencies => unlockedProficiencies;
        public IReadOnlyList<int> UnlockedMasteryPassiveIds => new ReadOnlyCollection<int>(unlockedMasteryPassiveIds);
        public IReadOnlyList<int> WeaponIds => new ReadOnlyCollection<int>(weaponIds);
        public IReadOnlyList<ConsumableBackpackEntry> Consumables => new ReadOnlyCollection<ConsumableBackpackEntry>(consumables);
        public IReadOnlyList<int> ConsumableItemIds => new ReadOnlyCollection<int>(consumableItemIds);
        public IReadOnlyList<int> EquippedCrossClassPassiveIds => new ReadOnlyCollection<int>(equippedCrossClassPassiveIds);
        public int TotalInventoryCount => weaponIds.Count + consumables.Count;
        // Deployment and saves preserve weapon order. A carried, unusable weapon
        // may precede the first legal main hand.
        public int EquippedWeaponIndex => weaponIds.FindIndex(CanEquipWeaponId);

        internal bool CanEquipWeaponId(int id) =>
            Config.Config.Weapon.TryGet(id, out var weapon) && CanEquipWeapon(weapon, out _);

        public CharacterProgressionState(CharacterConfig cfg)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            CharacterId = cfg.Id;
            Level = Math.Max(1, cfg.InitLevel);
            CurrentClassId = cfg.InitClassId;
            CurrentStats = StatBlock9Runtime.FromConfig(cfg.BaseStats);

            // Exact Fire Emblem Engage Fixed Growths initialization:
            // initial accumulator equals the character's personal growth rate.
            GrowthAccumulators = StatBlock9Runtime.FromConfig(cfg.GrowthRates);

            if (cfg.InnateProfs != null)
            {
                for (int i = 0; i < cfg.InnateProfs.Count; i++)
                {
                    unlockedProficiencies.Add(cfg.InnateProfs[i]);
                }
            }

            if (cfg.InitWeaponIds != null)
            {
                for (int i = 0; i < cfg.InitWeaponIds.Count && TotalInventoryCount < BattleUnit.MaxInventoryCapacity; i++)
                {
                    if (cfg.InitWeaponIds[i] > 0)
                    {
                        weaponIds.Add(cfg.InitWeaponIds[i]);
                    }
                }
            }

            if (cfg.InitItemIds != null)
            {
                for (int i = 0; i < cfg.InitItemIds.Count && TotalInventoryCount < BattleUnit.MaxInventoryCapacity; i++)
                {
                    if (FE.Core.Config.Config.Item.TryGet(cfg.InitItemIds[i], out ItemConfig item) && item.UsableInBattle)
                    {
                        consumables.Add(new ConsumableBackpackEntry(item.Id, Math.Max(1, item.MaxUses)));
                        consumableItemIds.Add(item.Id);
                    }
                }
            }
        }

        public int GetClassMasteryExp(int classId)
        {
            return classMasteryExp.TryGetValue(classId, out int exp) ? exp : 0;
        }

        public bool IsClassMastered(int classId)
        {
            return masteredClassIds.Contains(classId);
        }

        public IReadOnlyCollection<int> MasteredClassIds => masteredClassIds;

        public IReadOnlyDictionary<int, int> ClassMasteryExpMap => classMasteryExp;

        public int AddExp(int amount, out List<LevelUpResult> levelUps)
        {
            levelUps = new List<LevelUpResult>();
            if (amount <= 0)
            {
                return CurrentExp;
            }

            int total = CurrentExp + amount;
            while (total >= 100)
            {
                total -= 100;
                levelUps.Add(ApplyFixedLevelUp());
            }

            CurrentExp = total;
            return CurrentExp;
        }

        public void SyncFromBattleUnit(BattleUnit unit)
        {
            if (unit == null)
            {
                return;
            }

            Level = Math.Max(1, unit.Level);
            CurrentExp = Math.Max(0, Math.Min(99, unit.CurrentExp));
            CurrentStats = new StatBlock9Runtime
            {
                Hp = Math.Max(1, unit.BaseStats.MaxHP),
                Patk = Math.Max(0, unit.BaseStats.PAtk),
                Matk = Math.Max(0, unit.BaseStats.MAtk),
                Pdef = Math.Max(0, unit.BaseStats.PhyDef),
                Mdef = Math.Max(0, unit.BaseStats.MagicDef),
                Spd = Math.Max(0, unit.BaseStats.Speed),
                Dex = Math.Max(0, unit.BaseStats.Dexterity),
                Lck = Math.Max(0, unit.BaseStats.Luck),
                Build = Math.Max(0, unit.BaseStats.Build)
            };
            GrowthAccumulators = unit.GrowthAccumulators;

            if (unit.ClassConfigId > 0)
            {
                classMasteryExp[unit.ClassConfigId] = Math.Max(0, unit.ClassMasteryExp);
                if (unit.ClassMastered)
                {
                    masteredClassIds.Add(unit.ClassConfigId);
                    if (unit.NewlyUnlockedMasteryPassiveId > 0 && !unlockedMasteryPassiveIds.Contains(unit.NewlyUnlockedMasteryPassiveId))
                    {
                        unlockedMasteryPassiveIds.Add(unit.NewlyUnlockedMasteryPassiveId);
                    }
                    else if (FE.Core.Config.Config.Class.TryGet(unit.ClassConfigId, out ClassConfig cls) &&
                             cls.MasteryPassiveId.HasValue && cls.MasteryPassiveId.Value > 0 &&
                             !unlockedMasteryPassiveIds.Contains(cls.MasteryPassiveId.Value))
                    {
                        unlockedMasteryPassiveIds.Add(cls.MasteryPassiveId.Value);
                    }
                }
            }

            // Persist traded weapons if all weapons in the unit's inventory carry Luban ConfigWeaponId
            bool allWeaponsTracked = true;
            var syncedWeapons = new List<int>();
            for (int i = 0; i < unit.Inventory.Count; i++)
            {
                InventoryItemEntry entry = unit.Inventory[i];
                if (entry.Kind != BattleItemKind.Weapon || entry.Weapon == null)
                {
                    continue;
                }

                if (entry.Weapon.ConfigWeaponId <= 0)
                {
                    allWeaponsTracked = false;
                    break;
                }

                syncedWeapons.Add(entry.Weapon.ConfigWeaponId);
            }

            if (allWeaponsTracked)
            {
                weaponIds.Clear();
                weaponIds.AddRange(syncedWeapons);
            }

            // Persist exact remaining consumable charges (1.3B strict consumption rule)
            consumables.Clear();
            consumableItemIds.Clear();
            for (int i = 0; i < unit.Inventory.Count; i++)
            {
                InventoryItemEntry entry = unit.Inventory[i];
                if (entry.Kind != BattleItemKind.Consumable || entry.Consumable == null || entry.RemainingUses <= 0)
                {
                    continue;
                }

                int cfgId = entry.Consumable.ConfigItemId;
                if (cfgId <= 0)
                {
                    continue;
                }

                consumables.Add(new ConsumableBackpackEntry(cfgId, entry.RemainingUses));
                consumableItemIds.Add(cfgId);
            }
        }

        public void RestoreFromSaveData(
            int level,
            int currentExp,
            int currentClassId,
            StatBlock9Runtime currentStats,
            StatBlock9Runtime growthAccumulators,
            bool hasTrauma,
            IEnumerable<WeaponCategoryCfg> profs,
            IDictionary<int, int> masteryExpMap,
            IEnumerable<int> masteredClasses,
            IEnumerable<int> unlockedPassives,
            IEnumerable<int> equippedPassives,
            IEnumerable<int> weapons,
            IEnumerable<ConsumableBackpackEntry> savedConsumables)
        {
            Level = Math.Max(1, level);
            CurrentExp = Math.Max(0, Math.Min(99, currentExp));
            CurrentClassId = currentClassId;
            CurrentStats = currentStats;
            GrowthAccumulators = growthAccumulators;
            HasTrauma = hasTrauma;

            unlockedProficiencies.Clear();
            if (profs != null)
            {
                foreach (WeaponCategoryCfg p in profs)
                    if (Enum.IsDefined(typeof(WeaponCategoryCfg), p) && !IsForbiddenProficiency(p))
                        unlockedProficiencies.Add(p);
            }

            classMasteryExp.Clear();
            if (masteryExpMap != null)
            {
                foreach (KeyValuePair<int, int> kv in masteryExpMap) classMasteryExp[kv.Key] = Math.Max(0, kv.Value);
            }

            masteredClassIds.Clear();
            if (masteredClasses != null)
            {
                foreach (int cid in masteredClasses) masteredClassIds.Add(cid);
            }

            unlockedMasteryPassiveIds.Clear();
            if (unlockedPassives != null)
            {
                foreach (int pid in unlockedPassives)
                {
                    if (pid > 0 && !unlockedMasteryPassiveIds.Contains(pid)) unlockedMasteryPassiveIds.Add(pid);
                }
            }

            equippedCrossClassPassiveIds.Clear();
            if (equippedPassives != null)
            {
                foreach (int pid in equippedPassives)
                {
                    if (pid > 0 && !equippedCrossClassPassiveIds.Contains(pid)) equippedCrossClassPassiveIds.Add(pid);
                }
            }

            weaponIds.Clear();
            if (weapons != null)
            {
                foreach (int wid in weapons)
                {
                    if (wid > 0) weaponIds.Add(wid);
                }
            }

            consumables.Clear();
            consumableItemIds.Clear();
            if (savedConsumables != null)
            {
                foreach (ConsumableBackpackEntry c in savedConsumables)
                {
                    if (c.ItemId > 0 && c.RemainingUses > 0)
                    {
                        consumables.Add(c);
                        consumableItemIds.Add(c.ItemId);
                    }
                }
            }
        }

        public bool HasProficiency(WeaponCategoryCfg cat)
        {
            return unlockedProficiencies.Contains(cat);
        }

        public bool IsForbiddenProficiency(WeaponCategoryCfg cat)
        {
            if (!FE.Core.Config.Config.Character.TryGet(CharacterId, out CharacterConfig ch) || ch.ForbiddenProfs == null)
            {
                return false;
            }

            for (int i = 0; i < ch.ForbiddenProfs.Count; i++)
            {
                if (ch.ForbiddenProfs[i] == cat)
                {
                    return true;
                }
            }

            return false;
        }

        public void SetTrauma(bool hasTrauma)
        {
            HasTrauma = hasTrauma;
        }

        /// <summary>
        /// Applies one deterministic Fire Emblem Engage-style Fixed Growth level-up.
        /// No artificial minimum floor is forced; 0-gain levels are mathematically possible and naturally repaid later.
        /// </summary>
        public LevelUpResult ApplyFixedLevelUp()
        {
            if (!FE.Core.Config.Config.Character.TryGet(CharacterId, out CharacterConfig ch))
            {
                return new LevelUpResult(Level, Level, default, Array.Empty<int>());
            }

            FE.Core.Config.Config.Class.TryGet(CurrentClassId, out ClassConfig cls);
            StatBlock9Runtime personalGrowth = StatBlock9Runtime.FromConfig(ch.GrowthRates);
            StatBlock9Runtime classGrowth = cls != null ? StatBlock9Runtime.FromConfig(cls.GrowthBonus) : default;

            int oldLevel = Level;
            Level++;

            StatBlock9Runtime stats = CurrentStats;
            StatBlock9Runtime acc = GrowthAccumulators;
            StatBlock9Runtime gains = default;

            StepStat(ref stats.Hp, ref acc.Hp, personalGrowth.Hp + classGrowth.Hp, StatBlock9Runtime.MaxHpCap, out gains.Hp);
            StepStat(ref stats.Patk, ref acc.Patk, personalGrowth.Patk + classGrowth.Patk, StatBlock9Runtime.MaxOtherCap, out gains.Patk);
            StepStat(ref stats.Matk, ref acc.Matk, personalGrowth.Matk + classGrowth.Matk, StatBlock9Runtime.MaxOtherCap, out gains.Matk);
            StepStat(ref stats.Pdef, ref acc.Pdef, personalGrowth.Pdef + classGrowth.Pdef, StatBlock9Runtime.MaxOtherCap, out gains.Pdef);
            StepStat(ref stats.Mdef, ref acc.Mdef, personalGrowth.Mdef + classGrowth.Mdef, StatBlock9Runtime.MaxOtherCap, out gains.Mdef);
            StepStat(ref stats.Spd, ref acc.Spd, personalGrowth.Spd + classGrowth.Spd, StatBlock9Runtime.MaxOtherCap, out gains.Spd);
            StepStat(ref stats.Dex, ref acc.Dex, personalGrowth.Dex + classGrowth.Dex, StatBlock9Runtime.MaxOtherCap, out gains.Dex);
            StepStat(ref stats.Lck, ref acc.Lck, personalGrowth.Lck + classGrowth.Lck, StatBlock9Runtime.MaxOtherCap, out gains.Lck);
            StepStat(ref stats.Build, ref acc.Build, personalGrowth.Build + classGrowth.Build, StatBlock9Runtime.MaxBuildCap, out gains.Build);

            CurrentStats = stats;
            GrowthAccumulators = acc;

            var newlyUnlocked = new List<int>();
            if (ch.PersonalPassives != null)
            {
                for (int i = 0; i < ch.PersonalPassives.Count; i++)
                {
                    LevelPassiveUnlock unlock = ch.PersonalPassives[i];
                    if (unlock.Level > oldLevel && unlock.Level <= Level && unlock.PassiveId > 0)
                    {
                        newlyUnlocked.Add(unlock.PassiveId);
                    }
                }
            }

            return new LevelUpResult(oldLevel, Level, gains, newlyUnlocked);
        }

        private static void StepStat(ref int stat, ref int accumulator, int combinedGrowth, int cap, out int gain)
        {
            int g = Math.Max(0, combinedGrowth);
            if (stat >= cap)
            {
                // Overflow growth at stat cap is discarded (Engage rule).
                accumulator = Math.Min(99, accumulator);
                gain = 0;
                return;
            }

            accumulator += g;
            int rawGain = accumulator / 100;
            accumulator %= 100;

            int actualGain = Math.Min(rawGain, cap - stat);
            stat += actualGain;
            gain = actualGain;
        }

        public ClassMasteryGainResult AddClassMasteryExp(int amount)
        {
            if (amount <= 0 || !FE.Core.Config.Config.Class.TryGet(CurrentClassId, out ClassConfig cls))
            {
                return new ClassMasteryGainResult(CurrentClassId, GetClassMasteryExp(CurrentClassId), 0, false, 0);
            }

            int req = Math.Max(0, cls.MasteryReqExp);
            int nextExp = Math.Min(req > 0 ? req : int.MaxValue, GetClassMasteryExp(CurrentClassId) + amount);
            classMasteryExp[CurrentClassId] = nextExp;

            bool newlyMastered = false;
            int unlockedPassiveId = 0;
            if (req > 0 && nextExp >= req && masteredClassIds.Add(CurrentClassId))
            {
                newlyMastered = true;
                if (cls.MasteryPassiveId.HasValue && cls.MasteryPassiveId.Value > 0)
                {
                    unlockedPassiveId = cls.MasteryPassiveId.Value;
                    if (!unlockedMasteryPassiveIds.Contains(unlockedPassiveId))
                    {
                        unlockedMasteryPassiveIds.Add(unlockedPassiveId);
                    }
                }
            }

            return new ClassMasteryGainResult(CurrentClassId, nextExp, req, newlyMastered, unlockedPassiveId);
        }

        public bool TryLearnProficiencyFromManual(int manualItemId, ConvoyInventory convoy, out string feedback)
        {
            feedback = string.Empty;
            if (convoy == null || !FE.Core.Config.Config.Item.TryGet(manualItemId, out ItemConfig item))
            {
                feedback = "未找到教材道具。";
                return false;
            }

            if (item.ItemType != ItemType.ProfManual || string.IsNullOrWhiteSpace(item.StrParam))
            {
                feedback = "该道具不是武器资质教材。";
                return false;
            }

            if (!Enum.TryParse(item.StrParam.Trim(), ignoreCase: true, out WeaponCategoryCfg cat))
            {
                feedback = $"无法识别的武器类别：{item.StrParam}。";
                return false;
            }

            if (HasProficiency(cat))
            {
                feedback = $"已掌握该武器资质。";
                return false;
            }

            if (IsForbiddenProficiency(cat))
            {
                feedback = "该角色禁修此武器资质，无法使用教材。";
                return false;
            }

            if (!convoy.TryTakeItem(manualItemId))
            {
                feedback = $"运输队中缺少《{item.Name}》。";
                return false;
            }

            unlockedProficiencies.Add(cat);
            feedback = $"已使用《{item.Name}》解锁新武器资质！";
            return true;
        }

        public ReclassCheckResult EvaluateReclass(int targetClassId, ConvoyInventory convoy) =>
            EvaluateReclass(targetClassId, convoy, out _);

        private ReclassCheckResult EvaluateReclass(int targetClassId, ConvoyInventory convoy, out int replacement)
        {
            replacement = 0;
            if (!FE.Core.Config.Config.Class.TryGet(targetClassId, out ClassConfig targetCls))
            {
                return new ReclassCheckResult(false, false, false, false, false, Array.Empty<WeaponCategoryCfg>(), 0, default, "目标职业不存在。");
            }

            FE.Core.Config.Config.Class.TryGet(CurrentClassId, out ClassConfig oldCls);
            StatBlock9Runtime statDelta = oldCls != null
                ? StatBlock9Runtime.Subtract(StatBlock9Runtime.FromConfig(targetCls.BaseStats), StatBlock9Runtime.FromConfig(oldCls.BaseStats))
                : default;

            if (targetClassId == CurrentClassId)
            {
                return new ReclassCheckResult(false, true, true, true, true, Array.Empty<WeaponCategoryCfg>(), 0, default, "当前已处于该职业。");
            }

            bool meetsLevel = Level >= targetCls.ReqLevel;
            var missingProfs = new List<WeaponCategoryCfg>();
            if (targetCls.ReqProfs != null)
            {
                for (int i = 0; i < targetCls.ReqProfs.Count; i++)
                {
                    WeaponCategoryCfg p = targetCls.ReqProfs[i];
                    if (!HasProficiency(p))
                    {
                        missingProfs.Add(p);
                    }
                }
            }

            bool meetsProfs = missingProfs.Count == 0 && targetCls.EquippableWeapons != null &&
                targetCls.EquippableWeapons.Exists(p => HasProficiency(p) && !IsForbiddenProficiency(p));
            int sealId = targetCls.ReqSealItemId.HasValue ? targetCls.ReqSealItemId.Value : 0;
            bool hasSeal = sealId <= 0 || (convoy != null && convoy.GetItemCount(sealId) > 0);

            string reason = string.Empty;
            if (!meetsLevel) reason = $"需要等级 ≥ {targetCls.ReqLevel}";
            else if (!meetsProfs) reason = "缺少所需武器资质";
            else if (!hasSeal) reason = "运输队缺少所需转职证";
            else reason = CheckReclassInventory(targetCls, convoy, out replacement);

            return new ReclassCheckResult(
                reason.Length == 0,
                false,
                meetsLevel,
                meetsProfs,
                hasSeal,
                missingProfs,
                sealId,
                statDelta,
                reason);
        }

        private string CheckReclassInventory(ClassConfig target, ConvoyInventory convoy, out int replacement)
        {
            replacement = 0;
            var returns = new Dictionary<int, int>();
            bool armed = false;
            int retained = TotalInventoryCount;
            foreach (int id in weaponIds)
            {
                if (!Config.Config.Weapon.TryGet(id, out var weapon)) continue;
                if (CanEquipWeapon(weapon, target, out _))
                {
                    armed = true;
                    continue;
                }

                returns.TryGetValue(id, out int count);
                if (convoy == null || !convoy.CanAddWeapon(id, count + 1))
                    return $"运输队无法收回《{weapon.Name}》。";
                returns[id] = count + 1;
                retained--;
            }

            if (armed) return string.Empty;
            if (retained >= BattleUnit.MaxInventoryCapacity) return "背包已满，无法配发主手武器。";
            if (convoy != null)
            {
                foreach (var pair in convoy.GetWeaponEntries())
                {
                    if (pair.Value > 0 && Config.Config.Weapon.TryGet(pair.Key, out var weapon) &&
                        CanEquipWeapon(weapon, target, out _))
                    {
                        replacement = pair.Key;
                        return string.Empty;
                    }
                }
            }
            return "背包和运输队均无转职后可装备的武器。";
        }

        public bool TryReclassTo(int targetClassId, ConvoyInventory convoy, out string feedback)
        {
            ReclassCheckResult check = EvaluateReclass(targetClassId, convoy, out int replacement);
            if (!check.CanReclass)
            {
                feedback = check.BlockingReason;
                return false;
            }

            if (check.RequiredSealItemId > 0 && convoy != null && !convoy.TryTakeItem(check.RequiredSealItemId))
            {
                feedback = "运输队缺少所需转职证。";
                return false;
            }

            ClassConfig targetCls = FE.Core.Config.Config.Class.Get(targetClassId);
            CurrentClassId = targetClassId;
            CurrentStats = StatBlock9Runtime.AddClamped(CurrentStats, check.StatDelta);

            // Unequip any cross-class passive that duplicates the new class's innate passives.
            if (targetCls.InnatePassiveIds != null)
            {
                for (int i = equippedCrossClassPassiveIds.Count - 1; i >= 0; i--)
                {
                    if (targetCls.InnatePassiveIds.Contains(equippedCrossClassPassiveIds[i]))
                    {
                        equippedCrossClassPassiveIds.RemoveAt(i);
                    }
                }
            }

            // Return newly unequippable weapons back to Convoy cleanly.
            int returnedCount = 0;
            for (int i = weaponIds.Count - 1; i >= 0; i--)
            {
                if (FE.Core.Config.Config.Weapon.TryGet(weaponIds[i], out WeaponConfig wCfg) && !CanEquipWeapon(wCfg, out _))
                {
                    convoy.AddWeapon(wCfg.Id);
                    weaponIds.RemoveAt(i);
                    returnedCount++;
                }
            }

            if (replacement > 0)
            {
                convoy.TryTakeWeapon(replacement);
                weaponIds.Add(replacement);
            }

            feedback = returnedCount > 0
                ? $"已转职为「{targetCls.Name}」（{returnedCount} 件不适配武器已存入运输队）。"
                : $"已转职为「{targetCls.Name}」。";
            return true;
        }

        public bool CanEquipWeapon(WeaponConfig weapon, out string reason)
        {
            Config.Config.Class.TryGet(CurrentClassId, out var cls);
            return CanEquipWeapon(weapon, cls, out reason);
        }

        public bool CanEquipWeapon(WeaponConfig weapon, ClassConfig cls, out string reason)
        {
            reason = string.Empty;
            if (weapon == null)
            {
                reason = "武器不存在";
                return false;
            }

            if (weapon.ExclusiveCharacterIds != null &&
                weapon.ExclusiveCharacterIds.Count > 0 &&
                !weapon.ExclusiveCharacterIds.Contains(CharacterId))
            {
                reason = "专属限定";
                return false;
            }

            if (cls?.EquippableWeapons == null ||
                !cls.EquippableWeapons.Contains(weapon.Category))
            {
                reason = "职业不可用";
                return false;
            }

            if (!HasProficiency(weapon.Category) || IsForbiddenProficiency(weapon.Category))
            {
                reason = "缺少武器资质";
                return false;
            }

            return true;
        }

        internal void AddPurchasedWeapon(int weaponId, bool equip)
        {
            if (equip) weaponIds.Insert(0, weaponId);
            else weaponIds.Add(weaponId);
        }

        internal void AddPurchasedItem(ItemConfig item)
        {
            consumables.Add(new ConsumableBackpackEntry(item.Id, Math.Max(1, item.MaxUses)));
            consumableItemIds.Add(item.Id);
        }

        internal void RemoveWeaponAt(int index)
        {
            bool equipped = index == EquippedWeaponIndex;
            weaponIds.RemoveAt(index);
            if (equipped) TryPromoteWeaponToPrimary(EquippedWeaponIndex);
        }

        internal void RemoveItemAt(int index)
        {
            consumables.RemoveAt(index);
            consumableItemIds.RemoveAt(index);
        }

        public bool TryEquipWeaponFromConvoy(int weaponId, ConvoyInventory convoy, out string feedback)
        {
            if (convoy == null || !FE.Core.Config.Config.Weapon.TryGet(weaponId, out WeaponConfig weapon))
            {
                feedback = "武器不存在。";
                return false;
            }

            if (TotalInventoryCount >= BattleUnit.MaxInventoryCapacity)
            {
                feedback = $"背包已满（上限 {BattleUnit.MaxInventoryCapacity} 格）。";
                return false;
            }

            if (!CanEquipWeapon(weapon, out string reason))
            {
                feedback = $"无法装备《{weapon.Name}》：{reason}。";
                return false;
            }

            if (!convoy.TryTakeWeapon(weaponId))
            {
                feedback = $"运输队中没有《{weapon.Name}》。";
                return false;
            }

            weaponIds.Add(weaponId);
            feedback = $"已装备《{weapon.Name}》。";
            return true;
        }

        public bool TryStoreWeaponToConvoy(int weaponSlotIndex, ConvoyInventory convoy, out string feedback)
        {
            if (convoy == null || weaponSlotIndex < 0 || weaponSlotIndex >= weaponIds.Count)
            {
                feedback = "无效的武器槽位。";
                return false;
            }

            // An already unarmed legacy bag must still be able to free a slot for a legal weapon.
            if (weaponSlotIndex == EquippedWeaponIndex && weaponIds.FindIndex(weaponSlotIndex + 1, CanEquipWeaponId) < 0)
            {
                feedback = "角色至少需保留 1 件可装备武器。";
                return false;
            }

            int id = weaponIds[weaponSlotIndex];
            if (!convoy.CanAddWeapon(id))
            {
                feedback = "运输队中该武器数量已达上限。";
                return false;
            }
            convoy.AddWeapon(id);
            RemoveWeaponAt(weaponSlotIndex);
            feedback = FE.Core.Config.Config.Weapon.TryGet(id, out WeaponConfig w)
                ? $"已将《{w.Name}》存入运输队。"
                : "已存入运输队。";
            return true;
        }

        public bool TryPromoteWeaponToPrimary(int weaponSlotIndex)
        {
            if (weaponSlotIndex <= 0 || weaponSlotIndex >= weaponIds.Count ||
                !FE.Core.Config.Config.Weapon.TryGet(weaponIds[weaponSlotIndex], out var weapon) ||
                !CanEquipWeapon(weapon, out _))
            {
                return false;
            }

            int id = weaponIds[weaponSlotIndex];
            weaponIds.RemoveAt(weaponSlotIndex);
            weaponIds.Insert(0, id);
            return true;
        }

        public bool TryTakeConsumableFromConvoy(int itemId, ConvoyInventory convoy, out string feedback)
        {
            if (convoy == null || !FE.Core.Config.Config.Item.TryGet(itemId, out ItemConfig item))
            {
                feedback = "道具不存在。";
                return false;
            }

            if (!item.UsableInBattle)
            {
                feedback = $"《{item.Name}》仅可在战前整备中使用。";
                return false;
            }

            if (TotalInventoryCount >= BattleUnit.MaxInventoryCapacity)
            {
                feedback = $"背包已满（上限 {BattleUnit.MaxInventoryCapacity} 格）。";
                return false;
            }

            if (!convoy.TryTakeItem(itemId, out int? remainingUses))
            {
                feedback = $"运输队中没有《{item.Name}》。";
                return false;
            }

            int maxUses = Math.Max(1, item.MaxUses);
            consumables.Add(new ConsumableBackpackEntry(itemId, Math.Min(remainingUses ?? maxUses, maxUses)));
            consumableItemIds.Add(itemId);
            feedback = $"已携带《{item.Name}》。";
            return true;
        }

        public bool TryStoreConsumableToConvoy(int consumableIndex, ConvoyInventory convoy, out string feedback)
        {
            if (convoy == null || consumableIndex < 0 || consumableIndex >= consumables.Count)
            {
                feedback = "无效的道具槽位。";
                return false;
            }

            int id = consumables[consumableIndex].ItemId;
            if (!convoy.CanAddItem(id))
            {
                feedback = "运输队中该道具数量已达上限。";
                return false;
            }
            convoy.StoreItem(consumables[consumableIndex]);
            RemoveItemAt(consumableIndex);
            feedback = FE.Core.Config.Config.Item.TryGet(id, out ItemConfig it)
                ? $"已将《{it.Name}》存入运输队。"
                : "已存入运输队。";
            return true;
        }

        public bool TryToggleCrossClassPassive(int passiveId, out string feedback)
        {
            if (equippedCrossClassPassiveIds.Contains(passiveId))
            {
                equippedCrossClassPassiveIds.Remove(passiveId);
                feedback = "已卸下跨职业特技。";
                return true;
            }

            if (!unlockedMasteryPassiveIds.Contains(passiveId))
            {
                feedback = "尚未精通对应职业，无法装备该特技。";
                return false;
            }

            if (FE.Core.Config.Config.Class.TryGet(CurrentClassId, out ClassConfig cls) &&
                cls.InnatePassiveIds != null &&
                cls.InnatePassiveIds.Contains(passiveId))
            {
                feedback = "当前职业已自带该特性，无需重复装备。";
                return false;
            }

            int maxSlots = FE.Core.Config.Config.IsLoaded && FE.Core.Config.Config.GlobalConst != null
                ? FE.Core.Config.Config.GlobalConst.MaxCrossClassPassives
                : BattleUnit.DefaultMaxEquippedPassives;
            if (equippedCrossClassPassiveIds.Count >= maxSlots)
            {
                feedback = $"跨职业特技槽已满（上限 {maxSlots} 个）。";
                return false;
            }

            equippedCrossClassPassiveIds.Add(passiveId);
            feedback = "已装备跨职业精通特技。";
            return true;
        }

        public bool TryCureTraumaWithItem(int itemId, ConvoyInventory convoy, out string feedback)
        {
            if (!HasTrauma)
            {
                feedback = "该角色当前没有创伤状态。";
                return false;
            }

            if (convoy == null || !FE.Core.Config.Config.Item.TryGet(itemId, out ItemConfig item) || item.ItemType != ItemType.TraumaCure)
            {
                feedback = "不是有效的创伤治愈道具。";
                return false;
            }

            if (!convoy.TryTakeItem(itemId))
            {
                feedback = $"运输队缺少《{item.Name}》。";
                return false;
            }

            HasTrauma = false;
            feedback = $"已使用《{item.Name}》治愈创伤！";
            return true;
        }

        public List<int> GetUnlockedPersonalPassiveIds()
        {
            var result = new List<int>();
            if (FE.Core.Config.Config.Character.TryGet(CharacterId, out CharacterConfig ch) && ch.PersonalPassives != null)
            {
                for (int i = 0; i < ch.PersonalPassives.Count; i++)
                {
                    LevelPassiveUnlock unlock = ch.PersonalPassives[i];
                    if (unlock.Level <= Level && unlock.PassiveId > 0 && !result.Contains(unlock.PassiveId))
                    {
                        result.Add(unlock.PassiveId);
                    }
                }
            }

            return result;
        }

        public LubanUnitDeployment ToDeployment(GridCoord grid, bool isCommander)
        {
            WeaponCategory mask = WeaponCategory.None;
            foreach (var proficiency in unlockedProficiencies)
                mask |= LubanBattleFactory.ToCoreWeaponCategory(proficiency);
            return new LubanUnitDeployment(
                CharacterId,
                grid,
                classIdOverride: CurrentClassId,
                levelOverride: Level,
                isBoss: false,
                isCommander: isCommander,
                weaponIdsOverride: new List<int>(weaponIds),
                itemIdsOverride: new List<int>(consumableItemIds),
                equippedPassiveIds: new List<int>(equippedCrossClassPassiveIds),
                statsOverride: CurrentStats.ToUnitStats(),
                hasTrauma: HasTrauma,
                currentExp: CurrentExp,
                growthAccumulators: GrowthAccumulators,
                classMasteryExp: GetClassMasteryExp(CurrentClassId),
                classMastered: IsClassMastered(CurrentClassId),
                consumableEntries: new List<ConsumableBackpackEntry>(consumables),
                weaponProficiencies: mask);
        }
    }
}
