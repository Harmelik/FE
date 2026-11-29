using System;
using System.Collections.Generic;

namespace FE.Core
{
    public readonly struct EnemyThreatSource
    {
        public UnitId EnemyId { get; }
        public GridCoord EnemyGrid { get; }
        public GridCoord AttackPosition { get; }
        public int MovementCost { get; }

        public EnemyThreatSource(
            UnitId enemyId,
            GridCoord enemyGrid,
            GridCoord attackPosition,
            int movementCost)
        {
            EnemyId = enemyId;
            EnemyGrid = enemyGrid;
            AttackPosition = attackPosition;
            MovementCost = movementCost;
        }
    }

    public static class EnemyThreatQuery
    {
        public static IReadOnlyList<EnemyThreatSource> GetThreatSources(
            BattleContext context,
            GridCoord targetGrid)
        {
            if (context == null ||
                !context.Map.IsInside(targetGrid))
            {
                return Array.Empty<EnemyThreatSource>();
            }

            var sources = new List<EnemyThreatSource>();

            foreach (BattleUnit enemy in context.Units.AllUnits)
            {
                if (enemy == null ||
                    enemy.IsDead ||
                    enemy.Fac != Faction.Enemy)
                {
                    continue;
                }

                if (!MovementQuery.TryCalculate(
                        enemy,
                        context.Map,
                        context.Units,
                        out MovementRange movement))
                {
                    continue;
                }

                bool canReach = false;
                var bestPosition = enemy.CurGrid;
                int bestCost = int.MaxValue;

                foreach (GridCoord destination in
                         movement.Destinations)
                {
                    int distance = CalculateDistance(
                        destination,
                        targetGrid);

                    if (!enemy.EquippedWeapon
                            .CanAttackAtDistance(distance))
                    {
                        continue;
                    }

                    if (!movement.TryGetCost(
                            destination,
                            out int movementCost))
                    {
                        continue;
                    }

                    if (!canReach ||
                        movementCost < bestCost ||
                        movementCost == bestCost &&
                        destination.x < bestPosition.x ||
                        movementCost == bestCost &&
                        destination.x == bestPosition.x &&
                        destination.y < bestPosition.y)
                    {
                        canReach = true;
                        bestPosition = destination;
                        bestCost = movementCost;
                    }
                }

                if (!canReach)
                {
                    continue;
                }

                sources.Add(new EnemyThreatSource(
                    enemy.Id,
                    enemy.CurGrid,
                    bestPosition,
                    bestCost));
            }

            return sources;
        }

        private static int CalculateDistance(
            GridCoord from,
            GridCoord to)
        {
            return Math.Abs(from.x - to.x) +
                   Math.Abs(from.y - to.y);
        }
    }
}
