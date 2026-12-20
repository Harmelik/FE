using System.Collections.Generic;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleFortuneWeaveUxTests
    {
        [Test]
        public void SingleWeaponAttackRange_ComputesExactManhattanRing()
        {
            var map = new BattleMap(10, 10);
            var sword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var javelin = new WeaponProfile("投枪", WeaponCategory.Lance, DamageType.Physical, 6, 80, 0, 1, 2);
            var longbow = new WeaponProfile("长弓", WeaponCategory.Bow, DamageType.Physical, 7, 85, 0, 2, 3);

            HashSet<GridCoord> r1 = AttackRangeQuery.TryCalculateAttackRangesForWeapon(map, new GridCoord(5, 5), sword);
            Assert.AreEqual(4, r1.Count);
            Assert.IsTrue(r1.Contains(new GridCoord(5, 6)));
            Assert.IsFalse(r1.Contains(new GridCoord(5, 5)));

            HashSet<GridCoord> r12 = AttackRangeQuery.TryCalculateAttackRangesForWeapon(map, new GridCoord(5, 5), javelin);
            Assert.AreEqual(12, r12.Count);
            Assert.IsTrue(r12.Contains(new GridCoord(7, 5)));
            Assert.IsFalse(r12.Contains(new GridCoord(8, 5)));

            HashSet<GridCoord> r23 = AttackRangeQuery.TryCalculateAttackRangesForWeapon(map, new GridCoord(5, 5), longbow);
            Assert.IsFalse(r23.Contains(new GridCoord(5, 6))); // dist 1 excluded
            Assert.IsTrue(r23.Contains(new GridCoord(5, 7)));  // dist 2 included
            Assert.IsTrue(r23.Contains(new GridCoord(5, 8)));  // dist 3 included
            Assert.IsFalse(r23.Contains(new GridCoord(5, 9))); // dist 4 excluded
        }

        [Test]
        public void GridTileView_SupportsFramedMaterialAndRedOverBlueLayering()
        {
            var tileGo = new GameObject("TestTile");
            var hlGo = new GameObject("Highlight");
            hlGo.transform.SetParent(tileGo.transform, false);
            var mf = hlGo.AddComponent<MeshFilter>();
            mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var mr = hlGo.AddComponent<MeshRenderer>();

            try
            {
                GridTileView tile = tileGo.AddComponent<GridTileView>();
                var field = typeof(GridTileView).GetField("highlightRenderer",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                field.SetValue(tile, mr);

                // Interior movement tile (borderMask = 0): flat fill only, no perimeter border
                tile.SetMovement(true, 0);
                Assert.IsTrue(tile.IsInMovement);
                Assert.AreEqual(0, tile.ActiveMovementBorderMask);
                Assert.IsTrue(mr.enabled);
                Assert.IsNotNull(mr.sharedMaterial);
                Assert.AreEqual("FE_FlatFillTileMat", mr.sharedMaterial.name);
                Transform borderOverlay = tileGo.transform.Find("PerimeterBorderOverlay");
                Assert.IsTrue(borderOverlay == null || !borderOverlay.GetComponent<MeshRenderer>().enabled);

                // Outer perimeter tile (North + East edges = mask 3): enables PerimeterBorderOverlay
                tile.SetMovement(true, 3);
                Assert.AreEqual(3, tile.ActiveMovementBorderMask);
                borderOverlay = tileGo.transform.Find("PerimeterBorderOverlay");
                Assert.IsNotNull(borderOverlay);
                MeshRenderer borderMr = borderOverlay.GetComponent<MeshRenderer>();
                Assert.IsTrue(borderMr.enabled);
                Assert.AreEqual("FE_PerimeterBorderMat_3", borderMr.sharedMaterial.name);

                // Red preview attack renders cleanly over blue movement tile
                tile.SetPreviewAttack(true);
                Assert.IsTrue(tile.IsInPreviewAttack);
                Transform overlay = tileGo.transform.Find("PreviewAttackOverlay");
                Assert.IsNotNull(overlay);
                Assert.IsTrue(overlay.GetComponent<MeshRenderer>().enabled);
                Assert.AreEqual("FE_FramedHighlightMat", overlay.GetComponent<MeshRenderer>().sharedMaterial.name);

                tile.SetPreviewAttack(false);
                Assert.IsFalse(tile.IsInPreviewAttack);
                Assert.IsFalse(overlay.GetComponent<MeshRenderer>().enabled);
                Assert.IsTrue(mr.enabled); // Blue movement remains visible underneath!
            }
            finally
            {
                Object.DestroyImmediate(tileGo);
            }
        }

        [Test]
        public void WeaponSelectView_ListsReachableAndDisabledWeapons_AndLiveUpdatesHoverDetails()
        {
            var panelGo = new GameObject("WeaponSelectTest", typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                var view = panelGo.AddComponent<BattleAttackWeaponSelectView>();
                var swordClass = new UnitClassProfile("剑圣", WeaponCategory.Sword, 5);
                var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 95, 5, 1, 1);
                var lightBrand = new WeaponProfile("光之剑", WeaponCategory.Sword, DamageType.Magical, 6, 90, 0, 1, 2);
                var distantBlade = new WeaponProfile("长剑", WeaponCategory.Sword, DamageType.Physical, 8, 85, 0, 2, 2);

                var unit = new BattleUnit(
                    new UnitId(1),
                    Faction.Player,
                    "剑士",
                    1,
                    swordClass,
                    ironSword,
                    UnitStats.Create(25, 10, 5, 8, 5, 12, 10, 5),
                    new GridCoord(2, 2),
                    initialInventory: new[]
                    {
                        InventoryItemEntry.FromWeapon(ironSword),
                        InventoryItemEntry.FromWeapon(lightBrand),
                        InventoryItemEntry.FromWeapon(distantBlade)
                    });

                int hoveredSlot = -1;
                int selectedSlot = -1;
                // Suppose enemy is at distance 1 -> slots 0 (ironSword) and 1 (lightBrand) reachable; slot 2 (range 2-2) out of range!
                view.Show(
                    unit,
                    TerrainCatalog.Get(TerrainType.Plain),
                    new[] { 0, 1 },
                    slot => selectedSlot = slot,
                    slot => hoveredSlot = slot,
                    () => { });

                Assert.IsTrue(view.IsVisible);
                Assert.AreEqual(3, view.WeaponRowCount);
                Assert.AreEqual(0, hoveredSlot);
                Assert.AreEqual("铁剑", view.DetailWeaponNameText);
                Assert.IsTrue(view.IsRowInteractable(0));
                Assert.IsTrue(view.IsRowInteractable(1));
                Assert.IsFalse(view.IsRowInteractable(2));

                view.SimulateHoverRow(1);
                Assert.AreEqual(1, hoveredSlot);
                Assert.AreEqual("光之剑", view.DetailWeaponNameText);
                Assert.AreEqual("射程 1-2", view.DetailRangeText);

                // Clicking disabled row 2 does nothing; clicking row 1 selects slot 1
                view.SimulateClickRow(2);
                Assert.AreEqual(-1, selectedSlot);
                view.SimulateClickRow(1);
                Assert.AreEqual(1, selectedSlot);

                view.Hide();
                Assert.IsFalse(view.IsVisible);
            }
            finally
            {
                Object.DestroyImmediate(panelGo);
            }
        }

        [Test]
        public void IdleThreatFilter_TrackedEnemiesOnlyReturnsSelectedThreatSources()
        {
            var tracker = new EnemyRangeSelectionTracker();
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var context = new BattleContext(map, units, new SeededBattleRandom(1), turns);

            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 3);
            var sword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var enemy1 = new BattleUnit(new UnitId(1), Faction.Enemy, "敌A", 1, swordClass, sword, UnitStats.Create(20, 8, 3, 0, 3, 8, 8, 5, movement: 3), new GridCoord(1, 2));
            var enemy2 = new BattleUnit(new UnitId(2), Faction.Enemy, "敌B", 1, swordClass, sword, UnitStats.Create(20, 8, 3, 0, 3, 8, 8, 5, movement: 3), new GridCoord(5, 2));
            units.AddUnit(enemy1, map);
            units.AddUnit(enemy2, map);

            // Tile (3,2) is reachable by BOTH enemy1 and enemy2
            IReadOnlyList<EnemyThreatSource> allSources = EnemyThreatQuery.GetThreatSources(context, new GridCoord(3, 2));
            Assert.AreEqual(2, allSources.Count);

            // Track only enemy2
            tracker.Toggle(enemy2.Id);
            Assert.AreEqual(1, tracker.Count);
            Assert.IsTrue(tracker.IsTracked(enemy2.Id));
            Assert.IsFalse(tracker.IsTracked(enemy1.Id));
        }
    }
}
