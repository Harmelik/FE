using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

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
        EnemyUnit,
        Direction,
        Self
    }

    public enum CardEffectKind
    {
        SetTerrain,
        GrantShield,
        GrantTurnMovement,
        MagicDamageNoCounter,
        Composable
    }

    public enum CardEffectAtomKind
    {
        DealPhysicalDamage,
        DealMagicalDamage,
        Heal,
        ApplyStatus,
        PlaceOverlay,
        ReplaceBaseTerrain,
        ClearSelf
    }

    /// <summary>
    /// Atomic card effect that can be composed in any sequence inside a CardProfile.
    /// </summary>
    public sealed class CardEffectAtom
    {
        public CardEffectAtomKind Kind { get; }
        public int Power { get; }
        public int SecondaryPower { get; }
        public int DurationTurns { get; }
        public TileOverlayType OverlayType { get; }
        public TerrainType TerrainType { get; }
        public UnitStatusType StatusType { get; }
        public StatusScope StatusScope { get; }
        public StatusStackMode StatusStackMode { get; }
        public string StatusSourceId { get; }
        public MovementType? EffectiveAgainstMovement { get; }
        public int EffectivenessMultiplier { get; }
        public bool TargetAllAllies { get; }
        public bool TargetCaster { get; }

        private CardEffectAtom(
            CardEffectAtomKind kind,
            int power = 0,
            int secondaryPower = 0,
            int durationTurns = 1,
            TileOverlayType overlayType = TileOverlayType.None,
            TerrainType terrainType = TerrainType.Plain,
            UnitStatusType statusType = UnitStatusType.Shield,
            StatusScope statusScope = StatusScope.FullTurn,
            StatusStackMode statusStackMode = StatusStackMode.Additive,
            string statusSourceId = "",
            MovementType? effectiveAgainstMovement = null,
            int effectivenessMultiplier = 1,
            bool targetAllAllies = false,
            bool targetCaster = false)
        {
            Kind = kind;
            Power = power;
            SecondaryPower = secondaryPower;
            DurationTurns = durationTurns;
            OverlayType = overlayType;
            TerrainType = terrainType;
            StatusType = statusType;
            StatusScope = statusScope;
            StatusStackMode = statusStackMode;
            StatusSourceId = statusSourceId ?? string.Empty;
            EffectiveAgainstMovement = effectiveAgainstMovement;
            EffectivenessMultiplier = Math.Max(1, effectivenessMultiplier);
            TargetAllAllies = targetAllAllies;
            TargetCaster = targetCaster;
        }

        public static CardEffectAtom PhysicalDamage(
            int power,
            MovementType? effectiveAgainst = null,
            int effectivenessMultiplier = 1) =>
            new CardEffectAtom(
                CardEffectAtomKind.DealPhysicalDamage,
                power: power,
                effectiveAgainstMovement: effectiveAgainst,
                effectivenessMultiplier: effectivenessMultiplier);

        public static CardEffectAtom MagicalDamage(
            int power,
            MovementType? effectiveAgainst = null,
            int effectivenessMultiplier = 1) =>
            new CardEffectAtom(
                CardEffectAtomKind.DealMagicalDamage,
                power: power,
                effectiveAgainstMovement: effectiveAgainst,
                effectivenessMultiplier: effectivenessMultiplier);

        public static CardEffectAtom Heal(
            int amount,
            bool targetAllAllies = false,
            bool targetCaster = false) =>
            new CardEffectAtom(
                CardEffectAtomKind.Heal,
                power: amount,
                targetAllAllies: targetAllAllies,
                targetCaster: targetCaster);

        public static CardEffectAtom ApplyStatus(
            UnitStatusType statusType,
            int value,
            int durationTurns = 1,
            StatusScope scope = StatusScope.FullTurn,
            StatusStackMode stackMode = StatusStackMode.Additive,
            string sourceId = "",
            bool targetAllAllies = false,
            bool targetCaster = false) =>
            new CardEffectAtom(
                CardEffectAtomKind.ApplyStatus,
                power: value,
                durationTurns: durationTurns,
                statusType: statusType,
                statusScope: scope,
                statusStackMode: stackMode,
                statusSourceId: sourceId,
                targetAllAllies: targetAllAllies,
                targetCaster: targetCaster);

        public static CardEffectAtom PlaceOverlay(
            TileOverlayType overlayType,
            int durationTurns = 1,
            int power = 0,
            int secondaryPower = 0) =>
            new CardEffectAtom(
                CardEffectAtomKind.PlaceOverlay,
                power: power,
                secondaryPower: secondaryPower,
                durationTurns: durationTurns,
                overlayType: overlayType);

        public static CardEffectAtom ReplaceBaseTerrain(
            TerrainType terrainType,
            int durationTurns = 1) =>
            new CardEffectAtom(
                CardEffectAtomKind.ReplaceBaseTerrain,
                durationTurns: durationTurns,
                terrainType: terrainType);

        public static CardEffectAtom ClearSelf() =>
            new CardEffectAtom(CardEffectAtomKind.ClearSelf);
    }

    /// <summary>
    /// Immutable rule definition of a battle card.
    /// </summary>
    public sealed class CardProfile
    {
        private readonly ReadOnlyCollection<CardEffectAtom> effectsView;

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
        public bool IsAoe => AoeRadius > 0 || (AreaShape != null && AreaShape.Kind != CardAreaShapeKind.SingleTarget);

        // Stage F Composable & Deckbuilding Metadata
        public CardColor Color { get; }
        public CardRole Role { get; }
        public CardTags Tags { get; }
        public int XpLevel { get; }
        public int MaxCopies { get; }
        public bool ExhaustsOnPlay { get; }
        public bool TriggerOnDraw { get; }
        public CasterWeaponRequirement CasterRequirement { get; }
        public CardAreaShape AreaShape { get; }
        public IReadOnlyList<CardEffectAtom> Effects => effectsView;
        public CardColor? BlocksHandColor { get; }
        public CardCastMode? BlocksHandCastMode { get; }
        public int ConfigId { get; }
        public int UpgradeGroup { get; }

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
            : this(
                cardId,
                displayName,
                description,
                energyCost,
                castMode,
                targetKind,
                effectKind,
                power,
                minRange,
                maxRange,
                targetTerrain,
                durationTurns,
                aoeRadius,
                CardColor.Neutral,
                CardRole.Normal,
                CardTags.None,
                xpLevel: 0,
                maxCopies: 0,
                exhaustsOnPlay: false,
                triggerOnDraw: false,
                CasterWeaponRequirement.Any,
                areaShape: null,
                effects: null,
                blocksHandColor: null,
                blocksHandCastMode: null)
        {
        }

        private CardProfile(
            string cardId,
            string displayName,
            string description,
            int energyCost,
            CardCastMode castMode,
            CardTargetKind targetKind,
            CardEffectKind effectKind,
            int power,
            int minRange,
            int maxRange,
            TerrainType targetTerrain,
            int durationTurns,
            int aoeRadius,
            CardColor color,
            CardRole role,
            CardTags tags,
            int xpLevel,
            int maxCopies,
            bool exhaustsOnPlay,
            bool triggerOnDraw,
            CasterWeaponRequirement casterRequirement,
            CardAreaShape areaShape,
            IList<CardEffectAtom> effects,
            CardColor? blocksHandColor,
            CardCastMode? blocksHandCastMode,
            int configId = 0,
            int upgradeGroup = 0)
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

            if (xpLevel < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(xpLevel),
                    xpLevel,
                    "XP level cannot be negative.");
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

            Color = color;
            Role = role;
            Tags = tags;
            XpLevel = xpLevel;
            MaxCopies = maxCopies;
            ExhaustsOnPlay = exhaustsOnPlay;
            TriggerOnDraw = triggerOnDraw;
            CasterRequirement = casterRequirement;
            AreaShape = areaShape ?? CardAreaShape.Single();
            effectsView = new ReadOnlyCollection<CardEffectAtom>(
                effects != null && effects.Count > 0
                    ? effects
                    : SynthesizeDefaultEffects(effectKind, power, targetTerrain, durationTurns));
            BlocksHandColor = blocksHandColor;
            BlocksHandCastMode = blocksHandCastMode;
            ConfigId = configId;
            UpgradeGroup = upgradeGroup;
        }

        public static CardProfile CreateComposable(
            string cardId,
            string displayName,
            string description,
            int energyCost,
            CardCastMode castMode,
            CardTargetKind targetKind,
            CardColor color,
            IList<CardEffectAtom> effects,
            CardAreaShape areaShape = null,
            CardRole role = CardRole.Normal,
            CardTags tags = CardTags.None,
            int xpLevel = 0,
            int maxCopies = 2,
            bool exhaustsOnPlay = false,
            bool triggerOnDraw = false,
            CasterWeaponRequirement casterRequirement = CasterWeaponRequirement.Any,
            int minRange = 0,
            int maxRange = 0,
            int durationTurns = 1,
            CardColor? blocksHandColor = null,
            CardCastMode? blocksHandCastMode = null,
            int configId = 0,
            int upgradeGroup = 0)
        {
            int derivedPower = 0;
            if (effects != null && effects.Count > 0)
            {
                derivedPower = Math.Max(0, effects[0].Power);
            }

            int derivedAoeRadius = areaShape != null &&
                                   (areaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond ||
                                    areaShape.Kind == CardAreaShapeKind.SingleTarget)
                ? areaShape.Radius
                : 0;

            return new CardProfile(
                cardId,
                displayName,
                description,
                energyCost,
                castMode,
                targetKind,
                CardEffectKind.Composable,
                power: derivedPower,
                minRange: minRange,
                maxRange: maxRange,
                targetTerrain: TerrainType.Plain,
                durationTurns: durationTurns,
                aoeRadius: derivedAoeRadius,
                color: color,
                role: role,
                tags: tags,
                xpLevel: xpLevel,
                maxCopies: maxCopies,
                exhaustsOnPlay: exhaustsOnPlay,
                triggerOnDraw: triggerOnDraw,
                casterRequirement: casterRequirement,
                areaShape: areaShape ?? CardAreaShape.Single(),
                effects: effects ?? Array.Empty<CardEffectAtom>(),
                blocksHandColor: blocksHandColor,
                blocksHandCastMode: blocksHandCastMode,
                configId: configId,
                upgradeGroup: upgradeGroup);
        }

        private static IList<CardEffectAtom> SynthesizeDefaultEffects(
            CardEffectKind effectKind,
            int power,
            TerrainType targetTerrain,
            int durationTurns)
        {
            return effectKind switch
            {
                CardEffectKind.SetTerrain => targetTerrain == TerrainType.EmpowermentArray
                    ? new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.EmpowermentArray, durationTurns) }
                    : new[] { CardEffectAtom.ReplaceBaseTerrain(targetTerrain, durationTurns) },
                CardEffectKind.GrantShield => new[]
                {
                    CardEffectAtom.ApplyStatus(
                        UnitStatusType.Shield,
                        power,
                        durationTurns,
                        durationTurns <= 0 ? StatusScope.Permanent : (durationTurns == 1 ? StatusScope.FullTurn : StatusScope.MultiTurn),
                        StatusStackMode.Additive)
                },
                CardEffectKind.GrantTurnMovement => new[]
                {
                    CardEffectAtom.ApplyStatus(
                        UnitStatusType.MovementDelta,
                        power,
                        durationTurns,
                        durationTurns <= 0 ? StatusScope.Permanent : (durationTurns == 1 ? StatusScope.FullTurn : StatusScope.MultiTurn),
                        StatusStackMode.Additive)
                },
                CardEffectKind.MagicDamageNoCounter => new[]
                {
                    CardEffectAtom.MagicalDamage(power)
                },
                _ => Array.Empty<CardEffectAtom>()
            };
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
        public CardinalDirection? Direction { get; }
        public GridCoord? AnchorOverride { get; }

        private CardPlayTarget(
            UnitId? casterUnitId,
            UnitId? targetUnitId,
            GridCoord? targetGrid,
            GridCoord? casterDestination,
            CardinalDirection? direction = null,
            GridCoord? anchorOverride = null)
        {
            CasterUnitId = casterUnitId;
            TargetUnitId = targetUnitId;
            TargetGrid = targetGrid;
            CasterDestination = casterDestination;
            Direction = direction;
            AnchorOverride = anchorOverride;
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

        public static CardPlayTarget ForDirection(
            CardinalDirection direction,
            UnitId? casterUnitId = null,
            GridCoord? casterDestination = null,
            GridCoord? anchorOverride = null)
        {
            return new CardPlayTarget(
                casterUnitId,
                null,
                null,
                casterDestination,
                direction,
                anchorOverride);
        }

        public static CardPlayTarget ForSelf(
            UnitId? casterUnitId = null,
            GridCoord? casterDestination = null)
        {
            return new CardPlayTarget(casterUnitId, null, null, casterDestination);
        }
    }

    public readonly struct CardUnitHitResult
    {
        public UnitId UnitId { get; }
        public GridCoord Grid { get; }
        public int DamageDealt { get; }
        public int ShieldAbsorbed { get; }
        public int HealApplied { get; }
        public bool Defeated { get; }
        public UnitStatusType? AppliedStatus { get; }
        public int StatusAmount { get; }

        public CardUnitHitResult(
            UnitId unitId,
            GridCoord grid,
            int damageDealt = 0,
            int shieldAbsorbed = 0,
            int healApplied = 0,
            bool defeated = false,
            UnitStatusType? appliedStatus = null,
            int statusAmount = 0)
        {
            UnitId = unitId;
            Grid = grid;
            DamageDealt = damageDealt;
            ShieldAbsorbed = shieldAbsorbed;
            HealApplied = healApplied;
            Defeated = defeated;
            AppliedStatus = appliedStatus;
            StatusAmount = statusAmount;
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
        /// Actual HP damage dealt, shield granted, or movement bonus applied (primary target or aggregate).
        /// </summary>
        public int AppliedAmount { get; }
        public int ShieldAbsorbed { get; }
        public bool TargetDefeated { get; }
        public IReadOnlyList<CardUnitHitResult> UnitHits { get; }
        public IReadOnlyList<GridCoord> AffectedGrids { get; }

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
            GridCoord? casterDestination = null,
            IReadOnlyList<CardUnitHitResult> unitHits = null,
            IReadOnlyList<GridCoord> affectedGrids = null)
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
            UnitHits = unitHits ?? Array.Empty<CardUnitHitResult>();
            AffectedGrids = affectedGrids ?? Array.Empty<GridCoord>();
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
