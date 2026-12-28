namespace FE.Core
{
    public sealed class BattleCommandResult
    {
        public bool IsSuccess { get; }
        public string ErrorMessage { get; }
        public CombatAttackResult? AttackResult { get; }
        public BattlePhaseTransitionResult? PhaseTransition { get; }
        public CardPlayResult? CardPlayResult { get; }
        public UseConsumableResult? ItemUseResult { get; }
        public HealAllyResult? HealAllyResult { get; }
        public MovementTrapTriggerResult? TrapTrigger { get; }
        public BattleOutcomeResult? BattleOutcome { get; }

        private BattleCommandResult(
            bool isSuccess,
            string errorMessage,
            CombatAttackResult? attackResult,
            BattlePhaseTransitionResult? phaseTransition,
            CardPlayResult? cardPlayResult,
            BattleOutcomeResult? battleOutcome,
            UseConsumableResult? itemUseResult = null,
            MovementTrapTriggerResult? trapTrigger = null,
            HealAllyResult? healAllyResult = null)
        {
            IsSuccess = isSuccess;
            ErrorMessage = errorMessage;
            AttackResult = attackResult;
            PhaseTransition = phaseTransition;
            CardPlayResult = cardPlayResult;
            BattleOutcome = battleOutcome;
            ItemUseResult = itemUseResult;
            TrapTrigger = trapTrigger;
            HealAllyResult = healAllyResult;
        }

        public static BattleCommandResult Success()
        {
            return new BattleCommandResult(
                true,
                string.Empty,
                null,
                null,
                null,
                null);
        }

        public static BattleCommandResult Success(
            CombatAttackResult attackResult)
        {
            return new BattleCommandResult(
                true,
                string.Empty,
                attackResult,
                null,
                null,
                null);
        }

        public static BattleCommandResult Success(
            BattlePhaseTransitionResult phaseTransition)
        {
            return new BattleCommandResult(
                true,
                string.Empty,
                null,
                phaseTransition,
                null,
                null);
        }

        public static BattleCommandResult Success(
            CardPlayResult cardPlayResult)
        {
            return new BattleCommandResult(
                true,
                string.Empty,
                null,
                null,
                cardPlayResult,
                null);
        }

        public static BattleCommandResult Success(
            UseConsumableResult itemUseResult)
        {
            return new BattleCommandResult(
                true,
                string.Empty,
                null,
                null,
                null,
                null,
                itemUseResult);
        }

        public static BattleCommandResult Success(
            MovementTrapTriggerResult trapTrigger)
        {
            return new BattleCommandResult(
                true,
                string.Empty,
                null,
                null,
                null,
                null,
                null,
                trapTrigger);
        }

        public static BattleCommandResult Success(HealAllyResult healAllyResult)
        {
            return new BattleCommandResult(true, string.Empty, null, null, null, null,
                healAllyResult: healAllyResult);
        }

        public static BattleCommandResult Failure(string errorMessage)
        {
            return new BattleCommandResult(
                false,
                errorMessage,
                null,
                null,
                null,
                null);
        }

        public BattleCommandResult WithBattleOutcome(
            BattleOutcomeResult battleOutcome)
        {
            return new BattleCommandResult(
                IsSuccess,
                ErrorMessage,
                AttackResult,
                PhaseTransition,
                CardPlayResult,
                battleOutcome,
                ItemUseResult,
                TrapTrigger,
                HealAllyResult);
        }
    }
}
