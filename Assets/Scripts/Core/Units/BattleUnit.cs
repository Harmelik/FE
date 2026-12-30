
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct TimedValue
    {
        public int Amount { get; }
        public int RemainingTurns { get; }

        public TimedValue(int amount, int remainingTurns)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(amount),
                    amount,
                    "Timed amount cannot be negative.");
            }

            if (remainingTurns < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(remainingTurns),
                    remainingTurns,
                    "Timed remaining turns must be positive.");
            }

            Amount = amount;
            RemainingTurns = remainingTurns;
        }
    }

    /// <summary>
    /// 保存单位身份、阵营和基础属性。
    /// 保存当前 HP、当前格子和是否已行动。
    /// 提供受伤、移动、标记已行动和回合重置等最小行为。
    /// 判断单位是否存活、是否可以行动。
    /// </summary>
    public class BattleUnit
    {
        public const int MaxInventoryCapacity = 5;
        public const int DefaultMaxEquippedPassives = 2;

        public UnitId Id { get; }
        public Faction Fac { get; }
        public string DisplayName { get; }
        public int Level { get; private set; }
        public UnitClassProfile UnitClass { get; }
        public WeaponProfile EquippedWeapon { get; private set; }
        public UnitStats BaseStats { get; private set; }

        // Live campaign progression state (enabled for player units spawned from Luban or initialized explicitly)
        public bool HasBattleProgression { get; private set; }
        public int CharacterConfigId { get; internal set; }
        public int ClassConfigId { get; internal set; }
        public int CurrentExp { get; private set; }
        public StatBlock9Runtime GrowthAccumulators { get; private set; }
        public int ClassMasteryExp { get; private set; }
        public bool ClassMastered { get; private set; }
        public int ChipExpGrantedPool { get; private set; }
        public int SupportExpEarnedThisBattle { get; private set; }
        public int BattleExpEarnedTotal { get; private set; }
        public int BattleLevelsGained { get; private set; }
        public int BattleMasteryEarnedTotal { get; private set; }
        public int BattleKillsCount { get; private set; }
        public int NewlyUnlockedMasteryPassiveId { get; private set; }
        public int Movement => IsRooted || HasCommittedMovement ? 0 : Math.Max(0, UnitClass.Movement + TurnMovementBonus);
        public MovementType MovementType => UnitClass.MovementType;
        public int AttackPower =>
            (EquippedWeapon.DamageType == DamageType.Magical
                ? BaseStats.MAtk
                : BaseStats.PAtk) +
            EquippedWeapon.Might;

        public int GetAttackPower(TerrainProfile terrain, WeaponProfile weaponOverride = null)
        {
            WeaponProfile weapon = weaponOverride ?? EquippedWeapon;
            int allStats = GetStatusSum(UnitStatusType.AllStatsDelta);
            int baseAttack = weapon.DamageType == DamageType.Magical
                ? BaseStats.MAtk + GetStatusSum(UnitStatusType.MAtkDelta)
                : BaseStats.PAtk + GetStatusSum(UnitStatusType.PAtkDelta);
            return Math.Max(
                0,
                baseAttack +
                allStats +
                weapon.Might +
                (terrain?.GetAttackBonus(weapon.DamageType) ?? 0));
        }

        public int GetEffectiveDefense(DamageType incomingDamageType, TerrainProfile terrain = null)
        {
            int allStats = GetStatusSum(UnitStatusType.AllStatsDelta);
            int baseDefense = incomingDamageType == DamageType.Magical
                ? BaseStats.MagicDef + GetStatusSum(UnitStatusType.MagicDefDelta)
                : BaseStats.PhyDef + GetStatusSum(UnitStatusType.PhyDefDelta);
            return Math.Max(
                0,
                baseDefense +
                allStats +
                (terrain?.GetDefenseBonus(incomingDamageType) ?? 0));
        }

        /// <summary>
        /// Attack Speed = Speed - max(0, Weapon.Weight - Stats.Build) + AllStatsDelta + AttackSpeedBonus.
        /// </summary>
        public int AttackSpeed => GetAttackSpeed();

        public int GetAttackSpeed(WeaponProfile weaponOverride = null)
        {
            WeaponProfile weapon = weaponOverride ?? EquippedWeapon;
            int weightPenalty = weapon != null
                ? Math.Max(0, weapon.Weight - BaseStats.Build)
                : 0;
            return Math.Max(
                0,
                BaseStats.Speed -
                weightPenalty +
                GetStatusSum(UnitStatusType.AllStatsDelta) +
                GetStatusSum(UnitStatusType.AttackSpeedBonus));
        }

        public int GetPanelHit(WeaponProfile weaponOverride = null)
        {
            WeaponProfile weapon = weaponOverride ?? EquippedWeapon;
            int allStats = GetStatusSum(UnitStatusType.AllStatsDelta);
            if (!BaseStats.UsesAttributeCombatFormulas)
            {
                return Math.Max(0, BaseStats.Hit + weapon.Hit + allStats);
            }

            int statHit = weapon.DamageType == DamageType.Magical
                ? (BaseStats.Dexterity + BaseStats.Luck) / 2
                : BaseStats.Dexterity;
            return Math.Max(0, weapon.Hit + statHit + allStats);
        }

        public int GetPanelAvoid(
            DamageType incomingDamageType,
            TerrainProfile terrain = null,
            WeaponProfile weaponOverride = null)
        {
            WeaponProfile weapon = weaponOverride ?? EquippedWeapon;
            int terrainAvoid = terrain?.GetAvoidBonus(incomingDamageType) ?? 0;
            int allStats = GetStatusSum(UnitStatusType.AllStatsDelta);
            if (!BaseStats.UsesAttributeCombatFormulas)
            {
                return Math.Max(0, BaseStats.Avoid + allStats + weapon.Avoid + terrainAvoid);
            }

            int statAvoid = incomingDamageType == DamageType.Magical
                ? (BaseStats.Speed + BaseStats.Luck) / 2 + allStats
                : GetAttackSpeed(weapon);
            return Math.Max(0, statAvoid + weapon.Avoid + terrainAvoid);
        }

        public int GetPanelCrit(WeaponProfile weaponOverride = null)
        {
            WeaponProfile weapon = weaponOverride ?? EquippedWeapon;
            int allStats = GetStatusSum(UnitStatusType.AllStatsDelta);
            if (!BaseStats.UsesAttributeCombatFormulas)
            {
                return Math.Max(0, weapon.Crit + allStats);
            }

            return Math.Max(0, weapon.Crit + (BaseStats.Dexterity + BaseStats.Luck) / 2 + allStats);
        }

        public int GetCritAvoid()
        {
            int allStats = GetStatusSum(UnitStatusType.AllStatsDelta);
            return BaseStats.UsesAttributeCombatFormulas
                ? Math.Max(0, BaseStats.Luck + allStats)
                : Math.Max(0, allStats);
        }

        private readonly List<UnitStatusInstance> statuses = new();
        private readonly ReadOnlyCollection<UnitStatusInstance> statusesView;
        private readonly List<InventoryItemEntry> inventory = new();
        private readonly ReadOnlyCollection<InventoryItemEntry> inventoryView;

        public IReadOnlyList<UnitStatusInstance> Statuses => statusesView;
        public IReadOnlyList<InventoryItemEntry> Inventory => inventoryView;
        public int EquippedWeaponIndex { get; private set; }
        public int CurHP { get; private set; }
        public bool IsRooted => HasStatus(UnitStatusType.Rooted);
        public bool IsBroken => HasStatus(UnitStatusType.Broken);
        public bool IsImmuneToBreak =>
            (UnitClass != null && UnitClass.ImmuneToBreak) ||
            PassiveRuleEvaluator.HasBreakImmunity(this);
        public IReadOnlyList<int> PersonalPassiveIds { get; }
        public IReadOnlyList<int> ClassPassiveIds => UnitClass?.ClassPassiveIds ?? Array.Empty<int>();
        public IReadOnlyList<int> EquippedPassiveIds { get; }
        public IReadOnlyList<int> AllPassiveIds { get; }
        public int Shield => GetStatusSum(UnitStatusType.Shield);
        public int TurnMovementBonus => GetStatusSum(UnitStatusType.MovementDelta);
        public GridCoord CurGrid { get; private set; }
        public bool HasActed { get; private set; }
        public bool HasCommittedMovement { get; internal set; }
        public bool IsBoss { get; }
        public bool IsCommander { get; }
        public EnemyAiProfile AiProfile { get; private set; }
        public bool IsAiAggroActivated { get; internal set; }
        public bool IsInRecoveryMode { get; private set; }
        public int HealAllyAmount => AiProfile.HealAllyPower + BaseStats.MAtk / 2;
        public bool IsEscaped { get; internal set; }
        public bool WasAbandonedOnEscape { get; internal set; }
        public bool IsOnBoard => !IsDead && !IsEscaped;
        public bool CanAct => !HasActed && IsOnBoard;
        public bool IsDead => CurHP <= 0;

        public IReadOnlyList<int> StolenChestIds { get; private set; } = Array.Empty<int>();
        internal int? StolenChestId => StolenChestIds.Count == 0 ? null : StolenChestIds[0];
        private BattleContext lootContext;

        // Only a carrier needs a death callback. Rebind it on restore, including for rebuilt waves.
        internal void SetStolenChest(BattleContext context, int? id)
        {
            lootContext = id.HasValue ? context : null;
            StolenChestIds = id.HasValue ? Array.AsReadOnly(new[] { id.Value }) : Array.Empty<int>();
        }

        public BattleUnit(
            UnitId id,
            Faction fac,
            string displayName,
            int level,
            UnitClassProfile unitClass,
            WeaponProfile equippedWeapon,
            UnitStats stats,
            GridCoord curGrid,
            bool isBoss = false,
            IReadOnlyList<InventoryItemEntry> initialInventory = null,
            bool isCommander = false,
            IReadOnlyList<int> personalPassiveIds = null,
            IReadOnlyList<int> equippedPassiveIds = null,
            EnemyAiProfile aiProfile = null)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException(
                    "Unit display name cannot be empty.",
                    nameof(displayName));
            }

            if (level <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(level),
                    level,
                    "Unit level must be greater than zero.");
            }

            if (unitClass == null)
            {
                throw new ArgumentNullException(nameof(unitClass));
            }

            if (equippedWeapon == null)
            {
                throw new ArgumentNullException(nameof(equippedWeapon));
            }

            if (!unitClass.CanEquip(equippedWeapon.Category))
            {
                throw new ArgumentException(
                    $"Class {unitClass.DisplayName} cannot equip " +
                    $"{equippedWeapon.DisplayName}.");
            }

            Id = id;
            Fac = fac;
            DisplayName = displayName;
            Level = level;
            UnitClass = unitClass;
            EquippedWeapon = equippedWeapon;
            BaseStats = stats;
            CurHP = stats.MaxHP;
            CurGrid = curGrid;
            HasActed = false;
            IsBoss = isBoss;
            IsCommander = isCommander && fac == Faction.Player;
            AiProfile = aiProfile ?? EnemyAiProfile.Default;
            IsAiAggroActivated = fac == Faction.Enemy && AiProfile.MovePolicy == EnemyAiMovePolicy.Aggressive;
            PersonalPassiveIds = SanitizePassiveIds(personalPassiveIds);
            EquippedPassiveIds = SanitizePassiveIds(equippedPassiveIds);
            AllPassiveIds = BuildAllPassiveIds(PersonalPassiveIds, ClassPassiveIds, EquippedPassiveIds);

            statusesView = new ReadOnlyCollection<UnitStatusInstance>(statuses);
            inventoryView = new ReadOnlyCollection<InventoryItemEntry>(inventory);
            InitializeInventory(equippedWeapon, initialInventory);
        }

        /// <summary>
        /// Compatibility constructor for focused tests that do not exercise
        /// class or weapon data. Gameplay setup uses the full constructor.
        /// </summary>
        public BattleUnit(
            UnitId id,
            Faction fac,
            string displayName,
            UnitStats stats,
            GridCoord curGrid,
            bool isBoss = false,
            bool isCommander = false,
            EnemyAiProfile aiProfile = null)
            : this(
                id,
                fac,
                displayName,
                1,
                new UnitClassProfile(
                    "TestClass",
                    WeaponCategory.Sword,
                    stats.Movement),
                new WeaponProfile(
                    "TestWeapon",
                    WeaponCategory.Sword,
                    DamageType.Physical,
                    0,
                    0,
                    0,
                    stats.MinAttackRange,
                    stats.MaxAttackRange),
                stats,
                curGrid,
                isBoss,
                null,
                isCommander,
                aiProfile: aiProfile)
        {
        }

        public int ApplyDamage(int amount)
        {
            ApplyDamageDetailed(amount, out int hpDamage, out _);
            return hpDamage;
        }

        public int Heal(int amount)
        {
            if (!IsOnBoard || amount <= 0)
            {
                return 0;
            }

            int oldHp = CurHP;
            CurHP = Math.Min(BaseStats.MaxHP, CurHP + amount);
            UpdateRecoveryMode();
            return CurHP - oldHp;
        }

        private void UpdateRecoveryMode()
        {
            int threshold = AiProfile.RecoveryThresholdPercent;
            if (Fac != Faction.Enemy || threshold == 0 || IsDead || CurHP * 100L >= BaseStats.MaxHP * 80L)
            {
                IsInRecoveryMode = false;
            }
            else if (CurHP * 100L <= BaseStats.MaxHP * (long)threshold)
            {
                IsInRecoveryMode = true;
            }
        }

        public bool CanEquipWeapon(WeaponProfile weapon)
        {
            return weapon != null &&
                   UnitClass != null &&
                   UnitClass.CanEquip(weapon.Category) &&
                   (!weapon.IsPersonal || !Config.Config.Weapon.TryGet(weapon.ConfigWeaponId, out var config) ||
                    config.ExclusiveCharacterIds.Contains(CharacterConfigId));
        }

        public bool CanEquipInventorySlot(int slotIndex)
        {
            return IsOnBoard &&
                   slotIndex >= 0 &&
                   slotIndex < inventory.Count &&
                   inventory[slotIndex].Kind == BattleItemKind.Weapon &&
                   CanEquipWeapon(inventory[slotIndex].Weapon);
        }

        public bool CanSwapInventorySlotWith(BattleUnit partner, int mySlot, int partnerSlot, out string reason)
        {
            reason = string.Empty;
            if (partner == null || partner.Id == Id || !IsOnBoard || !partner.IsOnBoard)
            {
                reason = "无法与该目标交换物品。";
                return false;
            }

            if (mySlot < 0 || mySlot >= MaxInventoryCapacity || partnerSlot < 0 || partnerSlot >= MaxInventoryCapacity)
            {
                reason = "无效的背包槽位。";
                return false;
            }

            bool hasMyItem = mySlot < inventory.Count;
            bool hasPartnerItem = partnerSlot < partner.inventory.Count;
            if (!hasMyItem && !hasPartnerItem)
            {
                reason = "两个槽位均为空。";
                return false;
            }

            if (hasMyItem && inventory[mySlot].Kind == BattleItemKind.Weapon && inventory[mySlot].Weapon != null && inventory[mySlot].Weapon.IsPersonal)
            {
                reason = $"「{inventory[mySlot].Weapon.DisplayName}」为专属武器，不可交换。";
                return false;
            }

            if (hasPartnerItem && partner.inventory[partnerSlot].Kind == BattleItemKind.Weapon && partner.inventory[partnerSlot].Weapon != null && partner.inventory[partnerSlot].Weapon.IsPersonal)
            {
                reason = $"「{partner.inventory[partnerSlot].Weapon.DisplayName}」为专属武器，不可交换。";
                return false;
            }

            // Simulate post-swap inventories to guarantee each unit retains >= 1 equippable weapon
            var mySim = new List<InventoryItemEntry>(inventory);
            var partnerSim = new List<InventoryItemEntry>(partner.inventory);
            ApplySlotSwap(mySim, partnerSim, mySlot, partnerSlot);

            if (!HasAnyEquippableWeapon(mySim))
            {
                reason = $"{DisplayName}至少需保留 1 把可装备武器。";
                return false;
            }

            if (!partner.HasAnyEquippableWeapon(partnerSim))
            {
                reason = $"{partner.DisplayName}至少需保留 1 把可装备武器。";
                return false;
            }

            return true;
        }

        public bool TrySwapInventorySlotWith(BattleUnit partner, int mySlot, int partnerSlot, out string reason)
        {
            if (!CanSwapInventorySlotWith(partner, mySlot, partnerSlot, out reason))
            {
                return false;
            }

            WeaponProfile myOldWeapon = EquippedWeapon;
            WeaponProfile partnerOldWeapon = partner.EquippedWeapon;
            ApplySlotSwap(inventory, partner.inventory, mySlot, partnerSlot);
            RevalidateEquippedWeaponAfterSwap(myOldWeapon);
            partner.RevalidateEquippedWeaponAfterSwap(partnerOldWeapon);
            return true;
        }

        private bool HasAnyEquippableWeapon(List<InventoryItemEntry> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Kind == BattleItemKind.Weapon && CanEquipWeapon(list[i].Weapon))
                {
                    return true;
                }
            }

            return false;
        }

        private void RevalidateEquippedWeaponAfterSwap(WeaponProfile previousWeapon)
        {
            // Keep previously equipped weapon if still present & equippable
            if (previousWeapon != null && CanEquipWeapon(previousWeapon))
            {
                for (int i = 0; i < inventory.Count; i++)
                {
                    if (inventory[i].Kind == BattleItemKind.Weapon && ReferenceEquals(inventory[i].Weapon, previousWeapon))
                    {
                        EquippedWeaponIndex = i;
                        EquippedWeapon = inventory[i].Weapon;
                        return;
                    }
                }
            }

            // Otherwise auto-equip first equippable weapon in inventory
            for (int i = 0; i < inventory.Count; i++)
            {
                if (inventory[i].Kind == BattleItemKind.Weapon && CanEquipWeapon(inventory[i].Weapon))
                {
                    EquippedWeaponIndex = i;
                    EquippedWeapon = inventory[i].Weapon;
                    return;
                }
            }
        }

        private static void ApplySlotSwap(
            List<InventoryItemEntry> listA,
            List<InventoryItemEntry> listB,
            int slotA,
            int slotB)
        {
            bool hasA = slotA < listA.Count;
            bool hasB = slotB < listB.Count;

            if (hasA && hasB)
            {
                InventoryItemEntry temp = listA[slotA];
                listA[slotA] = listB[slotB];
                listB[slotB] = temp;
            }
            else if (hasA)
            {
                InventoryItemEntry item = listA[slotA];
                listA.RemoveAt(slotA);
                listB.Add(item);
            }
            else if (hasB)
            {
                InventoryItemEntry item = listB[slotB];
                listB.RemoveAt(slotB);
                listA.Add(item);
            }
        }

        public bool CanUseConsumableSlot(int slotIndex)
        {
            if (!IsOnBoard || slotIndex < 0 || slotIndex >= inventory.Count)
            {
                return false;
            }

            InventoryItemEntry entry = inventory[slotIndex];
            if (entry.Kind != BattleItemKind.Consumable ||
                entry.Consumable == null ||
                entry.RemainingUses <= 0)
            {
                return false;
            }

            return entry.Consumable.EffectKind == ConsumableEffectKind.HealSelf &&
                   CurHP < BaseStats.MaxHP;
        }

        public bool TryEquipWeaponAt(int slotIndex)
        {
            if (!CanEquipInventorySlot(slotIndex))
            {
                return false;
            }

            EquippedWeaponIndex = slotIndex;
            EquippedWeapon = inventory[slotIndex].Weapon;
            return true;
        }

        public List<int> GetEquippableWeaponSlotsForDistance(int distance)
        {
            var result = new List<int>();
            if (distance < 0 || IsDead)
            {
                return result;
            }

            for (int i = 0; i < inventory.Count; i++)
            {
                if (CanEquipInventorySlot(i) &&
                    inventory[i].Weapon.CanAttackAtDistance(distance))
                {
                    result.Add(i);
                }
            }

            return result;
        }

        internal bool TryConsumeItemAt(
            int slotIndex,
            out string itemName,
            out int actualHeal,
            out int remainingUses)
        {
            itemName = string.Empty;
            actualHeal = 0;
            remainingUses = 0;

            if (!CanUseConsumableSlot(slotIndex))
            {
                return false;
            }

            InventoryItemEntry entry = inventory[slotIndex];
            itemName = entry.Consumable.DisplayName;
            actualHeal = entry.Consumable.EffectKind == ConsumableEffectKind.HealSelf
                ? Heal(entry.Consumable.Power)
                : 0;
            remainingUses = entry.RemainingUses - 1;

            if (remainingUses > 0)
            {
                inventory[slotIndex] = entry.WithRemainingUses(remainingUses);
            }
            else
            {
                inventory.RemoveAt(slotIndex);
                if (slotIndex < EquippedWeaponIndex)
                {
                    EquippedWeaponIndex--;
                }
            }

            return true;
        }

        internal void ReplaceInventory(List<InventoryItemEntry> entries)
        {
            inventory.Clear();
            inventory.AddRange(entries);
            RevalidateEquippedWeaponAfterSwap(EquippedWeapon);
        }

        internal InventoryItemEntry[] CaptureInventory()
        {
            return inventory.Count == 0
                ? Array.Empty<InventoryItemEntry>()
                : inventory.ToArray();
        }

        public void ApplyDamageDetailed(
            int amount,
            out int hpDamage,
            out int shieldAbsorbed)
            => ApplyDamageDetailed(amount, out hpDamage, out shieldAbsorbed, deferLoot: false);

        internal void ApplyDamageDetailed(int amount, out int hpDamage, out int shieldAbsorbed, bool deferLoot)
        {
            hpDamage = 0;
            shieldAbsorbed = 0;

            if (amount <= 0 || !IsOnBoard)
            {
                return;
            }

            int remaining = amount;

            // Consume shortest-lived temporary shields first, then permanent shields.
            while (remaining > 0)
            {
                int bestIndex = -1;
                int bestTurns = int.MaxValue;

                for (int i = 0; i < statuses.Count; i++)
                {
                    UnitStatusInstance entry = statuses[i];
                    if (entry.Type != UnitStatusType.Shield || entry.Value <= 0)
                    {
                        continue;
                    }

                    int priorityTurns = entry.IsPermanent ? int.MaxValue - 1 : entry.RemainingTurns;
                    if (priorityTurns < bestTurns)
                    {
                        bestTurns = priorityTurns;
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0)
                {
                    break;
                }

                UnitStatusInstance shieldEntry = statuses[bestIndex];
                int take = Math.Min(shieldEntry.Value, remaining);
                shieldAbsorbed += take;
                remaining -= take;

                int left = shieldEntry.Value - take;
                if (left > 0)
                {
                    statuses[bestIndex] = shieldEntry.WithValue(left);
                }
                else
                {
                    statuses.RemoveAt(bestIndex);
                }
            }

            if (remaining > 0)
            {
                CurHP = Math.Max(0, CurHP - remaining);
                UpdateRecoveryMode();
                hpDamage = remaining;
                if (!deferLoot && IsDead && lootContext != null && lootContext.Units.GetUnitById(Id) == this)
                    MapInteractableQuery.RecoverStolenChest(lootContext, this, null);
            }
        }

        public bool HasStatus(UnitStatusType type)
        {
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == type)
                {
                    return true;
                }
            }

            return false;
        }

        public int GetStatusSum(UnitStatusType type)
        {
            int sum = 0;
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == type)
                {
                    sum += statuses[i].Value;
                }
            }

            return sum;
        }

        public int GetNextStrikeDamageBonus()
        {
            int bonus = 0;
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == UnitStatusType.NextStrikeDamageBonus &&
                    statuses[i].Scope == StatusScope.NextStrike)
                {
                    bonus += statuses[i].Value;
                }
            }

            return bonus;
        }

        public int GetNextStrikeCritBonus()
        {
            int bonus = 0;
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == UnitStatusType.NextStrikeCritBonus &&
                    statuses[i].Scope == StatusScope.NextStrike)
                {
                    bonus += statuses[i].Value;
                }
            }

            return bonus;
        }

        public bool HasApplyPoisonOnHit(out int poisonDamagePerTurn)
        {
            poisonDamagePerTurn = 0;
            bool hasPoison = false;
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == UnitStatusType.ApplyPoisonOnHit)
                {
                    hasPoison = true;
                    poisonDamagePerTurn = Math.Max(poisonDamagePerTurn, Math.Max(1, statuses[i].Value));
                }
            }

            return hasPoison;
        }

        public void AddStatus(UnitStatusInstance status)
        {
            if (IsDead)
            {
                return;
            }

            if (status.StackMode == StatusStackMode.Unique)
            {
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i].Type == status.Type &&
                        (string.IsNullOrEmpty(status.SourceId) ||
                         string.Equals(statuses[i].SourceId, status.SourceId, StringComparison.Ordinal)))
                    {
                        return;
                    }
                }
            }
            else if (status.StackMode == StatusStackMode.RefreshDuration)
            {
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i].Type == status.Type)
                    {
                        int mergedTurns = status.IsPermanent || statuses[i].IsPermanent
                            ? 0
                            : Math.Max(statuses[i].RemainingTurns, status.RemainingTurns);
                        statuses[i] = new UnitStatusInstance(
                            status.Type,
                            status.Value,
                            mergedTurns,
                            status.IsPermanent ? StatusScope.Permanent : status.Scope,
                            status.StackMode,
                            status.SourceId,
                            status.CanKill);
                        return;
                    }
                }
            }

            statuses.Add(status);
        }

        internal void ConsumeNextStrikeStatuses()
        {
            for (int i = statuses.Count - 1; i >= 0; i--)
            {
                if (statuses[i].Scope == StatusScope.NextStrike)
                {
                    statuses.RemoveAt(i);
                }
            }
        }

        internal void ConsumeNextStrikeDamageBonus()
        {
            for (int i = statuses.Count - 1; i >= 0; i--)
            {
                if (statuses[i].Type == UnitStatusType.NextStrikeDamageBonus &&
                    statuses[i].Scope == StatusScope.NextStrike)
                {
                    statuses.RemoveAt(i);
                }
            }
        }

        internal void ClearStatus(UnitStatusType type)
        {
            for (int i = statuses.Count - 1; i >= 0; i--)
            {
                if (statuses[i].Type == type)
                {
                    statuses.RemoveAt(i);
                }
            }
        }

        internal void ApplyTurnStartStatusEffects(List<TurnStartStatusEvent> events)
        {
            if (IsDead || statuses.Count == 0)
            {
                return;
            }

            // Damage may remove an earlier shield. Preserve the original tick order.
            foreach (var entry in statuses.ToArray())
            {
                if (IsDead) break;
                int rawDamage = 0;
                if (entry.Type == UnitStatusType.PercentMaxHpDot)
                {
                    rawDamage = PercentMaxHpDamage(entry.Value);
                }
                else if (entry.Type == UnitStatusType.Poisoned)
                {
                    rawDamage = Math.Max(1, entry.Value);
                }
                else
                {
                    continue;
                }

                if (!entry.CanKill)
                {
                    int maxLethalBudget = Shield + Math.Max(0, CurHP - 1);
                    rawDamage = Math.Min(rawDamage, maxLethalBudget);
                    if (rawDamage <= 0)
                    {
                        continue;
                    }
                }

                ApplyDamageDetailed(rawDamage, out int hpDamage, out int shieldAbsorbed);
                events?.Add(new TurnStartStatusEvent(
                    Id,
                    CurGrid,
                    entry.Type,
                    hpDamage,
                    shieldAbsorbed,
                    IsDead));
            }
        }

        internal int PercentMaxHpDamage(int percent) =>
            (int)Math.Clamp((long)BaseStats.MaxHP * percent / 100, 1, int.MaxValue);

        internal void AddShield(int amount, int durationTurns = 1)
        {
            if (amount <= 0 || !IsOnBoard)
            {
                return;
            }

            AddStatus(new UnitStatusInstance(
                UnitStatusType.Shield,
                amount,
                durationTurns,
                durationTurns <= 0
                    ? StatusScope.Permanent
                    : (durationTurns == 1 ? StatusScope.FullTurn : StatusScope.MultiTurn),
                StatusStackMode.Additive));
        }

        internal void AddTurnMovementBonus(int amount, int durationTurns = 1)
        {
            if (amount <= 0 || !IsOnBoard)
            {
                return;
            }

            AddMovementDelta(amount, durationTurns);
        }

        internal void AddMovementDelta(int delta, int durationTurns = 1)
        {
            if (delta == 0 || IsDead)
            {
                return;
            }

            AddStatus(new UnitStatusInstance(
                UnitStatusType.MovementDelta,
                delta,
                durationTurns,
                durationTurns <= 0
                    ? StatusScope.Permanent
                    : (durationTurns == 1 ? StatusScope.FullTurn : StatusScope.MultiTurn),
                StatusStackMode.Additive));
        }

        internal void MoveTo(GridCoord destination)
        {
            if (!IsOnBoard) return;
            CurGrid = destination;
        }

        internal void MarkActed()
        {
            if (HasActed || IsDead) return;
            HasActed = true;
        }

        public void ResetActionState()
        {
            if (!IsOnBoard) return;
            HasActed = false;
            HasCommittedMovement = false;
            for (int i = statuses.Count - 1; i >= 0; i--)
            {
                UnitStatusInstance entry = statuses[i];
                if (entry.IsPermanent)
                {
                    continue;
                }

                int nextTurns = entry.RemainingTurns - 1;
                if (nextTurns <= 0)
                {
                    statuses.RemoveAt(i);
                }
                else
                {
                    statuses[i] = entry.WithRemainingTurns(nextTurns);
                }
            }
        }

        internal int PermanentShield
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i].Type == UnitStatusType.Shield && statuses[i].IsPermanent)
                    {
                        sum += statuses[i].Value;
                    }
                }
                return sum;
            }
        }

        internal int PermanentMovementBonus
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < statuses.Count; i++)
                {
                    if (statuses[i].Type == UnitStatusType.MovementDelta && statuses[i].IsPermanent)
                    {
                        sum += statuses[i].Value;
                    }
                }
                return sum;
            }
        }

        internal TimedValue[] CaptureTemporaryShields()
        {
            var list = new List<TimedValue>();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == UnitStatusType.Shield &&
                    !statuses[i].IsPermanent &&
                    statuses[i].Value > 0 &&
                    statuses[i].RemainingTurns > 0)
                {
                    list.Add(new TimedValue(statuses[i].Value, statuses[i].RemainingTurns));
                }
            }
            return list.Count == 0 ? Array.Empty<TimedValue>() : list.ToArray();
        }

        internal TimedValue[] CaptureTemporaryMovementBonuses()
        {
            var list = new List<TimedValue>();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Type == UnitStatusType.MovementDelta &&
                    !statuses[i].IsPermanent &&
                    statuses[i].Value > 0 &&
                    statuses[i].RemainingTurns > 0)
                {
                    list.Add(new TimedValue(statuses[i].Value, statuses[i].RemainingTurns));
                }
            }
            return list.Count == 0 ? Array.Empty<TimedValue>() : list.ToArray();
        }

        public void InitializeBattleProgression(
            int characterConfigId,
            int classConfigId,
            int currentExp,
            StatBlock9Runtime growthAccumulators,
            int classMasteryExp,
            bool classMastered)
        {
            HasBattleProgression = true;
            CharacterConfigId = characterConfigId;
            ClassConfigId = classConfigId;
            CurrentExp = Math.Max(0, Math.Min(99, currentExp));
            GrowthAccumulators = growthAccumulators;
            ClassMasteryExp = Math.Max(0, classMasteryExp);
            ClassMastered = classMastered;
            SupportExpEarnedThisBattle = 0;
            BattleExpEarnedTotal = 0;
            BattleLevelsGained = 0;
            BattleMasteryEarnedTotal = 0;
            BattleKillsCount = 0;
            NewlyUnlockedMasteryPassiveId = 0;
        }

        internal int ConsumeEnemyChipExpBudget(int requestedExp, int maxPool)
        {
            if (requestedExp <= 0 || maxPool <= 0)
            {
                return 0;
            }

            int remaining = Math.Max(0, maxPool - ChipExpGrantedPool);
            int granted = Math.Min(requestedExp, remaining);
            ChipExpGrantedPool += granted;
            return granted;
        }

        internal int ConsumePlayerSupportExpBudget(int requestedExp, int maxPerStage)
        {
            if (requestedExp <= 0 || maxPerStage <= 0)
            {
                return 0;
            }

            int remaining = Math.Max(0, maxPerStage - SupportExpEarnedThisBattle);
            int granted = Math.Min(requestedExp, remaining);
            SupportExpEarnedThisBattle += granted;
            return granted;
        }

        public BattleProgressionGainEvent ApplyBattleProgressionGain(int expGain, int masteryGain, bool isKill = false)
        {
            if (!HasBattleProgression)
            {
                return null;
            }

            if (isKill)
            {
                BattleKillsCount++;
            }

            int oldLevel = Level;
            int oldExp = CurrentExp;
            var levelUps = new List<LevelUpResult>();

            if (expGain > 0)
            {
                BattleExpEarnedTotal += expGain;
                int totalExp = CurrentExp + expGain;
                while (totalExp >= 100)
                {
                    totalExp -= 100;
                    LevelUpResult lvUp = ApplyBattleFixedLevelUp();
                    levelUps.Add(lvUp);
                    BattleLevelsGained++;
                }

                CurrentExp = totalExp;
            }

            int requiredMastery = 0;
            bool newlyMastered = false;
            int unlockedPassiveId = 0;
            if (FE.Core.Config.Config.IsLoaded &&
                FE.Core.Config.Config.Class.TryGet(ClassConfigId, out FE.Core.Config.ClassConfig cls))
            {
                requiredMastery = Math.Max(0, cls.MasteryReqExp);
                if (masteryGain > 0)
                {
                    BattleMasteryEarnedTotal += masteryGain;
                    ClassMasteryExp = requiredMastery > 0
                        ? Math.Min(requiredMastery, ClassMasteryExp + masteryGain)
                        : ClassMasteryExp + masteryGain;

                    if (requiredMastery > 0 && ClassMasteryExp >= requiredMastery && !ClassMastered)
                    {
                        ClassMastered = true;
                        newlyMastered = true;
                        if (cls.MasteryPassiveId.HasValue && cls.MasteryPassiveId.Value > 0)
                        {
                            unlockedPassiveId = cls.MasteryPassiveId.Value;
                            NewlyUnlockedMasteryPassiveId = unlockedPassiveId;
                        }
                    }
                }
            }
            else if (masteryGain > 0)
            {
                BattleMasteryEarnedTotal += masteryGain;
                ClassMasteryExp += masteryGain;
            }

            if (expGain <= 0 && masteryGain <= 0 && levelUps.Count == 0 && !newlyMastered)
            {
                return null;
            }

            return new BattleProgressionGainEvent(
                Id,
                DisplayName,
                oldLevel,
                Level,
                oldExp,
                CurrentExp,
                expGain,
                masteryGain,
                ClassMasteryExp,
                requiredMastery,
                newlyMastered,
                unlockedPassiveId,
                levelUps);
        }

        private LevelUpResult ApplyBattleFixedLevelUp()
        {
            int oldLevel = Level;
            Level++;

            StatBlock9Runtime personalGrowth = default;
            StatBlock9Runtime classGrowth = default;
            if (FE.Core.Config.Config.IsLoaded)
            {
                if (FE.Core.Config.Config.Character.TryGet(CharacterConfigId, out FE.Core.Config.CharacterConfig ch))
                {
                    personalGrowth = StatBlock9Runtime.FromConfig(ch.GrowthRates);
                }

                if (FE.Core.Config.Config.Class.TryGet(ClassConfigId, out FE.Core.Config.ClassConfig cls))
                {
                    classGrowth = StatBlock9Runtime.FromConfig(cls.GrowthBonus);
                }
            }

            StatBlock9Runtime cur = new StatBlock9Runtime
            {
                Hp = BaseStats.MaxHP,
                Patk = BaseStats.PAtk,
                Matk = BaseStats.MAtk,
                Pdef = BaseStats.PhyDef,
                Mdef = BaseStats.MagicDef,
                Spd = BaseStats.Speed,
                Dex = BaseStats.Dexterity,
                Lck = BaseStats.Luck,
                Build = BaseStats.Build
            };
            StatBlock9Runtime acc = GrowthAccumulators;
            StatBlock9Runtime gains = default;

            StepBattleStat(ref cur.Hp, ref acc.Hp, personalGrowth.Hp + classGrowth.Hp, StatBlock9Runtime.MaxHpCap, out gains.Hp);
            StepBattleStat(ref cur.Patk, ref acc.Patk, personalGrowth.Patk + classGrowth.Patk, StatBlock9Runtime.MaxOtherCap, out gains.Patk);
            StepBattleStat(ref cur.Matk, ref acc.Matk, personalGrowth.Matk + classGrowth.Matk, StatBlock9Runtime.MaxOtherCap, out gains.Matk);
            StepBattleStat(ref cur.Pdef, ref acc.Pdef, personalGrowth.Pdef + classGrowth.Pdef, StatBlock9Runtime.MaxOtherCap, out gains.Pdef);
            StepBattleStat(ref cur.Mdef, ref acc.Mdef, personalGrowth.Mdef + classGrowth.Mdef, StatBlock9Runtime.MaxOtherCap, out gains.Mdef);
            StepBattleStat(ref cur.Spd, ref acc.Spd, personalGrowth.Spd + classGrowth.Spd, StatBlock9Runtime.MaxOtherCap, out gains.Spd);
            StepBattleStat(ref cur.Dex, ref acc.Dex, personalGrowth.Dex + classGrowth.Dex, StatBlock9Runtime.MaxOtherCap, out gains.Dex);
            StepBattleStat(ref cur.Lck, ref acc.Lck, personalGrowth.Lck + classGrowth.Lck, StatBlock9Runtime.MaxOtherCap, out gains.Lck);
            StepBattleStat(ref cur.Build, ref acc.Build, personalGrowth.Build + classGrowth.Build, StatBlock9Runtime.MaxBuildCap, out gains.Build);

            GrowthAccumulators = acc;
            BaseStats = cur.ToUnitStats();
            if (!IsDead && gains.Hp > 0)
            {
                CurHP = Math.Min(BaseStats.MaxHP, CurHP + gains.Hp);
            }

            return new LevelUpResult(oldLevel, Level, gains, Array.Empty<int>());
        }

        private static void StepBattleStat(ref int stat, ref int accumulator, int combinedGrowth, int cap, out int gain)
        {
            int g = Math.Max(0, combinedGrowth);
            if (stat >= cap)
            {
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

        internal BattleUnitProgressionSnapshot CaptureProgressionSnapshot()
        {
            return new BattleUnitProgressionSnapshot(
                Level,
                BaseStats,
                CurrentExp,
                GrowthAccumulators,
                ClassMasteryExp,
                ClassMastered,
                ChipExpGrantedPool,
                SupportExpEarnedThisBattle,
                BattleExpEarnedTotal,
                BattleLevelsGained,
                BattleMasteryEarnedTotal,
                BattleKillsCount,
                NewlyUnlockedMasteryPassiveId);
        }

        internal UnitStatusInstance[] CaptureStatuses() =>
            statuses.Count == 0 ? Array.Empty<UnitStatusInstance>() : statuses.ToArray();

        internal void RestoreState(
            int curHP,
            GridCoord curGrid,
            bool hasActed,
            WeaponProfile equippedWeapon,
            int shield = 0,
            int turnMovementBonus = 0)
        {
            TimedValue[] restoredShields = shield > 0
                ? new[] { new TimedValue(shield, 1) }
                : Array.Empty<TimedValue>();
            TimedValue[] restoredMoves = turnMovementBonus > 0
                ? new[] { new TimedValue(turnMovementBonus, 1) }
                : Array.Empty<TimedValue>();

            RestoreState(
                curHP,
                curGrid,
                hasActed,
                equippedWeapon,
                permanentShieldValue: 0,
                restoredShields,
                permanentMovementValue: 0,
                restoredMoves);
        }

        internal void RestoreState(
            int curHP,
            GridCoord curGrid,
            bool hasActed,
            WeaponProfile equippedWeapon,
            int permanentShieldValue,
            TimedValue[] temporaryShieldEntries,
            int permanentMovementValue,
            TimedValue[] temporaryMovementEntries,
            InventoryItemEntry[] restoredInventory = null,
            int restoredEquippedWeaponIndex = -1,
            UnitStatusInstance[] restoredStatuses = null,
            BattleUnitProgressionSnapshot? restoredProgression = null,
            EnemyAiProfile aiProfile = null,
            bool isAiAggroActivated = false,
            bool isInRecoveryMode = false)
        {
            if (restoredProgression.HasValue)
            {
                BattleUnitProgressionSnapshot p = restoredProgression.Value;
                Level = p.Level;
                BaseStats = p.BaseStats;
                CurrentExp = p.CurrentExp;
                GrowthAccumulators = p.GrowthAccumulators;
                ClassMasteryExp = p.ClassMasteryExp;
                ClassMastered = p.ClassMastered;
                ChipExpGrantedPool = p.ChipExpGrantedPool;
                SupportExpEarnedThisBattle = p.SupportExpEarnedThisBattle;
                BattleExpEarnedTotal = p.BattleExpEarnedTotal;
                BattleLevelsGained = p.BattleLevelsGained;
                BattleMasteryEarnedTotal = p.BattleMasteryEarnedTotal;
                BattleKillsCount = p.BattleKillsCount;
                NewlyUnlockedMasteryPassiveId = p.NewlyUnlockedMasteryPassiveId;
            }

            if (curHP < 0 || curHP > BaseStats.MaxHP)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(curHP),
                    curHP,
                    "Restored HP must be within the unit's HP range.");
            }

            if (permanentShieldValue < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(permanentShieldValue),
                    permanentShieldValue,
                    "Restored shield cannot be negative.");
            }

            if (permanentMovementValue < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(permanentMovementValue),
                    permanentMovementValue,
                    "Restored movement bonus cannot be negative.");
            }

            if (equippedWeapon == null ||
                !UnitClass.CanEquip(equippedWeapon.Category))
            {
                throw new ArgumentException(
                    "Restored weapon is not valid for the unit class.",
                    nameof(equippedWeapon));
            }

            CurHP = curHP;
            if (aiProfile != null)
            {
                AiProfile = aiProfile;
                IsAiAggroActivated = isAiAggroActivated;
                IsInRecoveryMode = isInRecoveryMode;
            }
            else
            {
                UpdateRecoveryMode();
            }
            CurGrid = curGrid;
            HasActed = hasActed;
            EquippedWeapon = equippedWeapon;

            if (restoredInventory != null && restoredInventory.Length > 0)
            {
                if (restoredInventory.Length > MaxInventoryCapacity)
                {
                    throw new ArgumentException(
                        $"Restored inventory exceeds maximum capacity of {MaxInventoryCapacity}.",
                        nameof(restoredInventory));
                }

                inventory.Clear();
                for (int i = 0; i < restoredInventory.Length; i++)
                {
                    inventory.Add(restoredInventory[i]);
                }

                int resolvedIndex = -1;
                if (restoredEquippedWeaponIndex >= 0 &&
                    restoredEquippedWeaponIndex < inventory.Count &&
                    inventory[restoredEquippedWeaponIndex].Kind == BattleItemKind.Weapon &&
                    inventory[restoredEquippedWeaponIndex].Weapon != null &&
                    UnitClass.CanEquip(inventory[restoredEquippedWeaponIndex].Weapon.Category))
                {
                    resolvedIndex = restoredEquippedWeaponIndex;
                }
                else
                {
                    resolvedIndex = FindMatchingWeaponIndex(inventory, equippedWeapon);
                }

                if (resolvedIndex < 0)
                {
                    if (inventory.Count >= MaxInventoryCapacity)
                    {
                        throw new ArgumentException(
                            "Restored inventory has no room for the restored equipped weapon.",
                            nameof(restoredInventory));
                    }

                    inventory.Insert(0, InventoryItemEntry.FromWeapon(equippedWeapon));
                    resolvedIndex = 0;
                }

                EquippedWeaponIndex = resolvedIndex;
                EquippedWeapon = inventory[resolvedIndex].Weapon;
            }
            else
            {
                int matchedIndex = FindMatchingWeaponIndex(inventory, equippedWeapon);
                if (matchedIndex >= 0)
                {
                    EquippedWeaponIndex = matchedIndex;
                    EquippedWeapon = inventory[matchedIndex].Weapon;
                }
                else
                {
                    if (inventory.Count == 0)
                    {
                        inventory.Add(InventoryItemEntry.FromWeapon(equippedWeapon));
                    }
                    else
                    {
                        inventory[0] = InventoryItemEntry.FromWeapon(equippedWeapon);
                    }

                    EquippedWeaponIndex = 0;
                }
            }

            statuses.Clear();
            if (restoredStatuses != null && restoredStatuses.Length > 0)
            {
                for (int i = 0; i < restoredStatuses.Length; i++)
                {
                    UnitStatusInstance entry = restoredStatuses[i];
                    if (entry.IsPermanent || entry.RemainingTurns > 0)
                    {
                        statuses.Add(entry);
                    }
                }
            }
            else
            {
                if (permanentShieldValue > 0)
                {
                    AddShield(permanentShieldValue, 0);
                }

                if (temporaryShieldEntries != null)
                {
                    for (int i = 0; i < temporaryShieldEntries.Length; i++)
                    {
                        if (temporaryShieldEntries[i].Amount > 0 &&
                            temporaryShieldEntries[i].RemainingTurns > 0)
                        {
                            AddShield(temporaryShieldEntries[i].Amount, temporaryShieldEntries[i].RemainingTurns);
                        }
                    }
                }

                if (permanentMovementValue > 0)
                {
                    AddTurnMovementBonus(permanentMovementValue, 0);
                }

                if (temporaryMovementEntries != null)
                {
                    for (int i = 0; i < temporaryMovementEntries.Length; i++)
                    {
                        if (temporaryMovementEntries[i].Amount > 0 &&
                            temporaryMovementEntries[i].RemainingTurns > 0)
                        {
                            AddTurnMovementBonus(temporaryMovementEntries[i].Amount, temporaryMovementEntries[i].RemainingTurns);
                        }
                    }
                }
            }
        }

        private void InitializeInventory(
            WeaponProfile equippedWeapon,
            IReadOnlyList<InventoryItemEntry> initialInventory)
        {
            inventory.Clear();

            if (initialInventory == null || initialInventory.Count == 0)
            {
                inventory.Add(InventoryItemEntry.FromWeapon(equippedWeapon));
                EquippedWeaponIndex = 0;
                return;
            }

            if (initialInventory.Count > MaxInventoryCapacity)
            {
                throw new ArgumentException(
                    $"Initial inventory cannot exceed {MaxInventoryCapacity} items.",
                    nameof(initialInventory));
            }

            int matchedIndex = FindMatchingWeaponIndex(initialInventory, equippedWeapon);
            if (matchedIndex < 0)
            {
                if (initialInventory.Count + 1 > MaxInventoryCapacity)
                {
                    throw new ArgumentException(
                        $"Initial inventory exceeds {MaxInventoryCapacity} slots after adding equipped weapon.",
                        nameof(initialInventory));
                }

                inventory.Add(InventoryItemEntry.FromWeapon(equippedWeapon));
                for (int i = 0; i < initialInventory.Count; i++)
                {
                    inventory.Add(initialInventory[i]);
                }

                EquippedWeaponIndex = 0;
            }
            else
            {
                for (int i = 0; i < initialInventory.Count; i++)
                {
                    inventory.Add(initialInventory[i]);
                }

                EquippedWeaponIndex = matchedIndex;
                EquippedWeapon = inventory[matchedIndex].Weapon;
            }
        }

        private static int FindMatchingWeaponIndex(
            IReadOnlyList<InventoryItemEntry> entries,
            WeaponProfile weapon)
        {
            if (entries == null || weapon == null)
            {
                return -1;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Kind == BattleItemKind.Weapon &&
                    ReferenceEquals(entries[i].Weapon, weapon))
                {
                    return i;
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Kind == BattleItemKind.Weapon &&
                    WeaponsMatch(entries[i].Weapon, weapon))
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool WeaponsMatch(WeaponProfile a, WeaponProfile b)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }

            if (a == null || b == null)
            {
                return false;
            }

            return string.Equals(a.DisplayName, b.DisplayName, StringComparison.Ordinal) &&
                   a.Category == b.Category &&
                   a.DamageType == b.DamageType &&
                   a.Might == b.Might &&
                   a.Hit == b.Hit &&
                   a.Crit == b.Crit &&
                   a.MinRange == b.MinRange &&
                   a.MaxRange == b.MaxRange &&
                   a.Avoid == b.Avoid &&
                   a.ReversesWeaponTriangle == b.ReversesWeaponTriangle;
        }

        private static IReadOnlyList<int> SanitizePassiveIds(IReadOnlyList<int> source)
        {
            if (source == null || source.Count == 0)
            {
                return Array.Empty<int>();
            }

            var list = new List<int>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                int id = source[i];
                if (id > 0 && !list.Contains(id))
                {
                    list.Add(id);
                }
            }

            return list.Count == 0 ? Array.Empty<int>() : Array.AsReadOnly(list.ToArray());
        }

        private static IReadOnlyList<int> BuildAllPassiveIds(
            IReadOnlyList<int> personal,
            IReadOnlyList<int> classPassives,
            IReadOnlyList<int> equipped)
        {
            var merged = new List<int>(
                (personal?.Count ?? 0) + (classPassives?.Count ?? 0) + (equipped?.Count ?? 0));

            AppendUnique(merged, personal);
            AppendUnique(merged, classPassives);
            AppendUnique(merged, equipped);

            return merged.Count == 0 ? Array.Empty<int>() : Array.AsReadOnly(merged.ToArray());
        }

        private static void AppendUnique(List<int> target, IReadOnlyList<int> source)
        {
            if (source == null)
            {
                return;
            }

            for (int i = 0; i < source.Count; i++)
            {
                int id = source[i];
                if (id > 0 && !target.Contains(id))
                {
                    target.Add(id);
                }
            }
        }
    }
}

