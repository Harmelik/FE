using System;
using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    public struct CombatPassiveModifiers
    {
        public int DamageDelta;
        public int DamageTakenDelta;
        public int IncomingMagicDamageDelta;
        public int PhyDefDelta;
        public int MagicDefDelta;
        public int HitDelta;
        public int AvoidDelta;
        public int CritDelta;
        public int CritAvoidDelta;
        public int AttackSpeedDelta;
        public bool PreventAllFollowUp;
        public int GuaranteedIgnoreDefensePct;
        public int GuaranteedDamageReducePct;
        public int GuaranteedLifestealPct;

        public void Add(CombatPassiveModifiers other)
        {
            DamageDelta += other.DamageDelta;
            DamageTakenDelta += other.DamageTakenDelta;
            IncomingMagicDamageDelta += other.IncomingMagicDamageDelta;
            PhyDefDelta += other.PhyDefDelta;
            MagicDefDelta += other.MagicDefDelta;
            HitDelta += other.HitDelta;
            AvoidDelta += other.AvoidDelta;
            CritDelta += other.CritDelta;
            CritAvoidDelta += other.CritAvoidDelta;
            AttackSpeedDelta += other.AttackSpeedDelta;
            PreventAllFollowUp |= other.PreventAllFollowUp;
            GuaranteedIgnoreDefensePct = Math.Max(GuaranteedIgnoreDefensePct, other.GuaranteedIgnoreDefensePct);
            GuaranteedDamageReducePct = Math.Max(GuaranteedDamageReducePct, other.GuaranteedDamageReducePct);
            GuaranteedLifestealPct = Math.Max(GuaranteedLifestealPct, other.GuaranteedLifestealPct);
        }
    }

    public readonly struct CombatPassiveQueryContext
    {
        public BattleContext Battle { get; }
        public BattleUnit Self { get; }
        public BattleUnit Opponent { get; }
        public GridCoord SelfPosition { get; }
        public GridCoord OpponentPosition { get; }
        public TerrainProfile SelfTerrain { get; }
        public TerrainProfile OpponentTerrain { get; }
        public WeaponProfile SelfWeapon { get; }
        public WeaponProfile OpponentWeapon { get; }
        public bool IsInitiating { get; }
        public bool SelfCanCounter { get; }
        public bool OpponentCanCounter { get; }
        public bool OpponentIsBroken { get; }

        public CombatPassiveQueryContext(
            BattleContext battle,
            BattleUnit self,
            BattleUnit opponent,
            GridCoord selfPosition,
            GridCoord opponentPosition,
            TerrainProfile selfTerrain,
            TerrainProfile opponentTerrain,
            WeaponProfile selfWeapon,
            WeaponProfile opponentWeapon,
            bool isInitiating,
            bool selfCanCounter,
            bool opponentCanCounter,
            bool opponentIsBroken)
        {
            Battle = battle;
            Self = self;
            Opponent = opponent;
            SelfPosition = selfPosition;
            OpponentPosition = opponentPosition;
            SelfTerrain = selfTerrain;
            OpponentTerrain = opponentTerrain;
            SelfWeapon = selfWeapon;
            OpponentWeapon = opponentWeapon;
            IsInitiating = isInitiating;
            SelfCanCounter = selfCanCounter;
            OpponentCanCounter = opponentCanCounter;
            OpponentIsBroken = opponentIsBroken;
        }
    }

    public readonly struct CombatSideCalculationBasis
    {
        public bool IsValid { get; }
        public int AttackPowerWithFlatMods { get; }
        public int TargetEffectiveDefense { get; }
        public DamageType WeaponDamageType { get; }
        public int GuaranteedIgnoreDefensePct { get; }
        public int GuaranteedDamageReducePct { get; }

        public CombatSideCalculationBasis(
            int attackPowerWithFlatMods,
            int targetEffectiveDefense,
            DamageType weaponDamageType,
            int guaranteedIgnoreDefensePct = 0,
            int guaranteedDamageReducePct = 0)
        {
            IsValid = true;
            AttackPowerWithFlatMods = Math.Max(0, attackPowerWithFlatMods);
            TargetEffectiveDefense = Math.Max(0, targetEffectiveDefense);
            WeaponDamageType = weaponDamageType;
            GuaranteedIgnoreDefensePct = Math.Max(0, Math.Min(100, guaranteedIgnoreDefensePct));
            GuaranteedDamageReducePct = Math.Max(0, Math.Min(100, guaranteedDamageReducePct));
        }
    }

    public readonly struct TileAuraEntry
    {
        public UnitId SourceUnitId { get; }
        public string SourceUnitName { get; }
        public Faction SourceFaction { get; }
        public int PassiveId { get; }
        public string PassiveName { get; }
        public string ShortTag { get; }
        public string Description { get; }
        public PassiveScope Scope { get; }
        public int Distance { get; }

        public TileAuraEntry(
            UnitId sourceUnitId,
            string sourceUnitName,
            Faction sourceFaction,
            int passiveId,
            string passiveName,
            string shortTag,
            string description,
            PassiveScope scope,
            int distance)
        {
            SourceUnitId = sourceUnitId;
            SourceUnitName = sourceUnitName ?? string.Empty;
            SourceFaction = sourceFaction;
            PassiveId = passiveId;
            PassiveName = passiveName ?? string.Empty;
            ShortTag = shortTag ?? string.Empty;
            Description = description ?? string.Empty;
            Scope = scope;
            Distance = distance;
        }
    }

    public readonly struct PassiveTriggerRecord
    {
        public UnitId UnitId { get; }
        public string PassiveName { get; }
        public bool IsDefenseProc { get; }

        public PassiveTriggerRecord(UnitId unitId, string passiveName, bool isDefenseProc)
        {
            UnitId = unitId;
            PassiveName = passiveName ?? string.Empty;
            IsDefenseProc = isDefenseProc;
        }
    }

    public readonly struct PassiveCombatEvent
    {
        public UnitId UnitId { get; }
        public GridCoord Grid { get; }
        public string Label { get; }
        public int HealAmount { get; }
        public bool IsBuff { get; }

        public PassiveCombatEvent(
            UnitId unitId,
            GridCoord grid,
            string label,
            int healAmount,
            bool isBuff)
        {
            UnitId = unitId;
            Grid = grid;
            Label = label ?? string.Empty;
            HealAmount = healAmount;
            IsBuff = isBuff;
        }
    }

    public sealed class StrikeProcContext
    {
        public BattleContext Battle { get; }
        public BattleUnit Striker { get; }
        public BattleUnit Target { get; }
        public DamageType DamageType { get; }
        public int IgnoreDefensePct { get; set; }
        public int DamageReducePct { get; set; }
        public int LifestealPct { get; set; }
        public bool LethalEvaded { get; set; }
        public int LethalHealAmount { get; set; }
        public List<PassiveTriggerRecord> TriggeredPassives { get; } = new List<PassiveTriggerRecord>();

        public StrikeProcContext(
            BattleContext battle,
            BattleUnit striker,
            BattleUnit target,
            DamageType damageType,
            int initialIgnoreDefensePct,
            int initialDamageReducePct)
        {
            Battle = battle;
            Striker = striker;
            Target = target;
            DamageType = damageType;
            IgnoreDefensePct = initialIgnoreDefensePct;
            DamageReducePct = initialDamageReducePct;
        }
    }
}
