using System;
using System.Collections.Generic;

namespace FE.Core
{
    // All attacks against one player. Several weapons on one actor still share one action.
    internal sealed class EnemyAttackGroup
    {
        private readonly BattleUnit target;
        private readonly Dictionary<UnitId, HashSet<GridCoord>> positions = new Dictionary<UnitId, HashSet<GridCoord>>();
        public List<EnemyAttackOption> Options { get; } = new List<EnemyAttackOption>();
        public List<EnemyAttackOption> Preferred { get; } = new List<EnemyAttackOption>();

        public EnemyAttackGroup(BattleUnit target)
        {
            this.target = target;
        }

        public void Add(EnemyAttackOption option)
        {
            Options.Add(option);
            if (!positions.TryGetValue(option.Plan.UnitId, out var cells))
            {
                cells = new HashSet<GridCoord>();
                positions.Add(option.Plan.UnitId, cells);
            }
            cells.Add(option.Plan.Destination);
        }

        // For ordinary Break priority only. Lethal openings require the full assignment below.
        public bool HasAnyFollowUp(EnemyAttackOption opener)
        {
            foreach (var pair in positions)
                if (pair.Key != opener.Plan.UnitId &&
                    (pair.Value.Count > 1 || !pair.Value.Contains(opener.Plan.Destination))) return true;
            return false;
        }

        private bool TakesOnlyPosition(EnemyAttackOption option)
        {
            foreach (var pair in positions)
                if (pair.Key != option.Plan.UnitId && pair.Value.Count == 1 &&
                    pair.Value.Contains(option.Plan.Destination)) return true;
            return false;
        }

        public bool BetterOpener(EnemyAttackOption candidate, EnemyAttackOption current)
        {
            if (current == null) return true;
            if (candidate.Breaks != current.Breaks) return candidate.Breaks;
            if (candidate.Effective != current.Effective) return candidate.Effective;
            bool blocks = TakesOnlyPosition(candidate);
            if (blocks != TakesOnlyPosition(current)) return !blocks;
            if (candidate.Ranged != current.Ranged) return candidate.Ranged;
            int choices = positions[candidate.Plan.UnitId].Count.CompareTo(positions[current.Plan.UnitId].Count);
            if (choices != 0) return choices < 0;
            return candidate.BetterThan(current);
        }

        public EnemyAttackOption CoordinatedOpener(BattleContext context, IReadOnlyList<EnemyActionPlanner> followers)
        {
            const int minHit = 50;
            if (followers.Count < 2) return null;
            // A guarded strike is evaded and changes the defender's stats. Replan
            // against the new board once the guard is spent instead of summing through it.
            if (PassiveRuleEvaluator.GuaranteedLethalGuard(context, target).Uses > 0) return null;

            var rows = new Dictionary<UnitId, int>();
            var columns = new Dictionary<GridCoord, int>();
            var openers = new List<EnemyAttackOption>();
            var movers = new Dictionary<GridCoord, int>();
            var edges = new List<(int Row, int Col, int Damage)>();
            void Include(UnitId unit, GridCoord cell, int amount)
            {
                if (!rows.ContainsKey(unit)) rows.Add(unit, rows.Count + 1);
                if (!columns.ContainsKey(cell)) columns.Add(cell, columns.Count + 1);
                edges.Add((rows[unit], columns[cell], amount));
            }

            foreach (EnemyAttackOption option in Options)
            {
                if (option.Hit < minHit || option.RawDamage <= 0) continue;
                openers.Add(option);
                Include(option.Plan.UnitId, option.Plan.Destination, option.RawDamage);
                if (option.Origin != option.Plan.Destination) movers[option.Origin] = rows[option.Plan.UnitId];
            }
            // Only current legal attacks can open. Query each movable origin once,
            // never recursively plan permutations of the remaining units.
            foreach (GridCoord cell in movers.Keys)
            foreach (EnemyActionPlanner follower in followers)
            {
                int amount = follower.DamageAfterVacancy(target, cell, minHit);
                if (amount > 0) Include(follower.Plan.UnitId, cell, amount);
            }

            if (rows.Count < 2 || columns.Count < 2) return null;

            int maxHp = target.BaseStats.MaxHP;
            int heal = Math.Min(maxHp - 1, PassiveRuleEvaluator.PostCombatHeal(context, target));
            var damage = new int[rows.Count + 1, Math.Max(rows.Count, columns.Count) + 1];
            var occupant = new int[damage.GetLength(1)];
            foreach (var mover in movers)
                if (columns.TryGetValue(mover.Key, out int column)) occupant[column] = mover.Value;
            foreach (var edge in edges)
                damage[edge.Row, edge.Col] = Math.Max(damage[edge.Row, edge.Col], edge.Damage);

            if (MaxDamage(damage, occupant, 0, 0, heal) + heal < target.CurHP) return null;

            EnemyAttackOption best = null;
            foreach (EnemyAttackOption option in openers)
            {
                if (!BetterOpener(option, best)) continue;
                int row = rows[option.Plan.UnitId];
                int col = columns[option.Plan.Destination];
                int simShield = target.Shield;
                long simHp = target.CurHP;
                bool ApplyHit(int hit)
                {
                    int absorbed = Math.Min(simShield, hit);
                    simShield -= absorbed;
                    simHp -= hit - absorbed;
                    if (simHp <= 0) return true;
                    simHp = Math.Min(maxHp, simHp + heal);
                    return false;
                }

                // Paying the full heal between hits is sufficient, and exact without shields.
                if (ApplyHit(option.RawDamage) || MaxDamage(damage, occupant, row, col, heal) + heal >= simHp + simShield)
                    best = option;
                else if (simShield > 0 && heal > 0)
                {
                    // Reassign by raw damage so even weak hits can strip shields before the finisher.
                    var hits = new List<int>();
                    if (MaxDamage(damage, occupant, row, col, 0, hits) < simHp + simShield) continue;
                    hits.Sort();
                    foreach (int hit in hits)
                        if (ApplyHit(hit)) { best = option; break; }
                }
            }
            return best;
        }

        // Row zero gives an optimistic bound. For a real opener, only its own
        // original tile can be released, and its destination stays reserved.
        private static long MaxDamage(int[,] damage, int[] occupant, int reservedRow, int reservedCol,
            int heal, List<int> hits = null)
        {
            int Weight(int i, int j)
            {
                bool blocked = reservedRow != 0 && occupant[j] != 0 && occupant[j] != i && occupant[j] != reservedRow;
                return i == reservedRow || j == reservedCol || blocked ? 0 : Math.Max(0, damage[i, j] - heal);
            }

            int rows = damage.GetLength(0) - 1;
            int cols = damage.GetLength(1) - 1;
            var rowPotential = new long[rows + 1];
            var colPotential = new long[cols + 1];
            var matched = new int[cols + 1];
            var parent = new int[cols + 1];
            var slack = new long[cols + 1];
            var visited = new bool[cols + 1];
            for (int row = 1; row <= rows; row++)
            {
                matched[0] = row;
                int col = 0;
                Array.Clear(visited, 0, visited.Length);
                for (int j = 1; j <= cols; j++) slack[j] = long.MaxValue;
                do
                {
                    visited[col] = true;
                    int i = matched[col];
                    int next = 0;
                    long delta = long.MaxValue;
                    for (int j = 1; j <= cols; j++)
                    {
                        if (visited[j]) continue;
                        long cost = -Weight(i, j) - rowPotential[i] - colPotential[j];
                        if (cost < slack[j])
                        {
                            slack[j] = cost;
                            parent[j] = col;
                        }
                        if (slack[j] < delta)
                        {
                            delta = slack[j];
                            next = j;
                        }
                    }
                    for (int j = 0; j <= cols; j++)
                    {
                        if (visited[j])
                        {
                            rowPotential[matched[j]] += delta;
                            colPotential[j] -= delta;
                        }
                        else slack[j] -= delta;
                    }
                    col = next;
                } while (matched[col] != 0);

                do
                {
                    int previous = parent[col];
                    matched[col] = matched[previous];
                    col = previous;
                } while (col != 0);
            }
            if (hits != null)
            {
                for (int j = 1; j <= cols; j++)
                    if (Weight(matched[j], j) > 0) hits.Add(damage[matched[j], j]);
            }
            return colPotential[0];
        }
    }
}
