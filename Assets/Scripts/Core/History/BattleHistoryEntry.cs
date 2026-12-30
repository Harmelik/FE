using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct BattleHistoryStep
    {
        public BattleHistoryActionType ActionType { get; }
        public UnitId? TargetUnitId { get; }
        public GridCoord? Destination { get; }
        public bool InterruptedByTrap { get; }
        public CombatAttackResult? AttackResult { get; }
        public UseConsumableResult? ItemUseResult { get; }
        public HealAllyResult? HealAllyResult { get; }

        public BattleHistoryStep(
            BattleHistoryActionType actionType,
            UnitId? targetUnitId,
            GridCoord? destination,
            CombatAttackResult? attackResult,
            UseConsumableResult? itemUseResult = null,
            HealAllyResult? healAllyResult = null,
            bool interruptedByTrap = false)
        {
            ActionType = actionType;
            TargetUnitId = targetUnitId;
            Destination = destination;
            InterruptedByTrap = interruptedByTrap;
            AttackResult = attackResult;
            ItemUseResult = itemUseResult;
            HealAllyResult = healAllyResult;
        }
    }

    public sealed class BattleHistoryEntry
    {
        private readonly BattleHistoryStep[] steps;

        public BattleHistoryKind Kind { get; }
        public BattleSnapshot BeforeState { get; }
        public int TurnNumber => BeforeState.TurnNumber;
        public UnitId? ActorUnitId { get; }
        public Faction? ActorFaction { get; }
        public BattlePhaseTransitionResult? PhaseTransition { get; }
        public CardPlayResult? CardPlayResult { get; }
        public ReadOnlyCollection<BattleHistoryStep> Steps { get; }
        public bool InterruptedByTrap => steps.Length > 0 && steps[steps.Length - 1].InterruptedByTrap;
        public BattleHistoryActionType PrimaryActionType =>
            Kind == BattleHistoryKind.PhaseTransition
                ? BattleHistoryActionType.PhaseTransition
                : Kind == BattleHistoryKind.CardPlay
                    ? BattleHistoryActionType.PlayCard
                    : steps.Length > 0
                        ? steps[steps.Length - 1].ActionType
                        : BattleHistoryActionType.Other;
        public UnitId? TargetUnitId =>
            Kind == BattleHistoryKind.CardPlay && CardPlayResult.HasValue
                ? CardPlayResult.Value.TargetUnitId
                : steps.Length > 0
                    ? steps[steps.Length - 1].TargetUnitId
                    : null;
        public GridCoord? Destination =>
            Kind == BattleHistoryKind.CardPlay && CardPlayResult.HasValue
                ? CardPlayResult.Value.TargetGrid
                : steps.Length > 0
                    ? steps[steps.Length - 1].Destination
                    : null;
        public CombatAttackResult? AttackResult =>
            steps.Length > 0
                ? steps[steps.Length - 1].AttackResult
                : null;
        public UseConsumableResult? ItemUseResult =>
            steps.Length > 0
                ? steps[steps.Length - 1].ItemUseResult
                : null;
        public HealAllyResult? HealAllyResult =>
            steps.Length > 0 ? steps[steps.Length - 1].HealAllyResult : null;

        internal BattleHistoryEntry(
            BattleHistoryKind kind,
            BattleSnapshot beforeState,
            UnitId? actorUnitId,
            Faction? actorFaction,
            BattleHistoryStep[] steps,
            BattlePhaseTransitionResult? phaseTransition = null,
            CardPlayResult? cardPlayResult = null)
        {
            if (beforeState == null)
            {
                throw new ArgumentNullException(nameof(beforeState));
            }

            if (kind == BattleHistoryKind.UnitAction &&
                (!actorUnitId.HasValue || !actorFaction.HasValue))
            {
                throw new ArgumentException(
                    "Unit history entries require an actor.");
            }

            if (kind == BattleHistoryKind.PhaseTransition &&
                !phaseTransition.HasValue)
            {
                throw new ArgumentException(
                    "Phase history entries require transition data.");
            }

            if (kind == BattleHistoryKind.CardPlay &&
                !cardPlayResult.HasValue)
            {
                throw new ArgumentException(
                    "Card play history entries require card play result data.");
            }

            this.steps = steps ?? Array.Empty<BattleHistoryStep>();
            Kind = kind;
            BeforeState = beforeState;
            ActorUnitId = actorUnitId;
            ActorFaction = actorFaction;
            PhaseTransition = phaseTransition;
            CardPlayResult = cardPlayResult;
            Steps = Array.AsReadOnly(this.steps);
        }
    }
}
