using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    [CreateAssetMenu(
        fileName = "DefeatBossObjective",
        menuName = "FE/Battle/Objectives/Defeat Boss")]
    public sealed class DefeatBossBattleObjectiveConfig :
        BattleObjectiveConfig
    {
        public override BattleObjectiveKind Kind =>
            BattleObjectiveKind.DefeatBoss;

        public override IBattleObjective CreateRuntimeObjective()
        {
            return new DefeatBossBattleObjective();
        }
    }
}
