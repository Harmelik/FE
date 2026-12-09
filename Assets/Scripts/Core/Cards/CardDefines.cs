using System;

namespace FE.Core
{
    public readonly struct CardInstanceId : IEquatable<CardInstanceId>
    {
        public int Value { get; }

        public CardInstanceId(int value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "CardInstanceId must be greater than zero.");
            }

            Value = value;
        }

        public bool Equals(CardInstanceId other) => Value == other.Value;

        public override bool Equals(object obj) =>
            obj is CardInstanceId other && Equals(other);

        public override int GetHashCode() => Value;

        public static bool operator ==(CardInstanceId left, CardInstanceId right) =>
            left.Equals(right);

        public static bool operator !=(CardInstanceId left, CardInstanceId right) =>
            !left.Equals(right);

        public override string ToString() => $"Card#{Value}";
    }

    public enum CardCastMode
    {
        CommanderTactic,
        UnitSkill
    }

    public enum CardTargetKind
    {
        Tile,
        AllyUnit,
        EnemyUnit
    }

    public enum CardEffectKind
    {
        SetTerrain,
        GrantShield,
        GrantTurnMovement,
        MagicDamageNoCounter
    }

    /// <summary>
    /// Immutable rule definition of a battle card.
    /// </summary>
    public sealed class CardProfile
    {
        public string CardId { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public int EnergyCost { get; }
        public CardCastMode CastMode { get; }
        public CardTargetKind TargetKind { get; }
        public CardEffectKind EffectKind { get; }
        public int Power { get; }
        public int MinRange { get; }
        public int MaxRange { get; }
        public TerrainType TargetTerrain { get; }
        /// <summary>
        /// Effect duration in player turns. Values <= 0 indicate a permanent effect.
        /// </summary>
        public int DurationTurns { get; }
        public bool IsPermanent => DurationTurns <= 0;
        /// <summary>
        /// Manhattan AOE radius around the focus grid. 0 indicates single-target skills.
        /// </summary>
        public int AoeRadius { get; }
        public bool IsAoe => AoeRadius > 0;

        public CardProfile(
            string cardId,
            string displayName,
            string description,
            int energyCost,
            CardCastMode castMode,
            CardTargetKind targetKind,
            CardEffectKind effectKind,
            int power = 0,
            int minRange = 0,
            int maxRange = 0,
            TerrainType targetTerrain = TerrainType.Plain,
            int durationTurns = 1,
            int aoeRadius = 0)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                throw new ArgumentException(
                    "Card ID cannot be empty.",
                    nameof(cardId));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException(
                    "Card display name cannot be empty.",
                    nameof(displayName));
            }

            if (energyCost < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(energyCost),
                    energyCost,
                    "Energy cost cannot be negative.");
            }

            if (power < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(power),
                    power,
                    "Card power cannot be negative.");
            }

            if (minRange < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minRange),
                    minRange,
                    "Min range cannot be negative.");
            }

            if (maxRange < minRange)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxRange),
                    maxRange,
                    "Max range cannot be less than min range.");
            }

            if (durationTurns < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(durationTurns),
                    durationTurns,
                    "Duration turns cannot be negative.");
            }

            if (aoeRadius < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(aoeRadius),
                    aoeRadius,
                    "AOE radius cannot be negative.");
            }

            CardId = cardId;
            DisplayName = displayName;
            Description = description ?? string.Empty;
            EnergyCost = energyCost;
            CastMode = castMode;
            TargetKind = targetKind;
            EffectKind = effectKind;
            Power = power;
            MinRange = minRange;
            MaxRange = maxRange;
            TargetTerrain = targetTerrain;
            DurationTurns = durationTurns;
            AoeRadius = aoeRadius;
        }
    }

    public sealed class CardInstance
    {
        public CardInstanceId InstanceId { get; }
        public CardProfile Profile { get; }

        public CardInstance(CardInstanceId instanceId, CardProfile profile)
        {
            InstanceId = instanceId;
            Profile = profile ??
                throw new ArgumentNullException(nameof(profile));
        }
    }

    public readonly struct CardPlayTarget
    {
        public UnitId? CasterUnitId { get; }
        public UnitId? TargetUnitId { get; }
        public GridCoord? TargetGrid { get; }
        public GridCoord? CasterDestination { get; }

        private CardPlayTarget(
            UnitId? casterUnitId,
            UnitId? targetUnitId,
            GridCoord? targetGrid,
            GridCoord? casterDestination)
        {
            CasterUnitId = casterUnitId;
            TargetUnitId = targetUnitId;
            TargetGrid = targetGrid;
            CasterDestination = casterDestination;
        }

        public static CardPlayTarget ForTile(
            GridCoord grid,
            UnitId? casterUnitId = null,
            GridCoord? casterDestination = null)
        {
            return new CardPlayTarget(casterUnitId, null, grid, casterDestination);
        }

        public static CardPlayTarget ForUnit(
            UnitId targetUnitId,
            UnitId? casterUnitId = null,
            GridCoord? casterDestination = null)
        {
            return new CardPlayTarget(casterUnitId, targetUnitId, null, casterDestination);
        }
    }

    public readonly struct CardPlayResult
    {
        public CardInstanceId CardInstanceId { get; }
        public string CardId { get; }
        public string CardName { get; }
        public CardCastMode CastMode { get; }
        public CardEffectKind EffectKind { get; }
        public int EnergySpent { get; }
        public int EnergyGained { get; }
        public UnitId? CasterUnitId { get; }
        public UnitId? TargetUnitId { get; }
        public GridCoord? TargetGrid { get; }
        public GridCoord? CasterDestination { get; }
        public TerrainType? PreviousTerrain { get; }
        public TerrainType? NewTerrain { get; }
        /// <summary>
        /// Actual HP damage dealt, shield granted, or movement bonus applied.
        /// </summary>
        public int AppliedAmount { get; }
        public int ShieldAbsorbed { get; }
        public bool TargetDefeated { get; }

        public CardPlayResult(
            CardInstanceId cardInstanceId,
            string cardId,
            string cardName,
            CardCastMode castMode,
            CardEffectKind effectKind,
            int energySpent,
            int energyGained,
            UnitId? casterUnitId,
            UnitId? targetUnitId,
            GridCoord? targetGrid,
            TerrainType? previousTerrain,
            TerrainType? newTerrain,
            int appliedAmount,
            int shieldAbsorbed,
            bool targetDefeated,
            GridCoord? casterDestination = null)
        {
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
            CardName = cardName ?? string.Empty;
            CastMode = castMode;
            EffectKind = effectKind;
            EnergySpent = energySpent;
            EnergyGained = energyGained;
            CasterUnitId = casterUnitId;
            TargetUnitId = targetUnitId;
            TargetGrid = targetGrid;
            CasterDestination = casterDestination;
            PreviousTerrain = previousTerrain;
            NewTerrain = newTerrain;
            AppliedAmount = appliedAmount;
            ShieldAbsorbed = shieldAbsorbed;
            TargetDefeated = targetDefeated;
        }
    }

    public static class DefaultBattleCardCatalog
    {
        public static CardProfile CreateEmpowermentArrayCard()
        {
            return new CardProfile(
                "empowerment_array",
                "强化阵",
                "将目标可行走地块改造为强化阵（+3攻击 / +20闪避，持续1回合）。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardEffectKind.SetTerrain,
                targetTerrain: TerrainType.EmpowermentArray,
                durationTurns: 1);
        }

        public static CardProfile CreateIronShieldCard()
        {
            return new CardProfile(
                "iron_shield",
                "铁壁护盾",
                "为一名友方单位附加 5 点护盾（持续1回合）。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardEffectKind.GrantShield,
                power: 5,
                durationTurns: 1);
        }

        public static CardProfile CreateSwiftOrderCard()
        {
            return new CardProfile(
                "swift_order",
                "疾行号令",
                "使一名友方单位本回合移动力 +2。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardEffectKind.GrantTurnMovement,
                power: 2);
        }

        public static CardProfile CreateArcaneBoltCard()
        {
            return new CardProfile(
                "arcane_bolt",
                "奥术飞弹",
                "由一名未行动友方单位施放（射程 1-3），造成（魔攻+魔导书威力+3）的魔法伤害且不受反击。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit,
                CardEffectKind.MagicDamageNoCounter,
                power: 3,
                minRange: 1,
                maxRange: 3);
        }
    }
}
