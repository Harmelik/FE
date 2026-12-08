using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleCameraFocusBoundsTests
    {
        [Test]
        public void ClampKeepsFocusInsideMap()
        {
            var bounds =
                new BattleCameraFocusBounds(
                    -1f,
                    10f,
                    -2f,
                    8f);

            Assert.That(
                bounds.Clamp(new Vector3(4f, 3f, 2f)),
                Is.EqualTo(new Vector3(4f, 3f, 2f)));
            Assert.That(
                bounds.Clamp(new Vector3(-5f, 3f, -7f)),
                Is.EqualTo(new Vector3(-1f, 3f, -2f)));
            Assert.That(
                bounds.Clamp(new Vector3(20f, 3f, 12f)),
                Is.EqualTo(new Vector3(10f, 3f, 8f)));
        }

        [Test]
        public void InitialFocusUsesFirstPlayerInsteadOfLargeMapCenter()
        {
            BattleContext context =
                CreateContext(width: 100, height: 50);

            GridCoord initial =
                BattleCameraMapQuery.FindInitialGrid(
                    context,
                    preferredGrid: null);

            Assert.That(initial, Is.EqualTo(new GridCoord(1, 2)));
        }

        [Test]
        public void OverviewDistanceExpandsForLargeMap()
        {
            float distance =
                BattleCameraMapQuery.CalculateOverviewDistance(
                    mapWidth: 100,
                    mapHeight: 50,
                    cellSize: 1f,
                    fieldOfView: 60f,
                    aspect: 16f / 9f,
                    configuredMaximum: 20f);

            Assert.That(distance, Is.GreaterThan(40f));
            Assert.That(distance, Is.LessThan(60f));
        }

        private static BattleContext CreateContext(
            int width,
            int height)
        {
            var map = new BattleMap(width, height);
            var units = new BattleUnitController();
            var player = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "Player",
                new UnitStats(
                    20,
                    5,
                    1,
                    0,
                    0,
                    100,
                    0,
                    1,
                    1,
                    1),
                new GridCoord(1, 2));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "Enemy",
                new UnitStats(
                    20,
                    5,
                    1,
                    0,
                    0,
                    100,
                    0,
                    1,
                    1,
                    1),
                new GridCoord(90, 40));

            Assert.That(units.AddUnit(player, map), Is.Not.Null);
            Assert.That(units.AddUnit(enemy, map), Is.Not.Null);

            return new BattleContext(
                map,
                units,
                new SeededBattleRandom(1),
                new BattleTurnController(units));
        }
    }
}
