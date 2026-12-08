using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    public abstract class BattleObjectiveConfig :
        ScriptableObject
    {
        public abstract BattleObjectiveKind Kind { get; }
        public abstract IBattleObjective CreateRuntimeObjective();
    }
}
