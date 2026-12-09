
using System;
using System.Collections.Generic;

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
        public UnitId Id { get; }
        public Faction Fac { get; }
        public string DisplayName { get; }
        public int Level { get; }
        public UnitClassProfile UnitClass { get; }
        public WeaponProfile EquippedWeapon { get; private set; }
        public UnitStats BaseStats { get; }
        public int Movement => UnitClass.Movement + TurnMovementBonus;
        public MovementType MovementType => UnitClass.MovementType;
        public int AttackPower =>
            (EquippedWeapon.DamageType == DamageType.Magical
                ? BaseStats.MAtk
                : BaseStats.PAtk) +
            EquippedWeapon.Might;

        public int GetAttackPower(TerrainProfile terrain)
        {
            return AttackPower +
                   (terrain?.GetAttackBonus(
                       EquippedWeapon.DamageType) ?? 0);
        }

        /// <summary>
        /// v1 follow-up factor equals the unit's Speed.
        /// </summary>
        public int AttackSpeed => BaseStats.Speed;

        public int GetPanelHit()
        {
            if (!BaseStats.UsesAttributeCombatFormulas)
            {
                return BaseStats.Hit + EquippedWeapon.Hit;
            }

            int statHit = EquippedWeapon.DamageType == DamageType.Magical
                ? (BaseStats.Dexterity + BaseStats.Luck) / 2
                : BaseStats.Dexterity;
            return EquippedWeapon.Hit + statHit;
        }

        public int GetPanelAvoid(
            DamageType incomingDamageType,
            TerrainProfile terrain = null)
        {
            int terrainAvoid = terrain?.AvoidBonus ?? 0;
            if (!BaseStats.UsesAttributeCombatFormulas)
            {
                return BaseStats.Avoid + EquippedWeapon.Avoid + terrainAvoid;
            }

            int statAvoid = incomingDamageType == DamageType.Magical
                ? (BaseStats.Speed + BaseStats.Luck) / 2
                : AttackSpeed;
            return statAvoid + EquippedWeapon.Avoid + terrainAvoid;
        }

        public int GetPanelCrit()
        {
            if (!BaseStats.UsesAttributeCombatFormulas)
            {
                return EquippedWeapon.Crit;
            }

            return EquippedWeapon.Crit + (BaseStats.Dexterity + BaseStats.Luck) / 2;
        }

        public int GetCritAvoid()
        {
            return BaseStats.UsesAttributeCombatFormulas ? BaseStats.Luck : 0;
        }

        private int permanentShield;
        private readonly List<TimedValue> temporaryShields = new();
        private int permanentMovementBonus;
        private readonly List<TimedValue> temporaryMovementBonuses = new();

        public int CurHP { get; private set; }
        public int Shield => CalculateTotal(permanentShield, temporaryShields);
        public int TurnMovementBonus =>
            CalculateTotal(permanentMovementBonus, temporaryMovementBonuses);
        public GridCoord CurGrid { get; private set; }
        public bool HasActed { get; private set; }
        public bool IsBoss { get; }
        public bool CanAct => !HasActed && CurHP > 0;
        public bool IsDead => CurHP <= 0;

        public BattleUnit(
            UnitId id,
            Faction fac,
            string displayName,
            int level,
            UnitClassProfile unitClass,
            WeaponProfile equippedWeapon,
            UnitStats stats,
            GridCoord curGrid,
            bool isBoss = false)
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
            bool isBoss = false)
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
                isBoss)
        {
        }

        public int ApplyDamage(int amount)
        {
            ApplyDamageDetailed(amount, out int hpDamage, out _);
            return hpDamage;
        }

        public void ApplyDamageDetailed(
            int amount,
            out int hpDamage,
            out int shieldAbsorbed)
        {
            hpDamage = 0;
            shieldAbsorbed = 0;

            if (amount <= 0 || IsDead)
            {
                return;
            }

            int remaining = amount;
            if (temporaryShields.Count > 0)
            {
                // Consume shortest-lived temporary shields first.
                temporaryShields.Sort((a, b) => a.RemainingTurns.CompareTo(b.RemainingTurns));
                for (int i = 0; i < temporaryShields.Count && remaining > 0; i++)
                {
                    TimedValue entry = temporaryShields[i];
                    int take = Math.Min(entry.Amount, remaining);
                    shieldAbsorbed += take;
                    remaining -= take;

                    int left = entry.Amount - take;
                    if (left > 0)
                    {
                        temporaryShields[i] = new TimedValue(left, entry.RemainingTurns);
                    }
                    else
                    {
                        temporaryShields.RemoveAt(i);
                        i--;
                    }
                }
            }

            if (remaining > 0 && permanentShield > 0)
            {
                int take = Math.Min(permanentShield, remaining);
                permanentShield -= take;
                shieldAbsorbed += take;
                remaining -= take;
            }

            if (remaining > 0)
            {
                int oldHP = CurHP;
                CurHP = Math.Max(0, CurHP - remaining);
                hpDamage = oldHP - CurHP;
            }
        }

        internal void AddShield(int amount, int durationTurns = 1)
        {
            if (amount <= 0 || IsDead)
            {
                return;
            }

            if (durationTurns <= 0)
            {
                permanentShield += amount;
            }
            else
            {
                temporaryShields.Add(new TimedValue(amount, durationTurns));
            }
        }

        internal void AddTurnMovementBonus(int amount, int durationTurns = 1)
        {
            if (amount <= 0 || IsDead)
            {
                return;
            }

            if (durationTurns <= 0)
            {
                permanentMovementBonus += amount;
            }
            else
            {
                temporaryMovementBonuses.Add(new TimedValue(amount, durationTurns));
            }
        }

        internal void MoveTo(GridCoord destination)
        {
            if (IsDead) return;
            CurGrid = destination;
        }

        internal void MarkActed()
        {
            if (HasActed || IsDead) return;
            HasActed = true;
        }

        public void ResetActionState()
        {
            if (IsDead) return;
            HasActed = false;
            TickTimedList(temporaryShields);
            TickTimedList(temporaryMovementBonuses);
        }

        internal int PermanentShield => permanentShield;
        internal int PermanentMovementBonus => permanentMovementBonus;

        internal TimedValue[] CaptureTemporaryShields() =>
            temporaryShields.Count == 0 ? Array.Empty<TimedValue>() : temporaryShields.ToArray();

        internal TimedValue[] CaptureTemporaryMovementBonuses() =>
            temporaryMovementBonuses.Count == 0
                ? Array.Empty<TimedValue>()
                : temporaryMovementBonuses.ToArray();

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
            TimedValue[] temporaryMovementEntries)
        {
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
            CurGrid = curGrid;
            HasActed = hasActed;
            EquippedWeapon = equippedWeapon;

            permanentShield = permanentShieldValue;
            temporaryShields.Clear();
            if (temporaryShieldEntries != null)
            {
                for (int i = 0; i < temporaryShieldEntries.Length; i++)
                {
                    if (temporaryShieldEntries[i].Amount > 0 &&
                        temporaryShieldEntries[i].RemainingTurns > 0)
                    {
                        temporaryShields.Add(temporaryShieldEntries[i]);
                    }
                }
            }

            permanentMovementBonus = permanentMovementValue;
            temporaryMovementBonuses.Clear();
            if (temporaryMovementEntries != null)
            {
                for (int i = 0; i < temporaryMovementEntries.Length; i++)
                {
                    if (temporaryMovementEntries[i].Amount > 0 &&
                        temporaryMovementEntries[i].RemainingTurns > 0)
                    {
                        temporaryMovementBonuses.Add(temporaryMovementEntries[i]);
                    }
                }
            }
        }

        private static int CalculateTotal(int permanentValue, List<TimedValue> timedEntries)
        {
            int total = permanentValue;
            for (int i = 0; i < timedEntries.Count; i++)
            {
                total += timedEntries[i].Amount;
            }

            return total;
        }

        private static void TickTimedList(List<TimedValue> entries)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                TimedValue entry = entries[i];
                int nextTurns = entry.RemainingTurns - 1;
                if (nextTurns <= 0)
                {
                    entries.RemoveAt(i);
                }
                else
                {
                    entries[i] = new TimedValue(entry.Amount, nextTurns);
                }
            }
        }
    }
}

