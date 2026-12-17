using System.Collections.Generic;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FE.Tests
{
    public class BattleDangerZoneTests
    {
        private static UnitStats MakeStats(
            int maxHp = 24,
            int patk = 8,
            int movement = 2,
            int maxRange = 1)
        {
            return UnitStats.Create(
                maxHp,
                patk,
                3,
                0,
                3,
                speed: 8,
                dexterity: 12,
                luck: 0,
                movement: movement,
                minAttackRange: 1,
                maxAttackRange: maxRange);
        }

        [Test]
        public void CalculateGlobalEnemyDangerZone_UnionsAllLivingEnemiesFullInventoryRanges_AndExcludesDeadEnemies()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();

            var swordClass = new UnitClassProfile("Sword", WeaponCategory.Sword, 2);
            var shortSword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var stormSword = new WeaponProfile("StormSword", WeaponCategory.Sword, DamageType.Physical, 4, 85, 0, 2, 2);

            var enemyA = new BattleUnit(
                new UnitId(1),
                Faction.Enemy,
                "敌兵A",
                1,
                swordClass,
                shortSword,
                MakeStats(movement: 1),
                new GridCoord(1, 4),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(shortSword),
                    InventoryItemEntry.FromWeapon(stormSword)
                });
            var enemyB = new BattleUnit(new UnitId(2), Faction.Enemy, "敌兵B", MakeStats(movement: 1, maxRange: 1), new GridCoord(7, 4));
            var deadEnemy = new BattleUnit(new UnitId(3), Faction.Enemy, "已阵亡", MakeStats(movement: 2, maxRange: 2), new GridCoord(4, 1));
            var player = new BattleUnit(new UnitId(4), Faction.Player, "我方", MakeStats(movement: 3, maxRange: 1), new GridCoord(4, 4));

            deadEnemy.ApplyDamage(999);

            units.AddUnit(enemyA, map);
            units.AddUnit(enemyB, map);
            units.AddUnit(deadEnemy, map);
            units.AddUnit(player, map);

            var context = new BattleContext(map, units, new SeededBattleRandom(1), new BattleTurnController(units));
            HashSet<GridCoord> dangerZone = AttackRangeQuery.CalculateGlobalEnemyDangerZone(context);

            // enemyA at (1,4) with mov=1 + 2-range StormSword reaches (4,4) (dist 1+2=3).
            Assert.That(dangerZone, Contains.Item(new GridCoord(4, 4)));
            // enemyB at (7,4) with mov=1 + 1-range reaches (5,4), NOT (4,4) -> (5,4) covered.
            Assert.That(dangerZone, Contains.Item(new GridCoord(5, 4)));
            // Dead enemy at (4,1) must NOT contribute (4,0).
            Assert.That(dangerZone.Contains(new GridCoord(4, 0)), Is.False);
            // Player unit at (4,4) must NOT add unrelated corner (4,7)/(4,8).
            Assert.That(dangerZone.Contains(new GridCoord(4, 8)), Is.False);
        }

        [Test]
        public void GridTileView_SetDangerZone_TogglesIndependentlyFromMovementAndAttackHighlights()
        {
            GridTileView prefab = AssetDatabase.LoadAssetAtPath<GridTileView>(
                "Assets/Prefabs/Battle/Tiles/Tile_Plain.prefab");
            Assert.That(prefab, Is.Not.Null);

            GridTileView tile = Object.Instantiate(prefab);
            tile.SetMovement(true);
            tile.SetDangerZone(true);

            Transform overlay = tile.transform.Find("DangerZoneOverlay");
            Assert.That(overlay, Is.Not.Null);
            MeshRenderer overlayRenderer = overlay.GetComponent<MeshRenderer>();
            Assert.That(overlayRenderer, Is.Not.Null);
            Assert.That(overlayRenderer.enabled, Is.True);
            Assert.That(tile.IsInDangerZone, Is.True);

            // Toggling movement or attack off must NOT clear danger zone overlay.
            tile.SetMovement(false);
            tile.SetAttack(false);
            Assert.That(overlayRenderer.enabled, Is.True);

            // Turning danger zone off hides the overlay cleanly.
            tile.SetDangerZone(false);
            Assert.That(tile.IsInDangerZone, Is.False);
            Assert.That(overlayRenderer.enabled, Is.False);

            Object.DestroyImmediate(tile.gameObject);
        }

        [Test]
        public void BattleObjectiveHudView_DangerZoneToggleButton_ReflectsActiveStateAndInvokesCallback()
        {
            var canvasGo = new GameObject("ObjectiveHudCanvas", typeof(RectTransform), typeof(Canvas));
            BattleObjectiveHudView hudView = canvasGo.AddComponent<BattleObjectiveHudView>();

            bool toggled = false;
            hudView.BindDangerZoneToggle(() => toggled = true, initialActive: false);

            Assert.That(hudView.DangerZoneToggleButton, Is.Not.Null);
            Assert.That(hudView.DangerZoneToggleText.text, Does.Contain("关"));

            hudView.DangerZoneToggleButton.onClick.Invoke();
            Assert.That(toggled, Is.True);

            hudView.SetDangerZoneActive(true);
            Assert.That(hudView.DangerZoneToggleText.text, Does.Contain("开"));

            Object.DestroyImmediate(canvasGo);
        }
    }
}
