using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public enum MapInteractableStatus { Intact, Claimed, Destroyed, Stolen, Lost }
    public enum EnemyMapEventKind { ChestStolen, ChestRecovered, Escaped, VillageDestroyed }

    public readonly struct EnemyMapEvent
    {
        public EnemyMapEventKind Kind { get; }
        public int TurnNumber { get; }
        public UnitId EnemyUnitId { get; }
        public GridCoord Grid { get; }
        public int? InteractableId { get; }
        public UnitId? KillerUnitId { get; }
        public int ConvoyItemCount { get; }

        internal EnemyMapEvent(EnemyMapEventKind kind, int turn, BattleUnit enemy, int? pointId, UnitId? killer, int convoyItemCount)
        {
            Kind = kind;
            TurnNumber = turn;
            EnemyUnitId = enemy.Id;
            Grid = enemy.CurGrid;
            InteractableId = pointId;
            KillerUnitId = killer;
            ConvoyItemCount = convoyItemCount;
        }
    }
    public enum ReinforcementStatus { Pending, Triggered, Spawned, Cancelled }

    public sealed class MapInteractable
    {
        public StageInteractableConfig Config { get; }
        public int Id => Config.Id;
        public GridCoord Grid => new GridCoord(Config.X, Config.Y);
        public MapInteractableStatus Status { get; internal set; }
        internal MapInteractable(StageInteractableConfig config) => Config = config;
        internal MapInteractable Copy() => (MapInteractable)MemberwiseClone();
    }

    public sealed class BattleLootLedger
    {
        public int EarnedGold { get; internal set; }
        public int PendingBonusXpCap { get; internal set; }
        internal readonly List<int> Weapons = new();
        internal readonly List<ConsumableBackpackEntry> Items = new();
        internal readonly List<int> Cards = new();
        public IReadOnlyList<int> PendingConvoyWeapons => Weapons;
        public IReadOnlyList<int> PendingConvoyItems => Items.ConvertAll(item => item.ItemId);
        public IReadOnlyList<int> PendingUnlockedCardIds => Cards;

        internal BattleLootLedger Copy()
        {
            var copy = new BattleLootLedger { EarnedGold = EarnedGold, PendingBonusXpCap = PendingBonusXpCap };
            copy.Weapons.AddRange(Weapons);
            copy.Items.AddRange(Items);
            copy.Cards.AddRange(Cards);
            return copy;
        }
    }

    // One record per spawn, so a partially blocked wave can retry just its missing members.
    public sealed class ReinforcementState
    {
        public StageReinforcementConfig Config { get; }
        public int WaveId => Config.WaveId;
        public ReinforcementStatus Status { get; internal set; }
        public UnitId? SpawnedUnitId { get; internal set; }
        public GridCoord SpawnGrid { get; internal set; }
        public int SpawnTurn { get; internal set; }
        internal ReinforcementState(StageReinforcementConfig config) => Config = config;
        internal ReinforcementState Copy() => (ReinforcementState)MemberwiseClone();
    }

    public sealed class BattleMapEventState
    {
        internal HashSet<int> AlertedGroups { get; } = new();
        private readonly HashSet<int> triggered = new();
        private readonly List<StageDialogueConfig> dialogueLog = new();
        private readonly List<EnemyMapEvent> enemyActionLog = new();
        public IReadOnlyList<EnemyMapEvent> EnemyActionLog => enemyActionLog;
        public IReadOnlyCollection<int> TriggeredDialogueIds => triggered;
        public IReadOnlyList<StageDialogueConfig> DialogueLog => dialogueLog;
        public IReadOnlyList<MapInteractable> Interactables { get; }
        public IReadOnlyList<ReinforcementState> Reinforcements { get; }
        public BattleLootLedger Loot { get; }
        internal int LastEnemyPhaseTurn { get; set; }
        public int NextDynamicUnitId { get; internal set; }
        public GridCoord? SeizedGrid { get; internal set; }
        public GridCoord? BreachedGrid { get; internal set; }
        private readonly StageConfig stage;

        internal BattleMapEventState(StageConfig stage, int nextId)
        {
            this.stage = stage;
            NextDynamicUnitId = nextId;
            Loot = new BattleLootLedger();
            Interactables = stage?.Interactables.ConvertAll(c => new MapInteractable(c)) ?? new();
            Reinforcements = stage?.Reinforcements.ConvertAll(c => new ReinforcementState(c)) ?? new();
            if (stage != null && (stage.Interactables.Any(c => c.StageId != stage.Id) ||
                stage.Reinforcements.Any(c => c.StageId != stage.Id) || stage.Dialogues.Any(c => c.StageId != stage.Id)))
                throw new ArgumentException($"Map event belongs to a different stage than {stage.Id}.", nameof(stage));
            Trigger(StageDialogueTriggerCfg.BattleStart);
            Trigger(StageDialogueTriggerCfg.TurnStart, 1);
        }

        internal BattleMapEventState(BattleMapEventState source)
        {
            stage = source.stage;
            LastEnemyPhaseTurn = source.LastEnemyPhaseTurn;
            NextDynamicUnitId = source.NextDynamicUnitId;
            SeizedGrid = source.SeizedGrid;
            BreachedGrid = source.BreachedGrid;
            Loot = source.Loot.Copy();
            Interactables = source.Interactables.Select(i => i.Copy()).ToArray();
            Reinforcements = source.Reinforcements.Select(r => r.Copy()).ToArray();
            AlertedGroups.UnionWith(source.AlertedGroups);
            triggered.UnionWith(source.triggered);
            dialogueLog.AddRange(source.dialogueLog);
            enemyActionLog.AddRange(source.enemyActionLog);
        }

        internal void RecordEnemyAction(EnemyMapEventKind kind, int turn, BattleUnit enemy,
            int? pointId = null, UnitId? killer = null, int convoyItemCount = 0) =>
            enemyActionLog.Add(new EnemyMapEvent(kind, turn, enemy, pointId, killer, convoyItemCount));

        public MapInteractable GetInteractable(int id) => Interactables.FirstOrDefault(i => i.Id == id);

        public bool DestroyInteractable(int id)
        {
            var point = GetInteractable(id);
            if (point == null || point.Status != MapInteractableStatus.Intact) return false;
            point.Status = MapInteractableStatus.Destroyed;
            return true;
        }

        internal void Trigger(StageDialogueTriggerCfg kind, int param = 0, int eventId = 0, GridCoord? grid = null)
        {
            if (stage == null) return;
            foreach (var d in stage.Dialogues)
            {
                if (eventId == 0 || d.EventId != eventId)
                {
                    if (d.TriggerKind != kind || (d.TriggerParam != 0 && d.TriggerParam != param)) continue;
                    if (grid.HasValue && (grid.Value.x < d.ZoneMinX || grid.Value.x > d.ZoneMaxX ||
                                          grid.Value.y < d.ZoneMinY || grid.Value.y > d.ZoneMaxY)) continue;
                }
                if (triggered.Add(d.EventId)) dialogueLog.Add(d);
            }
        }
    }
}
