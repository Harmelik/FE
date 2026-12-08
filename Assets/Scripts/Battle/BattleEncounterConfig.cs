using FE.Core;
using System.Collections.Generic;
using UnityEngine;

namespace FE.Battle
{
    /// <summary>
    /// 单个战场的部署设置，保存战场上开局时的全部敌我方配置和角色数据信息
    /// </summary>
    [CreateAssetMenu(
    fileName = "BattleEncounterConfig",
    menuName = "FE/Battle/Battle Encounter Config")]
    public class BattleEncounterConfig : ScriptableObject
    {
        [SerializeField] private BattleMapConfig mapConfig;
        [SerializeField] private BattleObjectiveConfig objectiveConfig;
        [SerializeField] private BattleDeckConfig deckConfig;

        [SerializeField]
        private List<UnitDeploymentData> playerDeployments =
            new List<UnitDeploymentData>();

        [SerializeField]
        private List<UnitDeploymentData> enemyDeployments =
            new List<UnitDeploymentData>();

        public BattleMapConfig MapConfig => mapConfig;
        public BattleObjectiveConfig ObjectiveConfig =>
            objectiveConfig;
        public BattleDeckConfig DeckConfig => deckConfig;

        public IReadOnlyList<UnitDeploymentData> PlayerDeployments =>
            playerDeployments;

        public IReadOnlyList<UnitDeploymentData> EnemyDeployments =>
            enemyDeployments;

        private void OnValidate()
        {
            if (objectiveConfig == null)
            {
                Debug.LogWarning(
                    $"{name}: objectiveConfig is not assigned.",
                    this);
                return;
            }

            if (objectiveConfig.Kind !=
                BattleObjectiveKind.DefeatBoss)
            {
                return;
            }

            bool hasBoss = false;
            foreach (UnitDeploymentData deployment in
                     enemyDeployments)
            {
                if (deployment != null && deployment.IsBoss)
                {
                    hasBoss = true;
                    break;
                }
            }

            if (!hasBoss)
            {
                Debug.LogWarning(
                    $"{name}: DefeatBoss requires at least one " +
                    "enemy deployment marked as boss.",
                    this);
            }
        }
    }
}

