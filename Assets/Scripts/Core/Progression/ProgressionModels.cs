using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FE.Core.Config;

namespace FE.Core
{
    public struct StatBlock9Runtime
    {
        public int Hp;
        public int Patk;
        public int Matk;
        public int Pdef;
        public int Mdef;
        public int Spd;
        public int Dex;
        public int Lck;
        public int Build;

        public const int MaxHpCap = 99;
        public const int MaxBuildCap = 25;
        public const int MaxOtherCap = 50;

        public static StatBlock9Runtime FromConfig(StatBlock9 cfg)
        {
            if (cfg == null)
            {
                return default;
            }

            return new StatBlock9Runtime
            {
                Hp = cfg.Hp,
                Patk = cfg.Patk,
                Matk = cfg.Matk,
                Pdef = cfg.Pdef,
                Mdef = cfg.Mdef,
                Spd = cfg.Spd,
                Dex = cfg.Dex,
                Lck = cfg.Lck,
                Build = cfg.Build
            };
        }

        public static StatBlock9Runtime Subtract(StatBlock9Runtime a, StatBlock9Runtime b)
        {
            return new StatBlock9Runtime
            {
                Hp = a.Hp - b.Hp,
                Patk = a.Patk - b.Patk,
                Matk = a.Matk - b.Matk,
                Pdef = a.Pdef - b.Pdef,
                Mdef = a.Mdef - b.Mdef,
                Spd = a.Spd - b.Spd,
                Dex = a.Dex - b.Dex,
                Lck = a.Lck - b.Lck,
                Build = a.Build - b.Build
            };
        }

        public static StatBlock9Runtime AddClamped(StatBlock9Runtime a, StatBlock9Runtime delta)
        {
            return new StatBlock9Runtime
            {
                Hp = Math.Max(1, Math.Min(MaxHpCap, a.Hp + delta.Hp)),
                Patk = Math.Max(0, Math.Min(MaxOtherCap, a.Patk + delta.Patk)),
                Matk = Math.Max(0, Math.Min(MaxOtherCap, a.Matk + delta.Matk)),
                Pdef = Math.Max(0, Math.Min(MaxOtherCap, a.Pdef + delta.Pdef)),
                Mdef = Math.Max(0, Math.Min(MaxOtherCap, a.Mdef + delta.Mdef)),
                Spd = Math.Max(0, Math.Min(MaxOtherCap, a.Spd + delta.Spd)),
                Dex = Math.Max(0, Math.Min(MaxOtherCap, a.Dex + delta.Dex)),
                Lck = Math.Max(0, Math.Min(MaxOtherCap, a.Lck + delta.Lck)),
                Build = Math.Max(0, Math.Min(MaxBuildCap, a.Build + delta.Build))
            };
        }

        public UnitStats ToUnitStats()
        {
            return UnitStats.Create(
                maxHP: Math.Max(1, Hp),
                patk: Math.Max(0, Patk),
                phyDef: Math.Max(0, Pdef),
                matk: Math.Max(0, Matk),
                magicDef: Math.Max(0, Mdef),
                speed: Math.Max(0, Spd),
                dexterity: Math.Max(0, Dex),
                luck: Math.Max(0, Lck),
                build: Math.Max(0, Build));
        }

        public int TotalSum()
        {
            return Hp + Patk + Matk + Pdef + Mdef + Spd + Dex + Lck + Build;
        }
    }

    public sealed class LevelUpResult
    {
        public int OldLevel { get; }
        public int NewLevel { get; }
        public StatBlock9Runtime Gains { get; }
        public IReadOnlyList<int> NewlyUnlockedPersonalPassiveIds { get; }

        public LevelUpResult(
            int oldLevel,
            int newLevel,
            StatBlock9Runtime gains,
            IList<int> newlyUnlockedPersonalPassiveIds)
        {
            OldLevel = oldLevel;
            NewLevel = newLevel;
            Gains = gains;
            NewlyUnlockedPersonalPassiveIds = new ReadOnlyCollection<int>(
                newlyUnlockedPersonalPassiveIds ?? Array.Empty<int>());
        }
    }

    public sealed class ClassMasteryGainResult
    {
        public int ClassId { get; }
        public int NewMasteryExp { get; }
        public int RequiredExp { get; }
        public bool NewlyMastered { get; }
        public int UnlockedPassiveId { get; }

        public ClassMasteryGainResult(
            int classId,
            int newMasteryExp,
            int requiredExp,
            bool newlyMastered,
            int unlockedPassiveId)
        {
            ClassId = classId;
            NewMasteryExp = newMasteryExp;
            RequiredExp = requiredExp;
            NewlyMastered = newlyMastered;
            UnlockedPassiveId = unlockedPassiveId;
        }
    }

    public sealed class ReclassCheckResult
    {
        public bool CanReclass { get; }
        public bool IsSameClass { get; }
        public bool MeetsLevel { get; }
        public bool MeetsProficiencies { get; }
        public bool HasSeal { get; }
        public IReadOnlyList<WeaponCategoryCfg> MissingProficiencies { get; }
        public int RequiredSealItemId { get; }
        public StatBlock9Runtime StatDelta { get; }
        public string BlockingReason { get; }

        public ReclassCheckResult(
            bool canReclass,
            bool isSameClass,
            bool meetsLevel,
            bool meetsProficiencies,
            bool hasSeal,
            IList<WeaponCategoryCfg> missingProficiencies,
            int requiredSealItemId,
            StatBlock9Runtime statDelta,
            string blockingReason)
        {
            CanReclass = canReclass;
            IsSameClass = isSameClass;
            MeetsLevel = meetsLevel;
            MeetsProficiencies = meetsProficiencies;
            HasSeal = hasSeal;
            MissingProficiencies = new ReadOnlyCollection<WeaponCategoryCfg>(
                missingProficiencies ?? Array.Empty<WeaponCategoryCfg>());
            RequiredSealItemId = requiredSealItemId;
            StatDelta = statDelta;
            BlockingReason = blockingReason ?? string.Empty;
        }
    }

    public sealed class ConvoyInventory
    {
        private readonly Dictionary<int, int> weaponCounts = new Dictionary<int, int>();
        private readonly Dictionary<int, int> itemCounts = new Dictionary<int, int>();

        // Unspecified copies (including old saves) use MaxUses when withdrawn.
        private readonly Dictionary<int, Queue<int>> storedUses = new();

        internal IEnumerable<int> GetStoredUses(int id) =>
            storedUses.TryGetValue(id, out var uses) ? uses : Array.Empty<int>();

        internal void StoreItem(ConsumableBackpackEntry item)
        {
            AddItem(item.ItemId);
            if (item.ItemId <= 0 || item.RemainingUses <= 0) return;
            if (!storedUses.TryGetValue(item.ItemId, out var uses))
                storedUses.Add(item.ItemId, uses = new Queue<int>());
            uses.Enqueue(item.RemainingUses);
        }

        internal bool CanAddWeapon(int id, int quantity = 1) =>
            id > 0 && quantity > 0 && (long)GetWeaponCount(id) + quantity <= int.MaxValue;

        internal bool CanAddItem(int id, int quantity = 1) =>
            id > 0 && quantity > 0 && (long)GetItemCount(id) + quantity <= int.MaxValue;

        public void AddWeapon(int weaponId, int qty = 1)
        {
            if (weaponId <= 0 || qty <= 0)
            {
                return;
            }

            if (!CanAddWeapon(weaponId, qty)) throw new OverflowException("运输队武器数量超出上限。");
            weaponCounts[weaponId] = GetWeaponCount(weaponId) + qty;
        }

        public bool TryTakeWeapon(int weaponId) => TryTakeWeapon(weaponId, 1);

        internal bool TryTakeWeapon(int weaponId, int quantity)
        {
            if (quantity <= 0 || !weaponCounts.TryGetValue(weaponId, out int cur) || cur < quantity)
            {
                return false;
            }

            if (cur == quantity)
            {
                weaponCounts.Remove(weaponId);
            }
            else
            {
                weaponCounts[weaponId] = cur - quantity;
            }

            return true;
        }

        public int GetWeaponCount(int weaponId)
        {
            return weaponCounts.TryGetValue(weaponId, out int cur) ? cur : 0;
        }

        public void AddItem(int itemId, int qty = 1)
        {
            if (itemId <= 0 || qty <= 0)
            {
                return;
            }

            if (!CanAddItem(itemId, qty)) throw new OverflowException("运输队道具数量超出上限。");
            itemCounts[itemId] = GetItemCount(itemId) + qty;
        }

        public bool TryTakeItem(int itemId) => TryTakeItem(itemId, out _);

        // Explicit charges are FIFO. Copies without a charge record are always full.
        internal SortedDictionary<int, int> GetItemStacks(int itemId, int maxUses)
        {
            var stacks = new SortedDictionary<int, int>();
            int full = GetItemCount(itemId);
            foreach (int uses in GetStoredUses(itemId))
            {
                if (uses >= maxUses) continue;
                stacks.TryGetValue(uses, out int count);
                stacks[uses] = count + 1;
                full--;
            }
            if (full > 0) stacks[maxUses] = full;
            return stacks;
        }

        internal bool TryTakeItemStack(int itemId, int maxUses, int remainingUses, int quantity)
        {
            int total = GetItemCount(itemId);
            if (quantity <= 0 || quantity > total) return false;

            int needed = quantity;
            var kept = new Queue<int>();
            int implicitFull = total;
            foreach (int uses in GetStoredUses(itemId))
            {
                implicitFull--;
                if (needed > 0 && Math.Min(uses, maxUses) == remainingUses) needed--;
                else kept.Enqueue(uses);
            }
            if (needed > 0 && (remainingUses != maxUses || needed > implicitFull)) return false;

            if (kept.Count == 0) storedUses.Remove(itemId);
            else storedUses[itemId] = kept;
            if (total == quantity) itemCounts.Remove(itemId);
            else itemCounts[itemId] = total - quantity;
            return true;
        }

        internal bool TryTakeItem(int itemId, out int? remainingUses)
        {
            remainingUses = null;
            if (!itemCounts.TryGetValue(itemId, out int cur) || cur <= 0)
            {
                return false;
            }

            if (storedUses.TryGetValue(itemId, out var uses))
            {
                remainingUses = uses.Dequeue();
                if (uses.Count == 0) storedUses.Remove(itemId);
            }

            if (cur == 1)
            {
                itemCounts.Remove(itemId);
            }
            else
            {
                itemCounts[itemId] = cur - 1;
            }

            return true;
        }

        public int GetItemCount(int itemId)
        {
            return itemCounts.TryGetValue(itemId, out int cur) ? cur : 0;
        }

        public List<KeyValuePair<int, int>> GetWeaponEntries()
        {
            var list = new List<KeyValuePair<int, int>>(weaponCounts);
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }

        public List<KeyValuePair<int, int>> GetItemEntries()
        {
            var list = new List<KeyValuePair<int, int>>(itemCounts);
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }

        public static ConvoyInventory CreateDefaultTestConvoy()
        {
            var c = new ConvoyInventory();
            c.AddWeapon(1001, 2); // 铁剑
            c.AddWeapon(1002, 2); // 铁枪
            c.AddWeapon(1003, 1); // 铁弓
            c.AddWeapon(1004, 1); // 火焰魔导书
            c.AddWeapon(1005, 1); // 猎手轻弩
            c.AddWeapon(1006, 2); // 铁斧
            c.AddWeapon(1010, 1); // 斩枪剑
            c.AddWeapon(1098, 1); // 魔导火枪 (Prf 1001)
            c.AddWeapon(1099, 1); // 王家圣剑 (Prf 1001)

            c.AddItem(1, 3);   // 伤药
            c.AddItem(101, 2); // 进阶大师证
            c.AddItem(102, 1); // 弓术教材
            c.AddItem(103, 1); // 斧术教材
            c.AddItem(104, 1); // 魔导教材
            c.AddItem(201, 2); // 安神药膏
            return c;
        }
    }

    public readonly struct ConsumableBackpackEntry
    {
        public int ItemId { get; }
        public int RemainingUses { get; }

        public ConsumableBackpackEntry(int itemId, int remainingUses)
        {
            ItemId = itemId;
            RemainingUses = Math.Max(0, remainingUses);
        }
    }

    public readonly struct BattleUnitProgressionSnapshot
    {
        public int Level { get; }
        public UnitStats BaseStats { get; }
        public int CurrentExp { get; }
        public StatBlock9Runtime GrowthAccumulators { get; }
        public int ClassMasteryExp { get; }
        public bool ClassMastered { get; }
        public int ChipExpGrantedPool { get; }
        public int SupportExpEarnedThisBattle { get; }
        public int BattleExpEarnedTotal { get; }
        public int BattleLevelsGained { get; }
        public int BattleMasteryEarnedTotal { get; }
        public int BattleKillsCount { get; }
        public int NewlyUnlockedMasteryPassiveId { get; }

        public BattleUnitProgressionSnapshot(
            int level,
            UnitStats baseStats,
            int currentExp,
            StatBlock9Runtime growthAccumulators,
            int classMasteryExp,
            bool classMastered,
            int chipExpGrantedPool,
            int supportExpEarnedThisBattle,
            int battleExpEarnedTotal,
            int battleLevelsGained,
            int battleMasteryEarnedTotal,
            int battleKillsCount,
            int newlyUnlockedMasteryPassiveId)
        {
            Level = level;
            BaseStats = baseStats;
            CurrentExp = currentExp;
            GrowthAccumulators = growthAccumulators;
            ClassMasteryExp = classMasteryExp;
            ClassMastered = classMastered;
            ChipExpGrantedPool = chipExpGrantedPool;
            SupportExpEarnedThisBattle = supportExpEarnedThisBattle;
            BattleExpEarnedTotal = battleExpEarnedTotal;
            BattleLevelsGained = battleLevelsGained;
            BattleMasteryEarnedTotal = battleMasteryEarnedTotal;
            BattleKillsCount = battleKillsCount;
            NewlyUnlockedMasteryPassiveId = newlyUnlockedMasteryPassiveId;
        }
    }

    public sealed class BattleProgressionGainEvent
    {
        public UnitId UnitId { get; }
        public string UnitName { get; }
        public int OldLevel { get; }
        public int NewLevel { get; }
        public int OldExp { get; }
        public int NewExp { get; }
        public int ExpGained { get; }
        public int MasteryGained { get; }
        public int NewMasteryExp { get; }
        public int RequiredMasteryExp { get; }
        public bool NewlyMasteredClass { get; }
        public int UnlockedMasteryPassiveId { get; }
        public IReadOnlyList<LevelUpResult> LevelUps { get; }
        public bool HasLevelUp => LevelUps.Count > 0;

        public BattleProgressionGainEvent(
            UnitId unitId,
            string unitName,
            int oldLevel,
            int newLevel,
            int oldExp,
            int newExp,
            int expGained,
            int masteryGained,
            int newMasteryExp,
            int requiredMasteryExp,
            bool newlyMasteredClass,
            int unlockedMasteryPassiveId,
            IList<LevelUpResult> levelUps)
        {
            UnitId = unitId;
            UnitName = unitName ?? string.Empty;
            OldLevel = oldLevel;
            NewLevel = newLevel;
            OldExp = oldExp;
            NewExp = newExp;
            ExpGained = expGained;
            MasteryGained = masteryGained;
            NewMasteryExp = newMasteryExp;
            RequiredMasteryExp = requiredMasteryExp;
            NewlyMasteredClass = newlyMasteredClass;
            UnlockedMasteryPassiveId = unlockedMasteryPassiveId;
            LevelUps = new ReadOnlyCollection<LevelUpResult>(
                levelUps ?? Array.Empty<LevelUpResult>());
        }
    }
}
