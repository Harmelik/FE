using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public static class BattleReinforcementService
    {
        private static bool Stopped(BattleContext context, StageReinforcementConfig row) =>
            row.StopCondition switch
            {
                StageReinforcementStopCfg.BossDefeated => context.Units.AllUnits.Any(u =>
                    u.Fac == Faction.Enemy && u.IsBoss && u.IsDead),
                StageReinforcementStopCfg.SeizePointCaptured => context.MapEvents.SeizedGrid.HasValue,
                _ => false
            };

        public static bool HasPendingWaves(BattleContext context) => CountPendingSpawns(context) > 0;

        internal static int CountPendingSpawns(BattleContext context)
        {
            // BattleEnded replaces the phase, so preserve whether this turn's spawn window has passed.
            int nextSpawnTurn = System.Math.Max(context.Turns.TurnNumber, context.MapEvents.LastEnemyPhaseTurn + 1);
            int last = context.LastPlayableTurn;
            if (nextSpawnTurn > last) return 0;
            int count = 0;
            foreach (var row in context.MapEvents.Reinforcements)
            {
                if (row.Status != ReinforcementStatus.Pending && row.Status != ReinforcementStatus.Triggered) continue;
                var config = row.Config;
                if (Stopped(context, config)) continue;
                // A triggered but blocked spawn can retry on every remaining enemy phase.
                if (row.Status == ReinforcementStatus.Pending &&
                    config.TriggerKind == StageReinforcementTriggerCfg.OnTurn &&
                    (config.TriggerTurn < nextSpawnTurn || config.TriggerTurn > last)) continue;
                count++;
            }
            return count;
        }

        internal static void CancelStoppedWaves(BattleContext context)
        {
            foreach (var r in context.MapEvents.Reinforcements)
                if ((r.Status == ReinforcementStatus.Pending || r.Status == ReinforcementStatus.Triggered)
                    && Stopped(context, r.Config))
                    r.Status = ReinforcementStatus.Cancelled;
        }

        internal static void OnPlayerLanding(BattleContext context, GridCoord grid)
        {
            context.MapEvents.Trigger(StageDialogueTriggerCfg.EnterZone, grid: grid);
            foreach (var r in context.MapEvents.Reinforcements)
            {
                var c = r.Config;
                if (r.Status == ReinforcementStatus.Pending &&
                    c.TriggerKind == StageReinforcementTriggerCfg.OnEnterZone &&
                    grid.x >= c.ZoneMinX && grid.x <= c.ZoneMaxX &&
                    grid.y >= c.ZoneMinY && grid.y <= c.ZoneMaxY)
                    r.Status = ReinforcementStatus.Triggered;
            }
        }

        internal static void OnEnemyPhaseStart(BattleContext context)
        {
            CancelStoppedWaves(context);
            var events = context.MapEvents;
            events.LastEnemyPhaseTurn = context.Turns.TurnNumber;
            foreach (var r in events.Reinforcements)
            {
                var c = r.Config;
                if (r.Status == ReinforcementStatus.Pending &&
                    c.TriggerKind == StageReinforcementTriggerCfg.OnTurn &&
                    context.Turns.TurnNumber == c.TriggerTurn)
                    r.Status = ReinforcementStatus.Triggered;
                if (r.Status != ReinforcementStatus.Triggered) continue;

                var origin = new GridCoord(c.Spawn.X, c.Spawn.Y);
                int nextId = events.NextDynamicUnitId;
                while (context.Units.GetUnitById(new UnitId(nextId)) != null) nextId++;
                var id = new UnitId(nextId);
                var unit = CreateUnit(id, c.Spawn, origin);
                if (!TryFindGrid(context, origin, unit.MovementType, out var grid)) continue;
                unit.MoveTo(grid);
                if (events.AlertedGroups.Contains(unit.AiProfile.AiGroupId))
                    unit.IsAiAggroActivated = true;
                unit.MarkActed();
                if (context.Units.AddUnit(unit, context.Map) == null)
                    throw new System.InvalidOperationException($"Cannot register reinforcement {id}.");

                events.NextDynamicUnitId = nextId + 1;
                r.Status = ReinforcementStatus.Spawned;
                r.SpawnedUnitId = id;
                r.SpawnTurn = context.Turns.TurnNumber;
                r.SpawnGrid = grid;
                events.Trigger(StageDialogueTriggerCfg.ReinforcementSpawned, c.WaveId, c.DialogueEventId);
                if (context.Objective is DefendBattleObjective defense && defense.DefendGrids.Contains(grid))
                {
                    events.BreachedGrid = grid;
                    return;
                }
            }
        }

        internal static BattleUnit CreateUnit(UnitId id, StageEnemySpawn s, GridCoord grid) =>
            LubanBattleFactory.CreateBattleUnit(id, Faction.Enemy,
                new LubanUnitDeployment(s.CharacterId, grid, s.ClassId > 0 ? s.ClassId : null,
                    s.Level > 0 ? s.Level : null, s.IsBoss), s);

        // Expand through blocked cells too. Only the destination must be enterable.
        private static bool TryFindGrid(BattleContext context, GridCoord origin, MovementType movement,
            out GridCoord result)
        {
            var seen = new HashSet<GridCoord> { origin };
            var queue = new Queue<GridCoord>();
            queue.Enqueue(origin);
            result = default;
            while (queue.Count > 0)
            {
                bool found = false;
                for (int count = queue.Count; count > 0; count--)
                {
                    GridCoord p = queue.Dequeue();
                    if (context.Map.CanEnter(p, movement) && !context.Units.IsOccupied(p) &&
                        (!found || p.y < result.y || (p.y == result.y && p.x < result.x)))
                    {
                        found = true;
                        result = p;
                    }
                    Add(p.x, p.y - 1);
                    Add(p.x - 1, p.y);
                    Add(p.x + 1, p.y);
                    Add(p.x, p.y + 1);
                }
                if (found) return true;
            }
            return false;

            void Add(int x, int y)
            {
                var p = new GridCoord(x, y);
                if (context.Map.IsInside(p) && seen.Add(p)) queue.Enqueue(p);
            }
        }
    }
}
