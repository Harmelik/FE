using System;

namespace FE.Core
{
    public enum EnemyAiActionPolicy
    {
        Attack = 1, AttackStationary = 2, HealAndSupport = 3, MoveOnly = 4,
        LootAndEscape = 5, RazeVillage = 6, RushDefendPoint = 7
    }

    public enum EnemyAiMovePolicy
    {
        Aggressive = 1, Guard1Turn = 2, Guard2Turn = 3, Stationary = 4, ActivateOnTurn = 5
    }

    // Immutable values can safely be shared by the live battle and its snapshots.
    public sealed class EnemyAiDifficultyRules
    {
        public static readonly EnemyAiDifficultyRules Hard = new EnemyAiDifficultyRules();

        public int DifficultyId { get; }
        public bool DynamicActionOrder { get; }
        public bool CoordinatedLethal { get; }
        public bool IgnoreZeroDamageTargets { get; }

        public EnemyAiDifficultyRules(bool dynamicActionOrder = true, bool coordinatedLethal = true,
            bool ignoreZeroDamageTargets = false, int difficultyId = 2)
        {
            DifficultyId = difficultyId;
            DynamicActionOrder = dynamicActionOrder;
            CoordinatedLethal = coordinatedLethal;
            IgnoreZeroDamageTargets = ignoreZeroDamageTargets;
        }
    }

    public sealed class EnemyAiProfile
    {
        public static readonly EnemyAiProfile Default = new EnemyAiProfile();

        public EnemyAiActionPolicy ActionPolicy { get; }
        public EnemyAiMovePolicy MovePolicy { get; }
        public int AiGroupId { get; }
        public int AiActivateTurn { get; }
        public int RecoveryThresholdPercent { get; }
        public bool AllowRetreatToHeal { get; }
        public int HealAllyRange { get; }
        public int HealAllyPower { get; }
        public bool IsStationary => MovePolicy == EnemyAiMovePolicy.Stationary ||
                                    ActionPolicy == EnemyAiActionPolicy.AttackStationary;

        public EnemyAiProfile(
            EnemyAiActionPolicy actionPolicy = EnemyAiActionPolicy.Attack,
            EnemyAiMovePolicy movePolicy = EnemyAiMovePolicy.Aggressive,
            int aiGroupId = 0, int aiActivateTurn = 0, int recoveryThresholdPercent = 0,
            bool allowRetreatToHeal = false, int healAllyRange = 0, int healAllyPower = 0)
        {
            ActionPolicy = actionPolicy;
            MovePolicy = movePolicy;
            AiGroupId = Math.Max(0, aiGroupId);
            AiActivateTurn = Math.Max(0, aiActivateTurn);
            RecoveryThresholdPercent = Math.Max(0, Math.Min(100, recoveryThresholdPercent));
            AllowRetreatToHeal = allowRetreatToHeal;
            HealAllyRange = Math.Max(0, healAllyRange);
            HealAllyPower = Math.Max(0, healAllyPower);
        }
    }
}
