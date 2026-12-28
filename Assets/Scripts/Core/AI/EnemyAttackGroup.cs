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

        public EnemyAttackOption CoordinatedOpener()
        {
            if (positions.Count < 2) return null;
            var rows = new Dictionary<UnitId, int>();
            var columns = new Dictionary<GridCoord, int>();
            var reliable = new List<EnemyAttackOption>();
            foreach (EnemyAttackOption option in Options)
            {
                if (option.Hit < 50 || option.RawDamage <= 0) continue;
                reliable.Add(option);
                if (!rows.ContainsKey(option.Plan.UnitId)) rows.Add(option.Plan.UnitId, rows.Count + 1);
                if (!columns.ContainsKey(option.Plan.Destination)) columns.Add(option.Plan.Destination, columns.Count + 1);
            }
            if (rows.Count < 2 || columns.Count < 2) return null;

            // Padded zero edges let an actor sit out. Keep the strongest weapon for
            // each remaining actor/cell pair when testing a proposed first strike.
            var damage = new int[rows.Count + 1, Math.Max(rows.Count, columns.Count) + 1];
            foreach (EnemyAttackOption option in reliable)
            {
                int row = rows[option.Plan.UnitId];
                int col = columns[option.Plan.Destination];
                damage[row, col] = Math.Max(damage[row, col], option.RawDamage);
            }
            long required = (long)target.CurHP + target.Shield;
            if (MaxDamage(damage, 0, 0) < required) return null;

            EnemyAttackOption best = null;
            foreach (EnemyAttackOption option in reliable)
            {
                if (!BetterOpener(option, best)) continue;
                int row = rows[option.Plan.UnitId];
                int col = columns[option.Plan.Destination];
                if (option.RawDamage + MaxDamage(damage, row, col) >= required)
                    best = option;
            }
            return best;
        }

        // Hungarian assignment on negative damage. The reserved actor and square
        // contribute zero so the chosen opener cannot consume a teammate's only tile.
        private static long MaxDamage(int[,] damage, int reservedRow, int reservedCol)
        {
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
                        int weight = i == reservedRow || j == reservedCol ? 0 : damage[i, j];
                        long cost = -weight - rowPotential[i] - colPotential[j];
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
            return colPotential[0];
        }
    }
}
