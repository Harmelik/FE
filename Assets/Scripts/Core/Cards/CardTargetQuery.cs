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
                !caster.IsOnBoard ||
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
                !caster.IsOnBoard ||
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
                        card,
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
                        if (!unit.IsOnBoard || unit.Fac != requiredFaction)
                        {
                            continue;
                        }

                        if (castOrigin.HasValue &&
                            !IsInSkillRange(context, card, castOrigin.Value, unit.CurGrid))
                        {
                            continue;
                        }

                        grids.Add(unit.CurGrid);
                    }

                    break;
                }

                case CardTargetKind.Direction:
                {
                    if (caster != null && castOrigin.HasValue)
                    {
                        List<CardinalDirection> validDirs =
                            GetValidDirections(context, card, caster.Id, castOrigin.Value);
                        var seen = new HashSet<GridCoord>();
                        for (int i = 0; i < validDirs.Count; i++)
                        {
                            List<GridCoord> dirGrids = card.AreaShape.ResolveAffectedGrids(
                                context.Map,
                                castOrigin.Value,
                                validDirs[i]);
                            for (int j = 0; j < dirGrids.Count; j++)
                            {
                                if (seen.Add(dirGrids[j]))
                                {
                                    grids.Add(dirGrids[j]);
                                }
                            }
                        }
                    }

                    break;
                }

                case CardTargetKind.Self:
                {
                    if (card.CastMode == CardCastMode.CommanderTactic)
                    {
                        grids.Add(default);
                    }
                    else if (caster != null && castOrigin.HasValue)
                    {
                        bool hasTarget =
                            IsSelfBuffOnlyCard(card) ||
                            (IsAllyHealingCard(card)
                                ? GetAffectedAllyTargetsInShape(context, card, caster, castOrigin.Value).Count > 0
                                : GetAffectedEnemyTargetsInShape(context, card, caster, castOrigin.Value).Count > 0);
                        if (hasTarget)
                        {
                            grids.Add(castOrigin.Value);
                        }
                    }

                    break;
                }
            }

            return grids;
        }

        public static List<CardinalDirection> GetValidDirections(
            BattleContext context,
            CardProfile card,
            UnitId casterUnitId,
            GridCoord? casterOriginOverride = null)
        {
            var directions = new List<CardinalDirection>();
            if (context == null ||
                card == null ||
                card.AreaShape.Kind != CardAreaShapeKind.DirectionalPattern ||
                !TryValidateCaster(context, card, casterUnitId, out BattleUnit caster, out _))
            {
                return directions;
            }

            GridCoord origin = casterOriginOverride ?? caster.CurGrid;
            if (!context.Map.IsInside(origin))
            {
                return directions;
            }

            CardinalDirection[] allDirs =
            {
                CardinalDirection.North,
                CardinalDirection.East,
                CardinalDirection.South,
                CardinalDirection.West
            };

            for (int i = 0; i < allDirs.Length; i++)
            {
                List<GridCoord> affected = card.AreaShape.ResolveAffectedGrids(
                    context.Map,
                    origin,
                    allDirs[i]);
                for (int j = 0; j < affected.Count; j++)
                {
                    BattleUnit occupant = context.Units.GetUnitByGrid(affected[j]);
                    if (occupant != null && occupant.IsOnBoard && occupant.Fac == Faction.Enemy)
                    {
                        directions.Add(allDirs[i]);
                        break;
                    }
                }
            }

            return directions;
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
                        card,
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
                    if (targetUnit == null || !targetUnit.IsOnBoard)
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
                        !IsInSkillRange(context, card, castOrigin.Value, targetUnit.CurGrid))
                    {
                        error = "Target unit is outside skill range.";
                        return false;
                    }

                    return true;
                }

                case CardTargetKind.Direction:
                {
                    if (!target.Direction.HasValue)
                    {
                        error = "Directional card requires a cardinal direction.";
                        return false;
                    }

                    if (caster == null || !castOrigin.HasValue)
                    {
                        error = "Directional skill requires a valid caster.";
                        return false;
                    }

                    List<GridCoord> affected = card.AreaShape.ResolveAffectedGrids(
                        context.Map,
                        castOrigin.Value,
                        target.Direction.Value,
                        target.AnchorOverride);

                    bool hitsEnemy = false;
                    for (int i = 0; i < affected.Count; i++)
                    {
                        BattleUnit occupant = context.Units.GetUnitByGrid(affected[i]);
                        if (occupant != null && occupant.IsOnBoard && occupant.Fac == Faction.Enemy)
                        {
                            hitsEnemy = true;
                            break;
                        }
                    }

                    if (!hitsEnemy)
                    {
                        error = "No valid enemy target inside directional area.";
                        return false;
                    }

                    return true;
                }

                case CardTargetKind.Self:
                {
                    if (card.CastMode == CardCastMode.CommanderTactic)
                    {
                        return true;
                    }

                    if (caster == null || !castOrigin.HasValue)
                    {
                        error = "Self-centered skill requires a valid caster.";
                        return false;
                    }

                    if (card.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond && !IsSelfBuffOnlyCard(card))
                    {
                        if (IsAllyHealingCard(card))
                        {
                            if (GetAffectedAllyTargetsInShape(context, card, caster, castOrigin.Value).Count == 0)
                            {
                                error = "No ally targets inside self-centered area.";
                                return false;
                            }
                        }
                        else if (GetAffectedEnemyTargetsInShape(context, card, caster, castOrigin.Value).Count == 0)
                        {
                            error = "No enemy targets inside self-centered area.";
                            return false;
                        }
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

            CardEffectAtom magicAtom = null;
            for (int i = 0; i < card.Effects.Count; i++)
            {
                if (card.Effects[i].Kind == CardEffectAtomKind.DealMagicalDamage)
                {
                    magicAtom = card.Effects[i];
                    break;
                }
            }

            int damage = magicAtom != null
                ? PreviewSkillDamage(context, magicAtom, caster, target, casterOriginOverride)
                : PreviewSkillDamage(
                    context,
                    CardEffectAtom.MagicalDamage(card.Power),
                    caster,
                    target,
                    casterOriginOverride);

            return card.EffectKind == CardEffectKind.MagicDamageNoCounter
                ? Math.Max(1, damage)
                : damage;
        }

        public static int PreviewSkillDamage(
            BattleContext context,
            CardEffectAtom atom,
            BattleUnit caster,
            BattleUnit target,
            GridCoord? casterOriginOverride = null)
        {
            if (context == null || atom == null || caster == null || target == null)
            {
                return 0;
            }

            if (atom.Kind != CardEffectAtomKind.DealPhysicalDamage &&
                atom.Kind != CardEffectAtomKind.DealMagicalDamage)
            {
                return 0;
            }

            bool isMagical = atom.Kind == CardEffectAtomKind.DealMagicalDamage;
            DamageType damageType = isMagical ? DamageType.Magical : DamageType.Physical;
            GridCoord castOrigin = casterOriginOverride ?? caster.CurGrid;

            int terrainAttackBonus = context.Map.IsInside(castOrigin)
                ? context.Map.GetTerrain(castOrigin).GetAttackBonus(damageType)
                : 0;
            TerrainProfile targetTerrain = context.Map.GetTerrain(target.CurGrid);

            int allStats = caster.GetStatusSum(UnitStatusType.AllStatsDelta);
            int baseStat = isMagical
                ? caster.BaseStats.MAtk + caster.GetStatusSum(UnitStatusType.MAtkDelta)
                : caster.BaseStats.PAtk + caster.GetStatusSum(UnitStatusType.PAtkDelta);
            int rawAttack = Math.Max(0, baseStat + allStats + terrainAttackBonus + atom.Power);

            if (atom.EffectiveAgainstMovement.HasValue &&
                target.MovementType == atom.EffectiveAgainstMovement.Value &&
                atom.EffectivenessMultiplier > 1)
            {
                rawAttack *= atom.EffectivenessMultiplier;
            }

            int defense = target.GetEffectiveDefense(damageType, targetTerrain);
            int baseDamage = Math.Max(0, rawAttack - defense);
            return Math.Max(0, baseDamage + caster.GetNextStrikeDamageBonus());
        }

        public static bool DoesCasterMeetWeaponRequirement(
            BattleUnit caster,
            CasterWeaponRequirement requirement)
        {
            if (caster == null)
            {
                return false;
            }

            WeaponProfile weapon = caster.EquippedWeapon;
            return requirement switch
            {
                CasterWeaponRequirement.Any => true,
                CasterWeaponRequirement.Bow => weapon.Category == WeaponCategory.Bow,
                CasterWeaponRequirement.Tome => weapon.Category == WeaponCategory.Tome,
                CasterWeaponRequirement.Sword => weapon.Category == WeaponCategory.Sword,
                CasterWeaponRequirement.Lance => weapon.Category == WeaponCategory.Lance,
                CasterWeaponRequirement.Axe => weapon.Category == WeaponCategory.Axe,
                CasterWeaponRequirement.Crossbow => weapon.Category == WeaponCategory.Crossbow,
                CasterWeaponRequirement.Physical => weapon.DamageType == DamageType.Physical,
                CasterWeaponRequirement.Melee =>
                    weapon.DamageType == DamageType.Physical && weapon.MaxRange <= 1,
                CasterWeaponRequirement.Shielded => caster.Shield > 0,
                _ => true
            };
        }

        private static bool TryValidateCaster(
            BattleContext context,
            CardProfile card,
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
            if (caster == null || !caster.IsOnBoard)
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

            if (!DoesCasterMeetWeaponRequirement(caster, card.CasterRequirement))
            {
                error = $"{caster.DisplayName} does not meet weapon/state requirement ({card.CasterRequirement}) for {card.DisplayName}.";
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

            if (castOrigin.HasValue)
            {
                if (!IsInSkillRange(context, card, castOrigin.Value, grid))
                {
                    return false;
                }
            }
            else if (card.CastMode == CardCastMode.CommanderTactic &&
                     GetEffectiveMaxRange(context, card) > 0)
            {
                bool inRangeOfAnyAlly = false;
                foreach (BattleUnit unit in context.Units.AllUnits)
                {
                    if (unit.IsOnBoard &&
                        unit.Fac == Faction.Player &&
                        IsInSkillRange(context, card, unit.CurGrid, grid))
                    {
                        inRangeOfAnyAlly = true;
                        break;
                    }
                }

                if (!inRangeOfAnyAlly)
                {
                    return false;
                }
            }

            if (card.AreaShape.Kind == CardAreaShapeKind.UnoccupiedTile &&
                (!context.Map.GetTerrain(grid).WalkableByFoot ||
                 context.Units.GetUnitByGrid(grid) != null))
            {
                return false;
            }

            bool hasTileAtom = false;
            for (int i = 0; i < card.Effects.Count; i++)
            {
                CardEffectAtom atom = card.Effects[i];
                if (atom.Kind == CardEffectAtomKind.PlaceOverlay)
                {
                    hasTileAtom = true;
                    if (!context.Map.GetTerrain(grid).WalkableByFoot)
                    {
                        return false;
                    }

                    if (atom.OverlayType == TileOverlayType.Trap &&
                        context.Units.GetUnitByGrid(grid) != null)
                    {
                        return false;
                    }

                    if (context.Map.TryGetOverlay(grid, out TileOverlayInstance existingOverlay) &&
                        existingOverlay.Type == atom.OverlayType)
                    {
                        return false;
                    }
                }
                else if (atom.Kind == CardEffectAtomKind.ReplaceBaseTerrain)
                {
                    hasTileAtom = true;
                    TerrainType currentBase = context.Map.GetBaseTerrainType(grid);
                    if (currentBase == atom.TerrainType)
                    {
                        return false;
                    }

                    if (!context.Map.GetTerrain(grid).WalkableByFoot)
                    {
                        return false;
                    }

                    TerrainProfile nextTerrain = TerrainCatalog.Get(atom.TerrainType);
                    if (!nextTerrain.WalkableByFoot &&
                        context.Units.GetUnitByGrid(grid) != null)
                    {
                        return false;
                    }
                }
            }

            if (hasTileAtom || card.EffectKind != CardEffectKind.SetTerrain)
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

            TerrainProfile legacyNext = TerrainCatalog.Get(card.TargetTerrain);
            if (!legacyNext.WalkableByFoot &&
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

            if (card.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond)
            {
                return GetAffectedEnemyTargetsInShape(context, card, caster, castOrigin);
            }

            int radius = Math.Max(card.AoeRadius, card.AreaShape.Radius);
            if (radius <= 0)
            {
                BattleUnit unitAtFocus = context.Units.GetUnitByGrid(focusGrid);
                if (unitAtFocus != null &&
                    unitAtFocus.IsOnBoard &&
                    unitAtFocus.Fac == Faction.Enemy)
                {
                    result.Add(unitAtFocus);
                }

                return result;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unit.IsOnBoard || unit.Fac != Faction.Enemy)
                {
                    continue;
                }

                if (ManhattanDistance(focusGrid, unit.CurGrid) <= radius)
                {
                    result.Add(unit);
                }
            }

            SortAffectedEnemies(result, focusGrid, castOrigin);
            return result;
        }

        public static List<BattleUnit> GetAffectedEnemyTargetsInShape(
            BattleContext context,
            CardProfile card,
            BattleUnit caster,
            GridCoord castOrigin,
            CardinalDirection? direction = null,
            GridCoord? anchorOverride = null)
        {
            var result = new List<BattleUnit>();
            if (context == null || card == null)
            {
                return result;
            }

            List<GridCoord> grids = card.AreaShape.ResolveAffectedGrids(
                context.Map,
                castOrigin,
                direction,
                anchorOverride,
                card.AoeRadius);

            for (int i = 0; i < grids.Count; i++)
            {
                BattleUnit unit = context.Units.GetUnitByGrid(grids[i]);
                if (unit != null && unit.IsOnBoard && unit.Fac == Faction.Enemy)
                {
                    result.Add(unit);
                }
            }

            GridCoord sortAnchor = anchorOverride ?? castOrigin;
            SortAffectedEnemies(result, sortAnchor, castOrigin);
            return result;
        }

        public static bool IsSelfBuffOnlyCard(CardProfile card)
        {
            if (card?.Effects == null || card.Effects.Count == 0)
            {
                return false;
            }

            bool hasCasterEffect = false;
            for (int i = 0; i < card.Effects.Count; i++)
            {
                CardEffectAtom atom = card.Effects[i];
                if (atom.Kind == CardEffectAtomKind.DealPhysicalDamage ||
                    atom.Kind == CardEffectAtomKind.DealMagicalDamage)
                {
                    return false;
                }

                if (atom.TargetCaster &&
                    (atom.Kind == CardEffectAtomKind.ApplyStatus || atom.Kind == CardEffectAtomKind.Heal))
                {
                    hasCasterEffect = true;
                }
            }

            return hasCasterEffect;
        }

        public static bool IsAllyHealingCard(CardProfile card)
        {
            if (card?.Effects == null || card.Effects.Count == 0)
            {
                return false;
            }

            bool hasHeal = false;
            for (int i = 0; i < card.Effects.Count; i++)
            {
                CardEffectAtomKind kind = card.Effects[i].Kind;
                if (kind == CardEffectAtomKind.DealPhysicalDamage ||
                    kind == CardEffectAtomKind.DealMagicalDamage)
                {
                    return false;
                }

                if (kind == CardEffectAtomKind.Heal)
                {
                    hasHeal = true;
                }
            }

            return hasHeal;
        }

        public static int GetTotalHealPower(CardProfile card)
        {
            if (card?.Effects == null)
            {
                return 0;
            }

            int total = 0;
            for (int i = 0; i < card.Effects.Count; i++)
            {
                if (card.Effects[i].Kind == CardEffectAtomKind.Heal)
                {
                    total += card.Effects[i].Power;
                }
            }

            return total;
        }

        public static List<BattleUnit> GetAffectedAllyTargetsInShape(
            BattleContext context,
            CardProfile card,
            BattleUnit caster,
            GridCoord castOrigin,
            CardinalDirection? direction = null,
            GridCoord? anchorOverride = null)
        {
            var result = new List<BattleUnit>();
            if (context == null || card == null)
            {
                return result;
            }

            List<GridCoord> grids = card.AreaShape.ResolveAffectedGrids(
                context.Map,
                castOrigin,
                direction,
                anchorOverride,
                card.AoeRadius);

            bool casterIncludedInShape = false;
            for (int i = 0; i < grids.Count; i++)
            {
                GridCoord grid = grids[i];
                if (grid == castOrigin)
                {
                    casterIncludedInShape = true;
                }

                BattleUnit unit = context.Units.GetUnitByGrid(grid);
                if (unit != null &&
                    unit.IsOnBoard &&
                    unit.Fac == Faction.Player &&
                    (caster == null || unit.Id != caster.Id) &&
                    !result.Contains(unit))
                {
                    result.Add(unit);
                }
            }

            if (caster != null &&
                caster.IsOnBoard &&
                caster.Fac == Faction.Player &&
                casterIncludedInShape &&
                !result.Contains(caster))
            {
                result.Add(caster);
            }

            GridCoord sortAnchor = anchorOverride ?? castOrigin;
            SortAffectedEnemies(result, sortAnchor, castOrigin);
            return result;
        }

        private static void SortAffectedEnemies(
            List<BattleUnit> units,
            GridCoord focusGrid,
            GridCoord castOrigin)
        {
            units.Sort((left, right) =>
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
                if (candidate == null || !candidate.IsOnBoard)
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
            return TryCalculateSkillCombatForecast(
                context,
                card,
                caster,
                focusGrid,
                casterOriginOverride,
                direction: null,
                anchorOverride: null,
                out forecast,
                out primaryTarget,
                out affectedEnemies);
        }

        public static bool TryCalculateSkillCombatForecast(
            BattleContext context,
            CardProfile card,
            BattleUnit caster,
            GridCoord focusGrid,
            GridCoord? casterOriginOverride,
            CardinalDirection? direction,
            GridCoord? anchorOverride,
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
                !caster.IsOnBoard)
            {
                return false;
            }

            CardEffectAtom primaryDamageAtom = FindPrimaryDamageAtom(card);
            if (primaryDamageAtom == null &&
                card.EffectKind != CardEffectKind.MagicDamageNoCounter)
            {
                return false;
            }

            GridCoord castOrigin = casterOriginOverride ?? caster.CurGrid;
            if (!context.Map.IsInside(castOrigin))
            {
                return false;
            }

            if (card.AreaShape.Kind == CardAreaShapeKind.DirectionalPattern ||
                card.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond)
            {
                affectedEnemies = GetAffectedEnemyTargetsInShape(
                    context,
                    card,
                    caster,
                    castOrigin,
                    direction,
                    anchorOverride);
            }
            else
            {
                if (!context.Map.IsInside(focusGrid))
                {
                    return false;
                }

                affectedEnemies = GetAffectedEnemyTargets(
                    context,
                    card,
                    caster,
                    focusGrid,
                    castOrigin);
            }

            GridCoord sortFocus = anchorOverride ?? (context.Map.IsInside(focusGrid) ? focusGrid : castOrigin);
            primaryTarget = SelectForecastPrimaryEnemy(
                affectedEnemies,
                sortFocus,
                castOrigin);
            if (primaryTarget == null || primaryTarget.Id == caster.Id)
            {
                return false;
            }

            int rawDamage = primaryDamageAtom != null &&
                            primaryDamageAtom.Kind == CardEffectAtomKind.DealPhysicalDamage
                ? PreviewSkillDamage(context, primaryDamageAtom, caster, primaryTarget, castOrigin)
                : PreviewMagicSkillDamage(context, card, caster, primaryTarget, castOrigin);
            int nextStrikeBonus = caster.GetNextStrikeDamageBonus();
            int baseSkillDamage = nextStrikeBonus > 0
                ? Math.Max(0, rawDamage - nextStrikeBonus)
                : rawDamage;
            int defenderHpDamage = Math.Max(0, rawDamage - primaryTarget.Shield);
            int defenderProjectedHp = Math.Max(0, primaryTarget.CurHP - defenderHpDamage);
            int distance = ManhattanDistance(castOrigin, primaryTarget.CurGrid);

            var attackerForecast = new CombatSideForecast(
                caster.Id,
                caster.CurHP,
                caster.BaseStats.MaxHP,
                baseSkillDamage,
                100,
                caster.CurHP,
                true,
                firstStrikeDamage: rawDamage);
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

        private static CardEffectAtom FindPrimaryDamageAtom(CardProfile card)
        {
            if (card?.Effects == null)
            {
                return null;
            }

            for (int i = 0; i < card.Effects.Count; i++)
            {
                CardEffectAtomKind kind = card.Effects[i].Kind;
                if (kind == CardEffectAtomKind.DealPhysicalDamage ||
                    kind == CardEffectAtomKind.DealMagicalDamage)
                {
                    return card.Effects[i];
                }
            }

            return null;
        }

        private static int GetEffectiveMaxRange(BattleContext context, CardProfile card)
        {
            if (card == null)
            {
                return 0;
            }

            return context?.Rules != null
                ? context.Rules.GetEffectiveMaxRange(context, card)
                : card.MaxRange;
        }

        private static bool IsInSkillRange(
            BattleContext context,
            CardProfile card,
            GridCoord origin,
            GridCoord target)
        {
            int distance = ManhattanDistance(origin, target);
            int effectiveMax = GetEffectiveMaxRange(context, card);
            return distance >= card.MinRange && distance <= effectiveMax;
        }

        private static int ManhattanDistance(GridCoord from, GridCoord to)
        {
            return Math.Abs(from.x - to.x) + Math.Abs(from.y - to.y);
        }
    }
}
