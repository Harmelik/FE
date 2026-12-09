using System;
using System.Collections.Generic;

namespace FE.Core
{
    /// <summary>
    /// Validates and enumerates valid casters and targets for battle cards without mutating state.
    /// </summary>
    public static class CardTargetQuery
    {
        public static List<BattleUnit> GetValidCasters(
            BattleContext context,
            CardProfile card)
        {
            var result = new List<BattleUnit>();
            if (context == null ||
                card == null ||
                card.CastMode != CardCastMode.UnitSkill)
            {
                return result;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (CanUnitCast(context, card, unit))
                {
                    result.Add(unit);
                }
            }

            return result;
        }

        public static List<BattleUnit> GetValidCastersWithMovement(
            BattleContext context,
            CardProfile card)
        {
            var result = new List<BattleUnit>();
            if (context == null ||
                card == null ||
                card.CastMode != CardCastMode.UnitSkill)
            {
                return result;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (GetValidCasterDestinations(context, card, unit).Count > 0)
                {
                    result.Add(unit);
                }
            }

            return result;
        }

        public static List<GridCoord> GetValidCasterDestinations(
            BattleContext context,
            CardProfile card,
            BattleUnit caster)
        {
            var destinations = new List<GridCoord>();
            if (context == null ||
                card == null ||
                caster == null ||
                card.CastMode != CardCastMode.UnitSkill ||
                caster.Fac != Faction.Player ||
                caster.IsDead ||
                caster.HasActed ||
                !MovementQuery.TryCalculate(
                    caster,
                    context.Map,
                    context.Units,
                    out MovementRange movementRange))
            {
                return destinations;
            }

            foreach (GridCoord candidate in movementRange.Destinations)
            {
                if (GetValidTargetGrids(
                        context,
                        card,
                        caster.Id,
                        candidate).Count > 0)
                {
                    destinations.Add(candidate);
                }
            }

            return destinations;
        }

        public static bool CanUnitCast(
            BattleContext context,
            CardProfile card,
            BattleUnit caster)
        {
            if (context == null ||
                card == null ||
                caster == null ||
                card.CastMode != CardCastMode.UnitSkill ||
                caster.Fac != Faction.Player ||
                caster.IsDead ||
                caster.HasActed ||
                !context.Map.IsInside(caster.CurGrid))
            {
                return false;
            }

            return GetValidTargetGrids(context, card, caster.Id).Count > 0;
        }

        public static List<GridCoord> GetValidTargetGrids(
            BattleContext context,
            CardProfile card,
            UnitId? casterUnitId = null,
            GridCoord? casterOriginOverride = null)
        {
            var grids = new List<GridCoord>();
            if (context == null || card == null)
            {
                return grids;
            }

            BattleUnit caster = null;
            GridCoord? castOrigin = null;
            if (card.CastMode == CardCastMode.UnitSkill)
            {
                if (!TryValidateCaster(
                        context,
                        casterUnitId,
                        out caster,
                        out _))
                {
                    return grids;
                }

                castOrigin = casterOriginOverride ?? caster.CurGrid;
                if (!context.Map.IsInside(castOrigin.Value))
                {
                    return grids;
                }
            }

            switch (card.TargetKind)
            {
                case CardTargetKind.Tile:
                {
                    for (int x = 0; x < context.Map.Width; x++)
                    {
                        for (int y = 0; y < context.Map.Height; y++)
                        {
                            var grid = new GridCoord(x, y);
                            if (IsValidTileTarget(context, card, castOrigin, grid))
                            {
                                grids.Add(grid);
                            }
                        }
                    }

                    break;
                }

                case CardTargetKind.AllyUnit:
                case CardTargetKind.EnemyUnit:
                {
                    Faction requiredFaction =
                        card.TargetKind == CardTargetKind.AllyUnit
                            ? Faction.Player
                            : Faction.Enemy;

                    foreach (BattleUnit unit in context.Units.AllUnits)
                    {
                        if (unit.IsDead || unit.Fac != requiredFaction)
                        {
                            continue;
                        }

                        if (castOrigin.HasValue &&
                            !IsInSkillRange(card, castOrigin.Value, unit.CurGrid))
                        {
                            continue;
                        }

                        grids.Add(unit.CurGrid);
                    }

                    break;
                }
            }

            return grids;
        }

        public static bool IsValidTarget(
            BattleContext context,
            CardProfile card,
            CardPlayTarget target,
            out string error)
        {
            error = string.Empty;

            if (context == null || card == null)
            {
                error = "Battle context and card profile are required.";
                return false;
            }

            BattleUnit caster = null;
            GridCoord? castOrigin = null;
            if (card.CastMode == CardCastMode.CommanderTactic)
            {
                if (target.CasterUnitId.HasValue)
                {
                    error = "Commander tactic cards do not use a unit caster.";
                    return false;
                }

                if (target.CasterDestination.HasValue)
                {
                    error = "Commander tactic cards do not use a caster destination.";
                    return false;
                }
            }
            else
            {
                if (!TryValidateCaster(
                        context,
                        target.CasterUnitId,
                        out caster,
                        out error))
                {
                    return false;
                }

                castOrigin = caster.CurGrid;
                if (target.CasterDestination.HasValue &&
                    target.CasterDestination.Value != caster.CurGrid)
                {
                    if (!MovementQuery.TryCalculate(
                            caster,
                            context.Map,
                            context.Units,
                            out MovementRange movementRange) ||
                        !movementRange.CanStopAt(target.CasterDestination.Value))
                    {
                        error = $"Caster {caster.DisplayName} cannot stop at {target.CasterDestination.Value}.";
                        return false;
                    }

                    castOrigin = target.CasterDestination.Value;
                }
            }

            switch (card.TargetKind)
            {
                case CardTargetKind.Tile:
                {
                    if (!target.TargetGrid.HasValue)
                    {
                        error = "Tile target card requires a target grid.";
                        return false;
                    }

                    GridCoord grid = target.TargetGrid.Value;
                    if (!context.Map.IsInside(grid))
                    {
                        error = $"Target grid {grid} is outside the map.";
                        return false;
                    }

                    if (!IsValidTileTarget(context, card, castOrigin, grid))
                    {
                        error = $"Grid {grid} is not a valid target for {card.DisplayName}.";
                        return false;
                    }

                    return true;
                }

                case CardTargetKind.AllyUnit:
                case CardTargetKind.EnemyUnit:
                {
                    if (!target.TargetUnitId.HasValue)
                    {
                        error = "Unit target card requires a target unit.";
                        return false;
                    }

                    BattleUnit targetUnit =
                        context.Units.GetUnitById(target.TargetUnitId.Value);
                    if (targetUnit == null || targetUnit.IsDead)
                    {
                        error = "Target unit does not exist or is defeated.";
                        return false;
                    }

                    Faction requiredFaction =
                        card.TargetKind == CardTargetKind.AllyUnit
                            ? Faction.Player
                            : Faction.Enemy;
                    if (targetUnit.Fac != requiredFaction)
                    {
                        error = $"Target unit must belong to {requiredFaction}.";
                        return false;
                    }

                    if (target.TargetGrid.HasValue &&
                        target.TargetGrid.Value != targetUnit.CurGrid)
                    {
                        error = "Target grid does not match target unit position.";
                        return false;
                    }

                    if (castOrigin.HasValue &&
                        !IsInSkillRange(card, castOrigin.Value, targetUnit.CurGrid))
                    {
                        error = "Target unit is outside skill range.";
                        return false;
                    }

                    return true;
                }

                default:
                    error = $"Unsupported card target kind {card.TargetKind}.";
                    return false;
            }
        }

        public static int PreviewMagicSkillDamage(
            BattleContext context,
            CardProfile card,
            BattleUnit caster,
            BattleUnit target,
            GridCoord? casterOriginOverride = null)
        {
            if (context == null || card == null || caster == null || target == null)
            {
                return 0;
            }

            GridCoord castOrigin = casterOriginOverride ?? caster.CurGrid;
            int weaponMagicMight =
                caster.EquippedWeapon != null &&
                caster.EquippedWeapon.DamageType == DamageType.Magical
                    ? caster.EquippedWeapon.Might
                    : 0;
            int terrainMagicBonus =
                context.Map.IsInside(castOrigin)
                    ? context.Map.GetTerrain(castOrigin).GetAttackBonus(DamageType.Magical)
                    : 0;

            TerrainProfile targetTerrain =
                context.Map.GetTerrain(target.CurGrid);
            int rawAttack =
                caster.BaseStats.MAtk +
                weaponMagicMight +
                terrainMagicBonus +
                card.Power;
            int magicDefense =
                target.BaseStats.MagicDef +
                targetTerrain.GetDefenseBonus(DamageType.Magical);
            return Math.Max(1, rawAttack - magicDefense);
        }

        private static bool TryValidateCaster(
            BattleContext context,
            UnitId? casterUnitId,
            out BattleUnit caster,
            out string error)
        {
            caster = null;
            error = string.Empty;

            if (!casterUnitId.HasValue)
            {
                error = "Unit skill card requires an unacted ally caster.";
                return false;
            }

            caster = context.Units.GetUnitById(casterUnitId.Value);
            if (caster == null || caster.IsDead)
            {
                error = "Caster unit does not exist or is defeated.";
                return false;
            }

            if (caster.Fac != Faction.Player)
            {
                error = "Only player units can cast player unit skill cards.";
                return false;
            }

            if (caster.HasActed)
            {
                error = $"Unit {caster.DisplayName} has already acted this turn.";
                return false;
            }

            if (!context.Map.IsInside(caster.CurGrid))
            {
                error = "Caster unit is not on the map.";
                return false;
            }

            return true;
        }

        private static bool IsValidTileTarget(
            BattleContext context,
            CardProfile card,
            GridCoord? castOrigin,
            GridCoord grid)
        {
            if (!context.Map.IsInside(grid))
            {
                return false;
            }

            if (castOrigin.HasValue &&
                !IsInSkillRange(card, castOrigin.Value, grid))
            {
                return false;
            }

            if (card.EffectKind != CardEffectKind.SetTerrain)
            {
                return true;
            }

            TerrainType currentType = context.Map.GetTerrainType(grid);
            if (currentType == card.TargetTerrain)
            {
                return false;
            }

            if (!context.Map.GetTerrain(grid).WalkableByFoot)
            {
                return false;
            }

            TerrainProfile nextTerrain =
                TerrainCatalog.Get(card.TargetTerrain);
            if (!nextTerrain.WalkableByFoot &&
                context.Units.GetUnitByGrid(grid) != null)
            {
                return false;
            }

            return true;
        }

        public static List<BattleUnit> GetAffectedEnemyTargets(
            BattleContext context,
            CardProfile card,
            BattleUnit caster,
            GridCoord focusGrid,
            GridCoord? casterOriginOverride = null)
        {
            var result = new List<BattleUnit>();
            if (context == null ||
                card == null ||
                caster == null ||
                !context.Map.IsInside(focusGrid))
            {
                return result;
            }

            GridCoord castOrigin = casterOriginOverride ?? caster.CurGrid;

            if (card.AoeRadius <= 0)
            {
                BattleUnit unitAtFocus = context.Units.GetUnitByGrid(focusGrid);
                if (unitAtFocus != null &&
                    !unitAtFocus.IsDead &&
                    unitAtFocus.Fac == Faction.Enemy)
                {
                    result.Add(unitAtFocus);
                }

                return result;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.IsDead || unit.Fac != Faction.Enemy)
                {
                    continue;
                }

                if (ManhattanDistance(focusGrid, unit.CurGrid) <= card.AoeRadius)
                {
                    result.Add(unit);
                }
            }

            result.Sort((left, right) =>
            {
                int focusCompare =
                    ManhattanDistance(focusGrid, left.CurGrid)
                        .CompareTo(ManhattanDistance(focusGrid, right.CurGrid));
                if (focusCompare != 0)
                {
                    return focusCompare;
                }

                int casterCompare =
                    ManhattanDistance(castOrigin, left.CurGrid)
                        .CompareTo(ManhattanDistance(castOrigin, right.CurGrid));
                if (casterCompare != 0)
                {
                    return casterCompare;
                }

                return left.Id.Value.CompareTo(right.Id.Value);
            });

            return result;
        }

        public static BattleUnit SelectForecastPrimaryEnemy(
            IReadOnlyList<BattleUnit> affectedEnemies,
            GridCoord focusGrid,
            GridCoord? casterOrigin = null)
        {
            if (affectedEnemies == null || affectedEnemies.Count == 0)
            {
                return null;
            }

            BattleUnit best = null;
            int bestFocusDistance = int.MaxValue;
            int bestCasterDistance = int.MaxValue;

            for (int i = 0; i < affectedEnemies.Count; i++)
            {
                BattleUnit candidate = affectedEnemies[i];
                if (candidate == null || candidate.IsDead)
                {
                    continue;
                }

                if (candidate.CurGrid == focusGrid)
                {
                    return candidate;
                }

                int focusDistance = ManhattanDistance(focusGrid, candidate.CurGrid);
                int casterDistance = casterOrigin.HasValue
                    ? ManhattanDistance(casterOrigin.Value, candidate.CurGrid)
                    : 0;

                bool isBetter = best == null ||
                    focusDistance < bestFocusDistance ||
                    (focusDistance == bestFocusDistance && casterDistance < bestCasterDistance) ||
                    (focusDistance == bestFocusDistance &&
                     casterDistance == bestCasterDistance &&
                     candidate.Id.Value < best.Id.Value);

                if (isBetter)
                {
                    best = candidate;
                    bestFocusDistance = focusDistance;
                    bestCasterDistance = casterDistance;
                }
            }

            return best;
        }

        public static bool TryCalculateSkillCombatForecast(
            BattleContext context,
            CardProfile card,
            BattleUnit caster,
            GridCoord focusGrid,
            GridCoord? casterOriginOverride,
            out CombatForecastResult forecast,
            out BattleUnit primaryTarget,
            out List<BattleUnit> affectedEnemies)
        {
            forecast = default;
            primaryTarget = null;
            affectedEnemies = new List<BattleUnit>();

            if (context == null ||
                card == null ||
                caster == null ||
                caster.IsDead ||
                card.EffectKind != CardEffectKind.MagicDamageNoCounter ||
                !context.Map.IsInside(focusGrid))
            {
                return false;
            }

            GridCoord castOrigin = casterOriginOverride ?? caster.CurGrid;
            if (!context.Map.IsInside(castOrigin))
            {
                return false;
            }

            affectedEnemies = GetAffectedEnemyTargets(
                context,
                card,
                caster,
                focusGrid,
                castOrigin);
            primaryTarget = SelectForecastPrimaryEnemy(
                affectedEnemies,
                focusGrid,
                castOrigin);
            if (primaryTarget == null || primaryTarget.Id == caster.Id)
            {
                return false;
            }

            int rawDamage = PreviewMagicSkillDamage(
                context,
                card,
                caster,
                primaryTarget,
                castOrigin);
            int defenderHpDamage = Math.Max(0, rawDamage - primaryTarget.Shield);
            int defenderProjectedHp = Math.Max(0, primaryTarget.CurHP - defenderHpDamage);
            int distance = ManhattanDistance(castOrigin, primaryTarget.CurGrid);

            var attackerForecast = new CombatSideForecast(
                caster.Id,
                caster.CurHP,
                caster.BaseStats.MaxHP,
                rawDamage,
                100,
                caster.CurHP,
                true);
            var defenderForecast = new CombatSideForecast(
                primaryTarget.Id,
                primaryTarget.CurHP,
                primaryTarget.BaseStats.MaxHP,
                0,
                0,
                defenderProjectedHp,
                false);

            forecast = new CombatForecastResult(
                caster.Id,
                primaryTarget.Id,
                distance,
                attackerForecast,
                defenderForecast);
            return true;
        }

        private static bool IsInSkillRange(
            CardProfile card,
            GridCoord origin,
            GridCoord target)
        {
            int distance = ManhattanDistance(origin, target);
            return distance >= card.MinRange && distance <= card.MaxRange;
        }

        private static int ManhattanDistance(GridCoord from, GridCoord to)
        {
            return Math.Abs(from.x - to.x) + Math.Abs(from.y - to.y);
        }
    }
}
