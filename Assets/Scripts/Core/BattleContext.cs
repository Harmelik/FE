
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

        public Config.StageConfig Stage { get; }
        public IReadOnlyList<GridCoord> EnemyEscapeGrids { get; }
        public int TurnLimit { get; }
        internal int LastPlayableTurn
        {
            get
            {
                int limit = TurnLimit > 0 ? TurnLimit : int.MaxValue;
                return Objective is DefendBattleObjective defense ? Math.Min(limit, defense.RequiredTurns) : limit;
            }
        }

        // A terminal phase transition advances the internal clock without starting a playable turn.
        public int TurnCount => Math.Min(Turns.TurnNumber, LastPlayableTurn);
        internal int RewindCount { get; set; }
        public BattleMapEventState MapEvents { get; internal set; }
        internal bool VictorySettled { get; set; }
        internal CampaignRosterState LaunchRoster { get; set; }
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

        internal BattleProgressionGainEvent[] CaptureProgressionEvents() => pendingProgressionEvents.ToArray();

        internal void RestoreProgressionEvents(BattleProgressionGainEvent[] events)
        {
            pendingProgressionEvents.Clear();
            pendingProgressionEvents.AddRange(events);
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
            EnemyAiDifficultyRules enemyAiRules = null,
            Config.StageConfig stage = null,
            int turnLimit = 0)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Units = units ?? throw new ArgumentNullException(nameof(units));
            BattleRandom = battleRandom ??
                throw new ArgumentNullException(nameof(battleRandom));
            Turns = turns ?? throw new ArgumentNullException(nameof(turns));
            Stage = stage;
            EnemyEscapeGrids = stage == null ? Array.Empty<GridCoord>()
                : stage.EnemyEscapeGrids.ConvertAll(g => new GridCoord(g.X, g.Y)).AsReadOnly();
            TurnLimit = stage?.TurnLimit ?? turnLimit;
            Objective = objective ?? (stage == null ? new RoutBattleObjective() : LubanBattleFactory.CreateObjective(stage));
            int nextId = 0;
            foreach (BattleUnit u in units.AllUnits) nextId = Math.Max(nextId, u.Id.Value + 1);
            MapEvents = new BattleMapEventState(stage, nextId);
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

