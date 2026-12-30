using System;
using System.Collections.Generic;

namespace FE.Core
{
    public sealed class BattleCommandProcessor
    {
        private readonly BattleContext context;
        private UnitActionTransaction activeUnitAction;

        public BattleHistoryService History { get; }
        public int RewindCount => context.RewindCount;
        public int MaxRewinds { get; }
        public int RemainingRewinds => MaxRewinds < 0 ? int.MaxValue : Math.Max(0, MaxRewinds - RewindCount);
        public bool CanRewind => !context.VictorySettled && (MaxRewinds < 0 || RewindCount < MaxRewinds);
        public event Action<BattleContext> StateChanged;
        public event Action<IReadOnlyList<BattleProgressionGainEvent>> ProgressionGained;

        public BattleCommandProcessor(BattleContext context, int maxRewinds = -1)
        {
            this.context = context ??
                throw new ArgumentNullException(nameof(context));
            MaxRewinds = maxRewinds;
            History = new BattleHistoryService(context, maxRewinds);
            History.Rewound += () =>
            {
                CancelUnitAction();
                StateChanged?.Invoke(context);
            };
        }

        public bool BeginUnitAction(UnitId unitId)
        {
            if (activeUnitAction != null)
            {
                return activeUnitAction.UnitId == unitId;
            }

            BattleUnit unit = context.Units.GetUnitById(unitId);
            if (unit == null || !unit.IsOnBoard)
            {
                return false;
            }

            activeUnitAction = new UnitActionTransaction(
                unit.Id,
                unit.Fac,
                BattleSnapshotService.Capture(context));
            return true;
        }

        public bool CommitUnitAction()
        {
            if (activeUnitAction == null ||
                activeUnitAction.Steps.Count == 0)
            {
                return false;
            }

            History.RecordUnitAction(
                activeUnitAction.BeforeState,
                activeUnitAction.UnitId,
                activeUnitAction.Faction,
                activeUnitAction.Steps);
            activeUnitAction = null;
            return true;
        }

        public void CancelUnitAction()
        {
            activeUnitAction = null;
        }

        public bool TryRewindToBefore(int historyIndex) => History.TryRewindToBefore(historyIndex);

        public BattleCommandResult Execute(IBattleCommand command)
        {
            if (context.VictorySettled)
                return BattleCommandResult.Failure("The battle was already settled.");

            if (command == null)
            {
                return BattleCommandResult.Failure(
                    "Cannot execute a null battle command.");
            }

            BattleCommandHistoryDescriptor? descriptor =
                command is IBattleHistoryCommand historyCommand
                    ? (BattleCommandHistoryDescriptor?)
                      historyCommand.GetHistoryDescriptor()
                    : null;

            UnitActionTransaction transaction = null;
            bool createdAutomaticTransaction = false;
            bool mergedCardIntoActiveUnitAction = false;
            BattleSnapshot phaseSnapshot = null;
            BattleSnapshot cardPlaySnapshot = null;

            if (descriptor.HasValue)
            {
                if (descriptor.Value.Kind ==
                    BattleHistoryKind.UnitAction)
                {
                    if (!TryPrepareUnitTransaction(
                            descriptor.Value,
                            out transaction,
                            out createdAutomaticTransaction,
                            out string transactionError))
                    {
                        return BattleCommandResult.Failure(
                            transactionError);
                    }
                }
                else if (descriptor.Value.Kind ==
                         BattleHistoryKind.CardPlay)
                {
                    if (activeUnitAction != null)
                    {
                        if (command is PlayCardCommand playCmd &&
                            playCmd.Target.CasterUnitId.HasValue &&
                            playCmd.Target.CasterUnitId.Value == activeUnitAction.UnitId)
                        {
                            // Merge UnitSkill card play into the unit's open transaction (e.g. Trade -> UnitSkill)
                            cardPlaySnapshot = activeUnitAction.BeforeState;
                            mergedCardIntoActiveUnitAction = true;
                        }
                        else
                        {
                            return BattleCommandResult.Failure(
                                "Cannot play a card while a unit action is open.");
                        }
                    }
                    else
                    {
                        cardPlaySnapshot =
                            BattleSnapshotService.Capture(context);
                    }
                }
                else
                {
                    if (activeUnitAction != null)
                    {
                        return BattleCommandResult.Failure(
                            "Cannot change phase while a unit action is open.");
                    }

                    phaseSnapshot =
                        BattleSnapshotService.Capture(context);
                }
            }

            BattleCommandResult result = command.Execute(context);

            if (!result.IsSuccess ||
                context.Turns.CurrentPhase == BattlePhase.BattleEnded)
            {
                if (createdAutomaticTransaction)
                {
                    activeUnitAction = null;
                }

                return result;
            }

            if (descriptor?.ActorUnitId is UnitId actorId &&
                context.Units.GetUnitById(actorId) is BattleUnit actor && actor.Fac == Faction.Player)
                BattleReinforcementService.OnPlayerLanding(context, actor.CurGrid);

            foreach (var unit in context.Units.AllUnits)
                if (unit.Fac == Faction.Enemy && unit.IsBoss && unit.IsDead)
                    context.MapEvents.Trigger(Config.StageDialogueTriggerCfg.BossDefeated, unit.CharacterConfigId);
            BattleReinforcementService.CancelStoppedWaves(context);

            // Latch entry on a committed player move, even if another action later
            // removes the intruder from the guard's reach. History owns the prior state.
            if (context.Turns.CurrentPhase == BattlePhase.PlayerPhase || result.PhaseTransition.HasValue)
                EnemyAiAggro.Refresh(context);

            if (BattleOutcomeQuery.TryEvaluate(
                    context,
                    out BattleOutcomeResult outcome))
            {
                if (outcome.Reason == BattleOutcomeReason.Seized)
                    context.MapEvents.Trigger(Config.StageDialogueTriggerCfg.SeizeVictory);
                context.Turns.EndBattle(outcome);
                result = result.WithBattleOutcome(outcome);
            }

            if (descriptor.HasValue)
            {
                if (descriptor.Value.Kind ==
                    BattleHistoryKind.UnitAction &&
                    transaction != null)
                {
                    transaction.Steps.Add(
                        CreateStep(
                            descriptor.Value,
                            result));

                    BattleUnit txActor = context.Units.GetUnitById(transaction.UnitId);
                    bool actorFinishedTurn = txActor == null || !txActor.IsOnBoard || txActor.HasActed;
                    if (createdAutomaticTransaction || actorFinishedTurn)
                    {
                        CommitUnitAction();
                    }
                }
                else if (descriptor.Value.Kind ==
                         BattleHistoryKind.PhaseTransition &&
                         phaseSnapshot != null &&
                         result.IsSuccess &&
                         result.PhaseTransition.HasValue)
                {
                    History.RecordPhaseTransition(
                        phaseSnapshot,
                        result.PhaseTransition.Value);
                }
                else if (descriptor.Value.Kind == BattleHistoryKind.CardPlay &&
                         cardPlaySnapshot != null && result.TrapTrigger is MovementTrapTriggerResult trap)
                {
                    // The trap ends the action before a card or energy is consumed.
                    var steps = activeUnitAction?.Steps ?? new List<BattleHistoryStep>();
                    steps.Add(CreateStep(descriptor.Value, result));
                    History.RecordUnitAction(cardPlaySnapshot, trap.UnitId, Faction.Player, steps);
                    activeUnitAction = null;
                }
                else if (descriptor.Value.Kind ==
                         BattleHistoryKind.CardPlay &&
                         cardPlaySnapshot != null &&
                         result.IsSuccess &&
                         result.CardPlayResult.HasValue)
                {
                    IReadOnlyList<BattleHistoryStep> priorSteps = mergedCardIntoActiveUnitAction && activeUnitAction != null
                        ? activeUnitAction.Steps
                        : null;
                    History.RecordCardPlay(
                        cardPlaySnapshot,
                        result.CardPlayResult.Value,
                        priorSteps);
                    if (mergedCardIntoActiveUnitAction)
                    {
                        activeUnitAction = null;
                    }
                }
            }

            if (context.Turns.CurrentPhase ==
                    BattlePhase.BattleEnded &&
                activeUnitAction != null)
            {
                CommitUnitAction();
            }

            List<BattleProgressionGainEvent> gains = context.DrainProgressionEvents();
            if (gains != null && gains.Count > 0)
            {
                ProgressionGained?.Invoke(gains);
            }

            StateChanged?.Invoke(context);
            return result;
        }

        private bool TryPrepareUnitTransaction(
            BattleCommandHistoryDescriptor descriptor,
            out UnitActionTransaction transaction,
            out bool createdAutomaticTransaction,
            out string error)
        {
            transaction = null;
            createdAutomaticTransaction = false;
            error = string.Empty;

            if (!descriptor.ActorUnitId.HasValue)
            {
                error = "Unit action history has no actor.";
                return false;
            }

            UnitId actorId = descriptor.ActorUnitId.Value;

            if (activeUnitAction != null)
            {
                if (activeUnitAction.UnitId != actorId)
                {
                    error =
                        $"Unit action transaction belongs to " +
                        $"{activeUnitAction.UnitId}, not {actorId}.";
                    return false;
                }

                transaction = activeUnitAction;
                return true;
            }

            BattleUnit actor =
                context.Units.GetUnitById(actorId);
            if (actor == null || !actor.IsOnBoard)
            {
                return true;
            }

            transaction = new UnitActionTransaction(
                actor.Id,
                actor.Fac,
                BattleSnapshotService.Capture(context));
            activeUnitAction = transaction;
            createdAutomaticTransaction = true;
            return true;
        }

        private BattleHistoryStep CreateStep(
            BattleCommandHistoryDescriptor descriptor,
            BattleCommandResult result)
        {
            var destination = descriptor.Destination;
            if (destination.HasValue && descriptor.ActorUnitId is UnitId actorId)
                destination = context.Units.GetUnitById(actorId)?.CurGrid ?? destination;
            return new BattleHistoryStep(
                descriptor.ActionType,
                descriptor.TargetUnitId,
                result.TrapTrigger?.TrapGrid ?? destination,
                result.AttackResult,
                result.ItemUseResult,
                result.HealAllyResult,
                result.TrapTrigger?.Interrupted == true);
        }

        private sealed class UnitActionTransaction
        {
            public UnitId UnitId { get; }
            public Faction Faction { get; }
            public BattleSnapshot BeforeState { get; }
            public List<BattleHistoryStep> Steps { get; } = new();

            public UnitActionTransaction(
                UnitId unitId,
                Faction faction,
                BattleSnapshot beforeState)
            {
                UnitId = unitId;
                Faction = faction;
                BeforeState = beforeState;
            }
        }
    }
}
