using System;
using System.Collections.Generic;

namespace FE.Core
{
    public static class AttackRangeQuery
    {
        public static HashSet<GridCoord> TryCalculateAttackRangesByGrid(
            BattleUnit unit,
            BattleMap map,
            GridCoord startPosition)
        {
            return TryCalculateAttackRangesByGrid(
                unit,
                map,
                startPosition,
                useAllEquippableWeapons: true);
        }

        public static HashSet<GridCoord> TryCalculateAttackRangesByGrid(
            BattleUnit unit,
            BattleMap map,
            GridCoord startPosition,
            bool useAllEquippableWeapons)
        {
            if (unit == null ||
                map == null ||
                !unit.IsOnBoard ||
                !map.IsInside(startPosition))
            {
                return null;
            }

            var weaponRanges = new List<(int minRange, int maxRange)>();
            int overallMaxRange = 0;

            if (useAllEquippableWeapons && unit.Inventory != null && unit.Inventory.Count > 0)
            {
                for (int i = 0; i < unit.Inventory.Count; i++)
                {
                    if (!unit.CanEquipInventorySlot(i))
                    {
                        continue;
                    }

                    WeaponProfile weapon = unit.Inventory[i].Weapon;
                    var pair = (weapon.MinRange, weapon.MaxRange);
                    if (!weaponRanges.Contains(pair))
                    {
                        weaponRanges.Add(pair);
                    }

                    if (weapon.MaxRange > overallMaxRange)
                    {
                        overallMaxRange = weapon.MaxRange;
                    }
                }
            }

            if (weaponRanges.Count == 0)
            {
                weaponRanges.Add((unit.EquippedWeapon.MinRange, unit.EquippedWeapon.MaxRange));
                overallMaxRange = unit.EquippedWeapon.MaxRange;
            }

            var result = new HashSet<GridCoord>();

            for (int y = startPosition.y - overallMaxRange;
                 y <= startPosition.y + overallMaxRange;
                 y++)
            {
                for (int x = startPosition.x - overallMaxRange;
                     x <= startPosition.x + overallMaxRange;
                     x++)
                {
                    var coord = new GridCoord(x, y);

                    if (!map.IsInside(coord))
                    {
                        continue;
                    }

                    int distance =
                        Math.Abs(startPosition.x - coord.x) +
                        Math.Abs(startPosition.y - coord.y);

                    for (int r = 0; r < weaponRanges.Count; r++)
                    {
                        (int minRange, int maxRange) = weaponRanges[r];
                        if (distance >= minRange && distance <= maxRange)
                        {
                            result.Add(coord);
                            break;
                        }
                    }
                }
            }

            return result;
        }

        public static HashSet<GridCoord> TryCalculateAttackRangesForWeapon(
            BattleMap map,
            GridCoord startPosition,
            WeaponProfile weapon)
        {
            var result = new HashSet<GridCoord>();
            if (map == null || weapon == null || !map.IsInside(startPosition))
            {
                return result;
            }

            int minRange = weapon.MinRange;
            int maxRange = weapon.MaxRange;

            for (int y = startPosition.y - maxRange; y <= startPosition.y + maxRange; y++)
            {
                for (int x = startPosition.x - maxRange; x <= startPosition.x + maxRange; x++)
                {
                    var coord = new GridCoord(x, y);
                    if (!map.IsInside(coord))
                    {
                        continue;
                    }

                    int distance = Math.Abs(startPosition.x - coord.x) + Math.Abs(startPosition.y - coord.y);
                    if (distance >= minRange && distance <= maxRange)
                    {
                        result.Add(coord);
                    }
                }
            }

            return result;
        }

        public static HashSet<GridCoord> CalculateCoverage(
            BattleUnit unit,
            BattleMap map,
            MovementRange movementRange)
        {
            var result = new HashSet<GridCoord>();

            if (unit == null ||
                map == null ||
                movementRange == null ||
                !unit.IsOnBoard ||
                movementRange.UnitId != unit.Id)
            {
                return result;
            }

            foreach (GridCoord destination in movementRange.Destinations)
            {
                HashSet<GridCoord> exactRange = TryCalculateAttackRangesByGrid(unit, map, destination);

                if (exactRange == null)
                {
                    continue;
                }

                result.UnionWith(exactRange);
            }

            return result;
        }

        public static HashSet<GridCoord> CalculateGlobalEnemyDangerZone(BattleContext context)
        {
            var result = new HashSet<GridCoord>();
            if (context == null || context.Map == null || context.Units == null)
            {
                return result;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit == null ||
                    !unit.IsOnBoard ||
                    unit.Fac != Faction.Enemy)
                {
                    continue;
                }

                if (!MovementQuery.TryCalculate(
                        unit,
                        context.Map,
                        context.Units,
                        out MovementRange movement))
                {
                    continue;
                }

                HashSet<GridCoord> coverage = CalculateCoverage(
                    unit,
                    context.Map,
                    movement);
                if (coverage != null)
                {
                    result.UnionWith(coverage);
                }
            }

            return result;
        }
    }

    public static class AttackTargetQuery
    {
        public static List<BattleUnit> TryCalculateCanAttackTargets(
            BattleContext context,
            BattleUnit attacker,
            GridCoord startPosition)
        {
            var result = new List<BattleUnit>();

            if (context == null ||
                attacker == null ||
                !attacker.IsOnBoard)
            {
                return result;
            }

            HashSet<GridCoord> attackRange =
                AttackRangeQuery.TryCalculateAttackRangesByGrid(
                    attacker,
                    context.Map,
                    startPosition);

            if (attackRange == null)
            {
                return result;
            }

            return FindTargetsInRange(
                context,
                attacker,
                attackRange);
        }

        public static List<BattleUnit> FindTargetsInRange(
            BattleContext context,
            BattleUnit attacker,
            ISet<GridCoord> attackRange)
        {
            var result = new List<BattleUnit>();

            if (context == null ||
                attacker == null ||
                attackRange == null ||
                !attacker.IsOnBoard)
            {
                return result;
            }

            foreach (BattleUnit target in context.Units.AllUnits)
            {
                if (target == null ||
                    !target.IsOnBoard ||
                    ReferenceEquals(target, attacker) ||
                    target.Fac == attacker.Fac)
                {
                    continue;
                }

                if (attackRange.Contains(target.CurGrid))
                {
                    result.Add(target);
                }
            }

            return result;
        }
    }
}
