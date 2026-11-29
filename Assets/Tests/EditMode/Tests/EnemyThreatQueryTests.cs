using System.Linq;
using FE.Core;
using NUnit.Framework;

namespace FE.Tests
{
    public class EnemyThreatQueryTests
    {
        [Test]
        public void EnemyAlreadyInRangeThreatensTarget()
        {
            BattleUnit enemy = CreateEnemy(
                1,
                new GridCoord(1, 0),
                movement: 3,
                attackRange: 1);
            BattleContext context = CreateContext(
                new BattleMap(5, 3),
                enemy);

            var sources = EnemyThreatQuery.GetThreatSources(
                context,
                new GridCoord(0, 0));

            Assert.That(sources.Count, Is.EqualTo(1));
            Assert.That(sources[0].EnemyId, Is.EqualTo(enemy.Id));
            Assert.That(
                sources[0].AttackPosition,
                Is.EqualTo(enemy.CurGrid));
        }

        [Test]
        public void EnemyCanMoveThenAttackTarget()
        {
            BattleUnit enemy = CreateEnemy(
                1,
                new GridCoord(3, 0),
                movement: 2,
                attackRange: 1);
            BattleContext context = CreateContext(
                new BattleMap(5, 3),
                enemy);

            var sources = EnemyThreatQuery.GetThreatSources(
                context,
                new GridCoord(0, 0));

            Assert.That(sources.Count, Is.EqualTo(1));
            Assert.That(
                IsAdjacentTo(
                    sources[0].AttackPosition,
                    new GridCoord(0, 0)),
                Is.True);
            Assert.That(
                sources[0].AttackPosition,
                Is.Not.EqualTo(enemy.CurGrid));
        }

        [Test]
        public void WallCanPreventEnemyFromReachingAttackPosition()
        {
            BattleUnit enemy = CreateEnemy(
                1,
                new GridCoord(3, 0),
                movement: 2,
                attackRange: 1);
            BattleMap map = new BattleMap(5, 3);
            map.SetTerrain(new GridCoord(1, 0), TerrainType.Wall);
            BattleContext context = CreateContext(map, enemy);

            var sources = EnemyThreatQuery.GetThreatSources(
                context,
                new GridCoord(0, 0));

            Assert.That(sources.Count, Is.EqualTo(0));
        }

        [Test]
        public void DeadEnemyDoesNotThreatenTarget()
        {
            BattleUnit enemy = CreateEnemy(
                1,
                new GridCoord(1, 0),
                movement: 3,
                attackRange: 1);
            BattleContext context = CreateContext(
                new BattleMap(5, 3),
                enemy);
            enemy.ApplyDamage(enemy.BaseStats.MaxHP);

            var sources = EnemyThreatQuery.GetThreatSources(
                context,
                new GridCoord(0, 0));

            Assert.That(sources.Count, Is.EqualTo(0));
        }

        private static bool IsAdjacentTo(
            GridCoord left,
            GridCoord right)
        {
            return
                System.Math.Abs(left.x - right.x) +
                System.Math.Abs(left.y - right.y) == 1;
        }

        private static BattleContext CreateContext(
            BattleMap map,
            params BattleUnit[] enemies)
        {
            var units = new BattleUnitController();

            foreach (BattleUnit enemy in enemies)
            {
                Assert.That(
                    units.AddUnit(enemy, map),
                    Is.Not.Null);
            }

            return new BattleContext(
                map,
                units,
                new SeededBattleRandom(1),
                new BattleTurnController(units));
        }

        private static BattleUnit CreateEnemy(
            int id,
            GridCoord grid,
            int movement,
            int attackRange)
        {
            return new BattleUnit(
                new UnitId(id),
                Faction.Enemy,
                $"Enemy{id}",
                1,
                new UnitClassProfile(
                    "Test",
                    WeaponCategory.Sword,
                    movement),
                new WeaponProfile(
                    "Test Weapon",
                    WeaponCategory.Sword,
                    DamageType.Physical,
                    0,
                    0,
                    0,
                    attackRange,
                    attackRange),
                new UnitStats(
                    20,
                    5,
                    1,
                    0,
                    0,
                    100,
                    0),
                grid);
        }
    }
}
