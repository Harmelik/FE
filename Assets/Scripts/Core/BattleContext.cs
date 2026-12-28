
using System;
using System.Collections.Generic;

namespace FE.Core
{
    /// <summary>
    /// 战斗运行时
    /// </summary>
    public class BattleContext
    {
        private readonly List<BattleProgressionGainEvent> pendingProgressionEvents = new List<BattleProgressionGainEvent>();

        public BattleMap Map { get; }
        public BattleUnitController Units { get; }
        public IBattleRandom BattleRandom { get; }
        public BattleTurnController Turns { get; }
        public IBattleObjective Objective { get; }
        public BattleEnergyState Energy { get; }
        public BattleCardController Cards { get; }
        public BattleRulePipeline Rules { get; }
        public BattleCounterStore Counters { get; }
        public EnemyAiDifficultyRules EnemyAiRules { get; private set; }

        public void SetEnemyAiRules(EnemyAiDifficultyRules rules)
        {
            EnemyAiRules = rules ?? throw new ArgumentNullException(nameof(rules));
        }

        public void RecordProgressionGain(BattleProgressionGainEvent evt)
        {
            if (evt != null)
            {
                pendingProgressionEvents.Add(evt);
            }
        }

        public List<BattleProgressionGainEvent> DrainProgressionEvents()
        {
            if (pendingProgressionEvents.Count == 0)
            {
                return null;
            }

            var copy = new List<BattleProgressionGainEvent>(pendingProgressionEvents);
            pendingProgressionEvents.Clear();
            return copy;
        }

        public BattleContext(
            BattleMap map,
            BattleUnitController units,
            IBattleRandom battleRandom,
            BattleTurnController turns,
            IBattleObjective objective = null,
            BattleEnergyState energy = null,
            BattleCardController cards = null,
            BattleRulePipeline rules = null,
            BattleCounterStore counters = null,
            EnemyAiDifficultyRules enemyAiRules = null)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Units = units ?? throw new ArgumentNullException(nameof(units));
            BattleRandom = battleRandom ??
                throw new ArgumentNullException(nameof(battleRandom));
            Turns = turns ?? throw new ArgumentNullException(nameof(turns));
            Objective = objective ?? new RoutBattleObjective();
            Energy = energy ?? new BattleEnergyState();
            Cards = cards ?? new BattleCardController();
            Rules = rules ?? new BattleRulePipeline();
            Counters = counters ?? new BattleCounterStore();
            EnemyAiRules = enemyAiRules ?? EnemyAiDifficultyRules.Hard;

            if (Cards.HasDeck && !Cards.IsInitialized)
            {
                Cards.InitializeForBattle(BattleRandom, this);
            }
        }
    }
}

