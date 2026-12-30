using System.Collections.Generic;

namespace FE.Core
{
    internal static class EnemyAiAggro
    {
        public static void OnHit(BattleContext context, BattleUnit victim)
        {
            if (victim.Fac == Faction.Enemy) Activate(context, victim);
        }

        private static void Activate(BattleContext context, BattleUnit source)
        {
            // Even a lethal hit can alert the other living members of this group.
            if (source.IsOnBoard) source.IsAiAggroActivated = true;
            int group = source.AiProfile.AiGroupId;
            if (group == 0) return;
            context.MapEvents.AlertedGroups.Add(group);
            foreach (BattleUnit other in context.Units.AllUnits)
            {
                if (other.IsOnBoard && other.Fac == Faction.Enemy && other.AiProfile.AiGroupId == group)
                    other.IsAiAggroActivated = true;
            }
        }

        public static void Refresh(BattleContext context)
        {
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unit.IsOnBoard || unit.Fac != Faction.Enemy || unit.IsAiAggroActivated) continue;
                EnemyAiProfile profile = unit.AiProfile;
                bool alert = profile.MovePolicy switch
                {
                    EnemyAiMovePolicy.ActivateOnTurn => profile.AiActivateTurn > 0 &&
                        context.Turns.TurnNumber >= profile.AiActivateTurn,
                    EnemyAiMovePolicy.Guard1Turn => InReach(context, unit, false),
                    EnemyAiMovePolicy.Guard2Turn => InReach(context, unit, true),
                    _ => false
                };
                if (alert) Activate(context, unit);
            }
        }

        private static bool InReach(BattleContext context, BattleUnit guard, bool twoTurns)
        {
            if (!MovementQuery.TryCalculate(guard, context.Map, context.Units, out MovementRange first))
                return false;

            var attackPositions = new HashSet<GridCoord>();
            foreach (BattleUnit player in context.Units.AllUnits)
            {
                if (!player.IsOnBoard || player.Fac != Faction.Player) continue;
                // Weapon range is symmetric. Include alternate equippable weapons and min range.
                attackPositions.UnionWith(AttackRangeQuery.TryCalculateAttackRangesByGrid(
                    guard, context.Map, player.CurGrid));
            }
            if (attackPositions.Overlaps(first.Destinations)) return true;
            if (!twoTurns || guard.Movement == 0) return false;

            // A legal overnight stop must join two separately affordable paths.
            var second = MovementQuery.ReverseCosts(guard, context.Map, context.Units,
                attackPositions, guard.Movement);
            foreach (GridCoord stop in first.Destinations)
                if (second.ContainsKey(stop)) return true;
            return false;
        }
    }
}
