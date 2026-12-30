using System;
using System.Collections.Generic;

namespace FE.Core
{
    public enum QuickEngageKind
    {
        None,
        WeaponAttack,
        StagedCardSkill
    }

    public readonly struct QuickEngagePlan
    {
        public QuickEngageKind Kind { get; }
        public GridCoord Destination { get; }
        public UnitId TargetEnemyId { get; }
        public int? WeaponSlotIndex { get; }
        public CardinalDirection? SkillDirection { get; }

        public QuickEngagePlan(
            QuickEngageKind kind,
            GridCoord destination,
            UnitId targetEnemyId,
            int? weaponSlotIndex = null,
            CardinalDirection? skillDirection = null)
        {
            Kind = kind;
            Destination = destination;
            TargetEnemyId = targetEnemyId;
            WeaponSlotIndex = weaponSlotIndex;
            SkillDirection = skillDirection;
        }
    }

    /// <summary>
    /// Plans single-click enemy engagement from a selected player unit's movement range:
    /// prefers a staged offensive UnitSkill if reachable, otherwise picks the farthest
    /// destination using the longest-range equippable weapon in inventory.
    /// </summary>
    public static class QuickEngageQuery
    {
        private readonly struct DestinationScore
        {
            public readonly int DistanceToTarget;
            public readonly int WeaponMaxRange;
            public readonly bool StayInPlace;
            public readonly int MoveCost;
            public readonly int TerrainScore;
            public readonly GridCoord Grid;

            public DestinationScore(
                int distanceToTarget,
                int weaponMaxRange,
                bool stayInPlace,
                int moveCost,
                int terrainScore,
                GridCoord grid)
            {
                DistanceToTarget = distanceToTarget;
                WeaponMaxRange = weaponMaxRange;
                StayInPlace = stayInPlace;
                MoveCost = moveCost;
                TerrainScore = terrainScore;
                Grid = grid;
            }

            public bool IsBetterThan(DestinationScore other)
            {
                if (DistanceToTarget != other.DistanceToTarget)
                {
                    return DistanceToTarget > other.DistanceToTarget;
                }

                if (WeaponMaxRange != other.WeaponMaxRange)
                {
                    return WeaponMaxRange > other.WeaponMaxRange;
                }

                if (StayInPlace != other.StayInPlace)
                {
                    return StayInPlace;
                }

                if (MoveCost != other.MoveCost)
                {
                    return MoveCost < other.MoveCost;
                }

                if (TerrainScore != other.TerrainScore)
                {
                    return TerrainScore > other.TerrainScore;
                }

                if (Grid.x != other.Grid.x)
                {
                    return Grid.x < other.Grid.x;
                }

                return Grid.y < other.Grid.y;
            }
        }

        public static bool TryPlanQuickEngage(
            BattleContext context,
            BattleUnit actor,
            BattleUnit targetEnemy,
            MovementRange movementRange,
            CardProfile stagedSkillCard,
            out QuickEngagePlan plan)
        {
            plan = default;
            if (context == null ||
                actor == null ||
                targetEnemy == null ||
                movementRange == null ||
                !actor.IsOnBoard ||
                actor.Fac != Faction.Player ||
                actor.HasActed ||
                !targetEnemy.IsOnBoard ||
                targetEnemy.Fac != Faction.Enemy ||
                movementRange.UnitId != actor.Id)
            {
                return false;
            }

            if (TryPlanStagedSkillEngage(
                    context,
                    actor,
                    targetEnemy,
                    movementRange,
                    stagedSkillCard,
                    out plan))
            {
                return true;
            }

            return TryPlanWeaponEngage(
                context,
                actor,
                targetEnemy,
                movementRange,
                out plan);
        }

        public static HashSet<GridCoord> CalculateStagedSkillCoverage(
            BattleContext context,
            BattleUnit actor,
            MovementRange movementRange,
            CardProfile stagedSkillCard)
        {
            var coverage = new HashSet<GridCoord>();
            if (context == null ||
                actor == null ||
                movementRange == null ||
                stagedSkillCard == null ||
                !IsOffensiveUnitSkill(context, actor, stagedSkillCard))
            {
                return coverage;
            }

            if (stagedSkillCard.TargetKind == CardTargetKind.EnemyUnit)
            {
                int minRange = stagedSkillCard.MinRange;
                int maxRange = context.Rules != null
                    ? context.Rules.GetEffectiveMaxRange(context, stagedSkillCard)
                    : stagedSkillCard.MaxRange;

                foreach (GridCoord dest in movementRange.Destinations)
                {
                    for (int y = dest.y - maxRange; y <= dest.y + maxRange; y++)
                    {
                        for (int x = dest.x - maxRange; x <= dest.x + maxRange; x++)
                        {
                            var coord = new GridCoord(x, y);
                            if (!context.Map.IsInside(coord))
                            {
                                continue;
                            }

                            int dist = ManhattanDistance(dest, coord);
                            if (dist >= minRange && dist <= maxRange)
                            {
                                coverage.Add(coord);
                            }
                        }
                    }
                }

                return coverage;
            }

            if (stagedSkillCard.TargetKind == CardTargetKind.Direction &&
                stagedSkillCard.AreaShape.Kind == CardAreaShapeKind.DirectionalPattern)
            {
                CardinalDirection[] dirs =
                {
                    CardinalDirection.North,
                    CardinalDirection.East,
                    CardinalDirection.South,
                    CardinalDirection.West
                };

                foreach (GridCoord dest in movementRange.Destinations)
                {
                    for (int d = 0; d < dirs.Length; d++)
                    {
                        List<GridCoord> tiles = stagedSkillCard.AreaShape.ResolveAffectedGrids(
                            context.Map,
                            dest,
                            dirs[d],
                            aoeRadiusOverride: stagedSkillCard.AoeRadius);
                        for (int i = 0; i < tiles.Count; i++)
                        {
                            coverage.Add(tiles[i]);
                        }
                    }
                }

                return coverage;
            }

            if (stagedSkillCard.TargetKind == CardTargetKind.Self &&
                stagedSkillCard.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond)
            {
                foreach (GridCoord dest in movementRange.Destinations)
                {
                    List<GridCoord> tiles = stagedSkillCard.AreaShape.ResolveAffectedGrids(
                        context.Map,
                        dest,
                        aoeRadiusOverride: stagedSkillCard.AoeRadius);
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        coverage.Add(tiles[i]);
                    }
                }
            }

            return coverage;
        }

        private static bool TryPlanStagedSkillEngage(
            BattleContext context,
            BattleUnit actor,
            BattleUnit targetEnemy,
            MovementRange movementRange,
            CardProfile stagedSkillCard,
            out QuickEngagePlan plan)
        {
            plan = default;
            if (!IsOffensiveUnitSkill(context, actor, stagedSkillCard))
            {
                return false;
            }

            bool hasCandidate = false;
            DestinationScore bestScore = default;
            QuickEngagePlan bestPlan = default;

            foreach (GridCoord dest in movementRange.Destinations)
            {
                CardinalDirection? bestDirForDest = null;
                if (!CanSkillHitEnemyFromDestination(
                        context,
                        actor,
                        targetEnemy,
                        dest,
                        stagedSkillCard,
                        ref bestDirForDest))
                {
                    continue;
                }

                int dist = ManhattanDistance(dest, targetEnemy.CurGrid);
                DestinationScore candidateScore = CreateScore(
                    context,
                    actor,
                    movementRange,
                    dest,
                    dist,
                    weaponMaxRange: 0);

                if (!hasCandidate || candidateScore.IsBetterThan(bestScore))
                {
                    hasCandidate = true;
                    bestScore = candidateScore;
                    bestPlan = new QuickEngagePlan(
                        QuickEngageKind.StagedCardSkill,
                        dest,
                        targetEnemy.Id,
                        weaponSlotIndex: null,
                        skillDirection: bestDirForDest);
                }
            }

            if (!hasCandidate)
            {
                return false;
            }

            plan = bestPlan;
            return true;
        }

        private static bool TryPlanWeaponEngage(
            BattleContext context,
            BattleUnit actor,
            BattleUnit targetEnemy,
            MovementRange movementRange,
            out QuickEngagePlan plan)
        {
            plan = default;
            bool hasCandidate = false;
            DestinationScore bestScore = default;
            QuickEngagePlan bestPlan = default;

            foreach (GridCoord dest in movementRange.Destinations)
            {
                int dist = ManhattanDistance(dest, targetEnemy.CurGrid);
                if (!TrySelectLongestRangeWeaponSlot(
                        actor,
                        dist,
                        out int chosenSlot,
                        out int chosenMaxRange))
                {
                    continue;
                }

                DestinationScore candidateScore = CreateScore(
                    context,
                    actor,
                    movementRange,
                    dest,
                    dist,
                    chosenMaxRange);

                if (!hasCandidate || candidateScore.IsBetterThan(bestScore))
                {
                    hasCandidate = true;
                    bestScore = candidateScore;
                    bestPlan = new QuickEngagePlan(
                        QuickEngageKind.WeaponAttack,
                        dest,
                        targetEnemy.Id,
                        weaponSlotIndex: chosenSlot,
                        skillDirection: null);
                }
            }

            if (!hasCandidate)
            {
                return false;
            }

            plan = bestPlan;
            return true;
        }

        private static bool IsOffensiveUnitSkill(
            BattleContext context,
            BattleUnit actor,
            CardProfile card)
        {
            if (card == null ||
                card.CastMode != CardCastMode.UnitSkill ||
                CardTargetQuery.IsAllyHealingCard(card) ||
                !CardTargetQuery.DoesCasterMeetWeaponRequirement(actor, card.CasterRequirement))
            {
                return false;
            }

            if (context.Rules != null)
            {
                if (!context.Rules.CanPlayCard(context, card, out _))
                {
                    return false;
                }

                int effectiveCost = context.Rules.GetEffectiveEnergyCost(context, card);
                if (context.Energy != null && !context.Energy.CanSpend(effectiveCost))
                {
                    return false;
                }
            }
            else if (context.Energy != null && !context.Energy.CanSpend(card.EnergyCost))
            {
                return false;
            }

            return true;
        }

        private static bool CanSkillHitEnemyFromDestination(
            BattleContext context,
            BattleUnit actor,
            BattleUnit targetEnemy,
            GridCoord dest,
            CardProfile skill,
            ref CardinalDirection? chosenDirection)
        {
            switch (skill.TargetKind)
            {
                case CardTargetKind.EnemyUnit:
                {
                    return CardTargetQuery.IsValidTarget(
                        context,
                        skill,
                        CardPlayTarget.ForUnit(targetEnemy.Id, actor.Id, dest),
                        out _);
                }

                case CardTargetKind.Direction:
                {
                    CardinalDirection[] dirs =
                    {
                        CardinalDirection.North,
                        CardinalDirection.East,
                        CardinalDirection.South,
                        CardinalDirection.West
                    };

                    int bestHitCount = -1;
                    CardinalDirection? bestDir = null;

                    for (int i = 0; i < dirs.Length; i++)
                    {
                        List<BattleUnit> affected = CardTargetQuery.GetAffectedEnemyTargetsInShape(
                            context,
                            skill,
                            actor,
                            dest,
                            dirs[i]);
                        if (!affected.Contains(targetEnemy))
                        {
                            continue;
                        }

                        if (affected.Count > bestHitCount)
                        {
                            bestHitCount = affected.Count;
                            bestDir = dirs[i];
                        }
                    }

                    chosenDirection = bestDir;
                    return bestDir.HasValue;
                }

                case CardTargetKind.Self:
                {
                    if (skill.AreaShape.Kind != CardAreaShapeKind.SelfCenteredDiamond)
                    {
                        return false;
                    }

                    List<BattleUnit> affected = CardTargetQuery.GetAffectedEnemyTargetsInShape(
                        context,
                        skill,
                        actor,
                        dest);
                    return affected.Contains(targetEnemy);
                }

                default:
                    return false;
            }
        }

        private static bool TrySelectLongestRangeWeaponSlot(
            BattleUnit actor,
            int distance,
            out int bestSlotIndex,
            out int bestMaxRange)
        {
            bestSlotIndex = -1;
            bestMaxRange = -1;

            List<int> validSlots = actor.GetEquippableWeaponSlotsForDistance(distance);
            if (validSlots.Count > 0)
            {
                for (int i = 0; i < validSlots.Count; i++)
                {
                    int slotIndex = validSlots[i];
                    int maxRange = actor.Inventory[slotIndex].Weapon.MaxRange;
                    bool isBetter = bestSlotIndex < 0 ||
                                    maxRange > bestMaxRange ||
                                    (maxRange == bestMaxRange &&
                                     slotIndex == actor.EquippedWeaponIndex &&
                                     bestSlotIndex != actor.EquippedWeaponIndex);
                    if (isBetter)
                    {
                        bestSlotIndex = slotIndex;
                        bestMaxRange = maxRange;
                    }
                }

                return true;
            }

            if (actor.Inventory.Count == 0 &&
                actor.EquippedWeapon.CanAttackAtDistance(distance))
            {
                bestSlotIndex = actor.EquippedWeaponIndex;
                bestMaxRange = actor.EquippedWeapon.MaxRange;
                return true;
            }

            return false;
        }

        private static DestinationScore CreateScore(
            BattleContext context,
            BattleUnit actor,
            MovementRange movementRange,
            GridCoord dest,
            int distToTarget,
            int weaponMaxRange)
        {
            bool stayInPlace = dest == actor.CurGrid;
            int moveCost = movementRange.TryGetCost(dest, out int parsedCost)
                ? parsedCost
                : int.MaxValue;
            TerrainProfile terrain = context.Map.GetTerrain(dest);
            int terrainScore =
                (terrain.PhyDefBonus + terrain.MagicDefBonus) * 10 +
                Math.Max(terrain.PhysicalAvoidBonus, terrain.MagicalAvoidBonus) +
                (terrain.PAtkBonus + terrain.MAtkBonus) * 5;

            return new DestinationScore(
                distToTarget,
                weaponMaxRange,
                stayInPlace,
                moveCost,
                terrainScore,
                dest);
        }

        private static int ManhattanDistance(GridCoord from, GridCoord to)
        {
            return Math.Abs(from.x - to.x) + Math.Abs(from.y - to.y);
        }
    }
}
