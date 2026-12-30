using System.Collections.Generic;
using System.Linq;

namespace FE.Core
{
    /// <summary>
    /// 保存一次移动范围查询的完整结果。
    /// </summary>
    public sealed class MovementRange
    {
        private readonly Dictionary<GridCoord, int> costs;
        private readonly Dictionary<GridCoord, GridCoord> parents;
        private readonly HashSet<GridCoord> destinationLookup;
        private readonly List<GridCoord> destinations;

        public UnitId UnitId { get; }
        public GridCoord Origin { get; }
        public int MovementLimit { get; }

        /// <summary>
        /// 合法可停留格，按 BFS 发现顺序排列。
        /// </summary>
        public IReadOnlyList<GridCoord> Destinations => destinations;

        /**
         * origin 起始点
         * costs 到某个格子的移动力消耗
         * parents 从哪个格子移动到的某个格子
         * destinationLookup和destinations表示可移动到的位置集合
         */
        internal MovementRange(
            UnitId unitId,
            GridCoord origin,
            int movementLimit,
            Dictionary<GridCoord, int> costs,
            Dictionary<GridCoord, GridCoord> parents,
            HashSet<GridCoord> destinationLookup,
            List<GridCoord> destinations)
        {
            UnitId = unitId;
            Origin = origin;
            MovementLimit = movementLimit;
            this.costs = costs;
            this.parents = parents;
            this.destinationLookup = destinationLookup;
            this.destinations = destinations;
        }

        public bool TryGetCost(GridCoord coord, out int cost)
        {
            return costs.TryGetValue(coord, out cost);
        }

        public bool CanStopAt(GridCoord coord)
        {
            return destinationLookup.Contains(coord);
        }

        /// <summary>
        /// 获取从起点到目标落点的路径，路径包含起点和目标格。
        /// </summary>
        public bool TryGetPath(
            GridCoord destination,
            out IReadOnlyList<GridCoord> path)
        {
            path = null;

            if (!CanStopAt(destination))
            {
                return false;
            }

            var reversedPath = new List<GridCoord>();
            GridCoord current = destination;
            reversedPath.Add(current);

            while (current != Origin)
            {
                current = parents[current];
                reversedPath.Add(current);
            }

            reversedPath.Reverse();
            path = reversedPath;
            return true;
        }
    }

    /// <summary>
    /// 计算单位能够经过和停留在哪些格子，不修改任何战斗状态。
    /// </summary>
    public static class MovementQuery
    {
        private static readonly GridCoord[] Directions =
        {
            new GridCoord(0, 1),
            new GridCoord(1, 0),
            new GridCoord(0, -1),
            new GridCoord(-1, 0)
        };

        public static bool TryCalculate(
            BattleUnit unit,
            BattleMap map,
            BattleUnitController units,
            out MovementRange result)
        {
            return TryCalculate(unit, map, units, out result, null);
        }

        // A retreat opens the mover's original square to the opposing side.
        internal static bool TryCalculate(
            BattleUnit unit,
            BattleMap map,
            BattleUnitController units,
            out MovementRange result,
            BattleUnit vacatingUnit)
        {
            result = null;

            if (unit == null || map == null || units == null || !unit.IsOnBoard)
            {
                return false;
            }

            if (!ReferenceEquals(units.GetUnitById(unit.Id), unit))
            {
                return false;
            }

            GridCoord origin = unit.CurGrid;

            if (!map.IsInside(origin) ||
                !map.CanEnter(origin, unit.MovementType))
            {
                return false;
            }

            int movementLimit = unit.Movement;
            var frontier =
                new SortedDictionary<int, Queue<GridCoord>>();
            var costs = new Dictionary<GridCoord, int>();

            Dictionary<GridCoord, GridCoord> parents = new();
            HashSet<GridCoord> destinationLookup = new();
            List<GridCoord> destinations = new();

            costs.Add(origin, 0);
            AddToFrontier(frontier, 0, origin);
            destinations.Add(origin);
            destinationLookup.Add(origin);

            while (frontier.Count > 0)
            {
                KeyValuePair<int, Queue<GridCoord>> current =
                    frontier.First();
                int curCost = current.Key;
                GridCoord curGrid = current.Value.Dequeue();

                if (current.Value.Count == 0)
                {
                    frontier.Remove(curCost);
                }

                if (!costs.TryGetValue(curGrid, out int bestCost) ||
                    bestCost != curCost)
                {
                    continue;
                }

                if(curCost >= movementLimit) continue;

                foreach (var direction in Directions)
                {
                    var destGrid = new GridCoord(curGrid.x + direction.x, curGrid.y + direction.y);
                    if (!TryGetStep(unit, map, units, destGrid, vacatingUnit, out int stepCost, out bool canStop))
                    {
                        continue;
                    }
                    int nextCost =
                        curCost + stepCost;
                    if (nextCost > movementLimit)
                    {
                        continue;
                    }

                    //有更近的路径就不接着走了
                    if(costs.TryGetValue(destGrid, out int curValue) && curValue <= nextCost) continue;

                    costs[destGrid] = nextCost;
                    parents[destGrid] = curGrid;
                    AddToFrontier(frontier, nextCost, destGrid);

                    //Hash里没有的才往数组里加
                    if (canStop && destinationLookup.Add(destGrid))
                    {
                        destinations.Add(destGrid);
                    }
                }
            }

            result = new MovementRange(
                unit.Id,
                origin,
                movementLimit,
                costs,
                parents,
                destinationLookup,
                destinations);
            return true;
        }

        internal static bool TryGetStep(BattleUnit unit, BattleMap map, BattleUnitController units,
            GridCoord grid, BattleUnit vacatingUnit, out int cost, out bool canStop)
        {
            cost = 0;
            canStop = false;
            if (!map.IsInside(grid)) return false;
            TerrainProfile terrain = map.GetTerrain(grid);
            if (!terrain.CanEnter(unit.MovementType)) return false;

            BattleUnit occupant = units.GetUnitByGrid(grid);
            if (occupant == vacatingUnit) occupant = null;
            if (occupant != null && occupant.Fac != unit.Fac) return false;

            canStop = occupant == null || occupant == unit;
            cost = PassiveRuleEvaluator.ModifyTerrainMoveCost(unit, terrain, terrain.MovementCost);
            return true;
        }

        // Reverse edges pay for entering the current cell, not its predecessor.
        // All legal goals start at zero, so the result is the cost to the closest goal.
        internal static Dictionary<GridCoord, int> ReverseCosts(
            BattleUnit unit, BattleMap map, BattleUnitController units,
            IEnumerable<GridCoord> goals, int limit = int.MaxValue, ISet<GridCoord> blockers = null)
        {
            bool Step(GridCoord grid, out int cost, out bool stop)
            {
                BattleUnit ignored = blockers != null && blockers.Contains(grid) ? units.GetUnitByGrid(grid) : null;
                return TryGetStep(unit, map, units, grid, ignored, out cost, out stop);
            }

            var costs = new Dictionary<GridCoord, int>();
            var frontier = new SortedDictionary<int, Queue<GridCoord>>();
            foreach (GridCoord goal in goals)
            {
                if (costs.ContainsKey(goal) ||
                    !Step(goal, out _, out bool canStop) || !canStop)
                    continue;
                costs.Add(goal, 0);
                AddToFrontier(frontier, 0, goal);
            }

            while (frontier.Count > 0)
            {
                var first = frontier.First();
                GridCoord cell = first.Value.Dequeue();
                if (first.Value.Count == 0) frontier.Remove(first.Key);
                if (costs[cell] != first.Key) continue;
                Step(cell, out int stepCost, out _);
                if (stepCost > unit.Movement || stepCost > limit - first.Key) continue;
                int cost = first.Key + stepCost;

                foreach (GridCoord direction in Directions)
                {
                    var previous = new GridCoord(cell.x + direction.x, cell.y + direction.y);
                    if (costs.TryGetValue(previous, out int known) && known <= cost) continue;
                    if (!Step(previous, out _, out _)) continue;
                    costs[previous] = cost;
                    AddToFrontier(frontier, cost, previous);
                }
            }
            return costs;
        }

        private static void AddToFrontier(
            SortedDictionary<int, Queue<GridCoord>> frontier,
            int cost,
            GridCoord grid)
        {
            if (!frontier.TryGetValue(cost, out Queue<GridCoord> queue))
            {
                queue = new Queue<GridCoord>();
                frontier.Add(cost, queue);
            }

            queue.Enqueue(grid);
        }
    }
}
