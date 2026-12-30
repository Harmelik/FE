#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public static class BattleAiDebugOptions
    {
        private static bool show;
        private static int difficulty;
        public static event Action Changed;

        public static bool ShowEnemyAiDebugInfo
        {
            get => show;
            set
            {
                if (show == value) return;
                show = value;
                Changed?.Invoke();
            }
        }

        public static int DifficultyOverrideId
        {
            get => difficulty;
            set
            {
                if (value < 0 || value > 3 || difficulty == value) return;
                difficulty = value;
                Changed?.Invoke();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            show = false;
            difficulty = 0;
            Changed = null;
        }

        public static void ToggleInfo() => ShowEnemyAiDebugInfo = !show;
        public static void CycleDifficulty() => DifficultyOverrideId = (difficulty + 1) % 4;
        public static string DifficultyLabel => difficulty switch
        {
            1 => "普通", 2 => "困难", 3 => "疯狂", _ => "随关卡"
        };

        internal static string Describe(BattleUnit unit)
        {
            EnemyAiProfile profile = unit.AiProfile;
            string action = profile.ActionPolicy switch
            {
                EnemyAiActionPolicy.AttackStationary => "原地攻击",
                EnemyAiActionPolicy.HealAndSupport => "治疗",
                EnemyAiActionPolicy.LootAndEscape => "偷箱逃跑",
                EnemyAiActionPolicy.RazeVillage => "毁村",
                EnemyAiActionPolicy.RushDefendPoint => "强突防线",
                EnemyAiActionPolicy.MoveOnly => "仅移动",
                _ => "攻击"
            };
            string move = profile.MovePolicy switch
            {
                EnemyAiMovePolicy.Stationary => "固守",
                EnemyAiMovePolicy.Guard1Turn => "警戒1",
                EnemyAiMovePolicy.Guard2Turn => "警戒2",
                EnemyAiMovePolicy.ActivateOnTurn => $"第{profile.AiActivateTurn}回合",
                _ => "主动"
            };
            return $"[AI调试] {action}/{move} 组{profile.AiGroupId} 激活{(unit.IsAiAggroActivated ? "是" : "否")}" +
                   $" 回复{(unit.IsInRecoveryMode ? "是" : "否")}  F9 {DifficultyLabel}";
        }
    }
}
#endif
