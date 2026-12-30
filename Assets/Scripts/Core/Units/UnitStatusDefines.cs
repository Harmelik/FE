using System;

namespace FE.Core
{
    public enum UnitStatusType
    {
        Shield,
        MovementDelta,
        Rooted,
        PercentMaxHpDot,
        NextStrikeDamageBonus,
        NextStrikeCritBonus,
        AttackSpeedBonus,
        Poisoned,
        ApplyPoisonOnHit,
        Broken,
        PAtkDelta,
        MAtkDelta,
        PhyDefDelta,
        MagicDefDelta,
        AllStatsDelta,
        Burning
    }

    public enum StatusScope
    {
        FullTurn,
        MultiTurn,
        NextStrike,
        Permanent
    }

    public enum StatusStackMode
    {
        Additive,
        Unique,
        RefreshDuration
    }

    /// <summary>
    /// Immutable runtime status or modifier entry attached to a BattleUnit.
    /// </summary>
    public readonly struct UnitStatusInstance
    {
        public UnitStatusType Type { get; }
        public int Value { get; }
        /// <summary>
        /// Duration in turns. Values &lt;= 0 or StatusScope.Permanent never expire by turn tick.
        /// </summary>
        public int RemainingTurns { get; }
        public StatusScope Scope { get; }
        public StatusStackMode StackMode { get; }
        public string SourceId { get; }
        public bool CanKill { get; }
        public bool IsPermanent => Scope == StatusScope.Permanent || RemainingTurns <= 0;

        public UnitStatusInstance(
            UnitStatusType type,
            int value = 0,
            int remainingTurns = 1,
            StatusScope scope = StatusScope.FullTurn,
            StatusStackMode stackMode = StatusStackMode.Additive,
            string sourceId = "",
            bool canKill = true)
        {
            Type = type;
            Value = value;
            RemainingTurns = scope == StatusScope.Permanent ? 0 : remainingTurns;
            Scope = scope;
            StackMode = stackMode;
            SourceId = sourceId ?? string.Empty;
            CanKill = canKill;
        }

        public UnitStatusInstance WithValue(int nextValue)
        {
            return new UnitStatusInstance(
                Type,
                nextValue,
                RemainingTurns,
                Scope,
                StackMode,
                SourceId,
                CanKill);
        }

        public UnitStatusInstance WithRemainingTurns(int nextRemainingTurns)
        {
            return new UnitStatusInstance(
                Type,
                Value,
                nextRemainingTurns,
                Scope,
                StackMode,
                SourceId,
                CanKill);
        }
    }

    public readonly struct TurnStartStatusEvent
    {
        public UnitId UnitId { get; }
        public GridCoord Grid { get; }
        public UnitStatusType StatusType { get; }
        public int DamageDealt { get; }
        public int ShieldAbsorbed { get; }
        public bool UnitDefeated { get; }

        public TurnStartStatusEvent(
            UnitId unitId,
            GridCoord grid,
            UnitStatusType statusType,
            int damageDealt,
            int shieldAbsorbed,
            bool unitDefeated)
        {
            UnitId = unitId;
            Grid = grid;
            StatusType = statusType;
            DamageDealt = damageDealt;
            ShieldAbsorbed = shieldAbsorbed;
            UnitDefeated = unitDefeated;
        }
    }
}
