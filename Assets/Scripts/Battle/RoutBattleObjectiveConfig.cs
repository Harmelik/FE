using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    [CreateAssetMenu(
        fileName = "RoutObjective",
        menuName = "FE/Battle/Objectives/Rout")]
    public sealed class RoutBattleObjectiveConfig :
        BattleObjectiveConfig
    {
        public override BattleObjectiveKind Kind =>
            BattleObjectiveKind.Rout;

        public override IBattleObjective CreateRuntimeObjective()
        {
            return new RoutBattleObjective();
        }
    }
}
