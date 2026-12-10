using FE.Battle;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FE.Tests
{
    public class BattleCameraSystemTests
    {
        [Test]
        public void RemapDirectionForYaw_MapsScreenDirectionsAcrossAllFourQuadrants()
        {
            // Quadrant 0 (~0 deg)
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Up, 0f), Is.EqualTo(GridDirection.Up));
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Right, 15f), Is.EqualTo(GridDirection.Right));

            // Quadrant 1 (~90 deg clockwise look)
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Up, 90f), Is.EqualTo(GridDirection.Right));
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Right, 90f), Is.EqualTo(GridDirection.Down));
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Down, 90f), Is.EqualTo(GridDirection.Left));
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Left, 90f), Is.EqualTo(GridDirection.Up));

            // Quadrant 2 (~180 deg)
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Up, 180f), Is.EqualTo(GridDirection.Down));
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Left, 180f), Is.EqualTo(GridDirection.Right));

            // Quadrant 3 (~270 / -90 deg)
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Up, -90f), Is.EqualTo(GridDirection.Left));
            Assert.That(BattleCameraMapQuery.RemapDirectionForYaw(GridDirection.Right, 270f), Is.EqualTo(GridDirection.Up));
        }

        [Test]
        public void CalculateZoomLinkedPitch_InterpolatesSteeperWhenZoomedOut()
        {
            float nearPitch = BattleCameraMapQuery.CalculateZoomLinkedPitch(
                distance: 7.5f,
                minDistance: 7.5f,
                maxDistance: 24f,
                minPitch: 36f,
                maxPitch: 68f);
            float farPitch = BattleCameraMapQuery.CalculateZoomLinkedPitch(
                distance: 24f,
                minDistance: 7.5f,
                maxDistance: 24f,
                minPitch: 36f,
                maxPitch: 68f);

            Assert.That(nearPitch, Is.EqualTo(36f).Within(0.01f));
            Assert.That(farPitch, Is.EqualTo(68f).Within(0.01f));
            Assert.That(farPitch, Is.GreaterThan(nearPitch));

            // Manual offset clamps within safety bounds
            float clampedMax = BattleCameraMapQuery.CalculateZoomLinkedPitch(
                distance: 24f,
                minDistance: 7.5f,
                maxDistance: 24f,
                minPitch: 36f,
                maxPitch: 68f,
                manualPitchOffset: 25f);
            Assert.That(clampedMax, Is.EqualTo(78f).Within(0.01f));
        }

        [Test]
        public void CalculateEdgePanVector_IgnoresOutsideViewportAndBottomCardBand_AndRampsSmoothly()
        {
            const float w = 1920f;
            const float h = 1080f;
            const float margin = 30f;

            // Outside viewport must return zero (prevents editor runaway drift)
            Assert.That(
                BattleCameraMapQuery.CalculateEdgePanVector(new Vector2(-5f, 540f), w, h, margin),
                Is.EqualTo(Vector2.zero));
            Assert.That(
                BattleCameraMapQuery.CalculateEdgePanVector(new Vector2(1925f, 540f), w, h, margin),
                Is.EqualTo(Vector2.zero));

            // Bottom center card hand zone must be excluded
            Assert.That(
                BattleCameraMapQuery.CalculateEdgePanVector(new Vector2(960f, 5f), w, h, margin, excludeBottomCardBand: true),
                Is.EqualTo(Vector2.zero));

            // Top edge pans +Y smoothly
            Vector2 topEdge = BattleCameraMapQuery.CalculateEdgePanVector(new Vector2(960f, h - 10f), w, h, margin);
            Assert.That(topEdge.y, Is.GreaterThan(0.3f));
            Assert.That(Mathf.Abs(topEdge.x), Is.LessThan(0.01f));

            // Left edge pans -X
            Vector2 leftEdge = BattleCameraMapQuery.CalculateEdgePanVector(new Vector2(3f, 540f), w, h, margin);
            Assert.That(leftEdge.x, Is.LessThan(-0.7f));
        }

        [Test]
        public void BattleCameraController_StepRotateOverviewAndReset_UpdatePoseCleanly()
        {
            GameObject root = CreateCameraHarness(
                out BattleCameraController camCtrl,
                out Camera cam,
                out _,
                out _);

            Assert.That(camCtrl.CurrentYaw, Is.EqualTo(0f).Within(0.01f));
            Assert.That(camCtrl.CurrentPitch, Is.EqualTo(48f).Within(0.01f));

            // 90-degree Q/E step rotation
            camCtrl.StepRotateYaw(90f);
            Assert.That(camCtrl.DesiredYaw, Is.EqualTo(90f).Within(0.01f));
            for (int i = 0; i < 40; i++) camCtrl.SimulateStepForTest(0.05f);
            Assert.That(camCtrl.CurrentYaw, Is.EqualTo(90f).Within(0.5f));
            Assert.That(cam.transform.rotation.eulerAngles.y, Is.EqualTo(90f).Within(0.5f));

            // Overview toggles to far distance and steep pitch, then restores on second toggle
            float savedDist = camCtrl.DesiredDistance;
            camCtrl.ToggleOverview();
            Assert.That(camCtrl.IsOverviewActive, Is.True);
            Assert.That(camCtrl.DesiredDistance, Is.GreaterThan(savedDist));
            for (int i = 0; i < 40; i++) camCtrl.SimulateStepForTest(0.05f);
            Assert.That(camCtrl.CurrentPitch, Is.GreaterThan(68f));

            camCtrl.ToggleOverview();
            Assert.That(camCtrl.IsOverviewActive, Is.False);
            Assert.That(camCtrl.DesiredDistance, Is.EqualTo(savedDist).Within(0.01f));

            // Reset returns yaw and pitch to initial default values
            camCtrl.ResetView();
            for (int i = 0; i < 40; i++) camCtrl.SimulateStepForTest(0.05f);
            Assert.That(camCtrl.CurrentYaw, Is.EqualTo(0f).Within(0.5f));
            Assert.That(camCtrl.CurrentPitch, Is.EqualTo(48f).Within(0.5f));

            Object.DestroyImmediate(root);
        }

        [Test]
        public void BattleCameraController_FollowTargetAndFocusBetween_WorkWhenManualInputDisabled()
        {
            GameObject root = CreateCameraHarness(
                out BattleCameraController camCtrl,
                out _,
                out _,
                out _);

            var actorGo = new GameObject("ActingEnemy");
            actorGo.transform.SetParent(root.transform, false);
            actorGo.transform.position = new Vector3(6.5f, 0.5f, 5.5f);

            // Simulate EnemyPhase where manual player input is disabled
            camCtrl.SetInputEnabled(false);
            camCtrl.FollowTarget(actorGo.transform);

            for (int i = 0; i < 50; i++) camCtrl.SimulateStepForTest(0.05f);
            Assert.That(camCtrl.CurrentFocus.x, Is.EqualTo(6.5f).Within(0.15f));
            Assert.That(camCtrl.CurrentFocus.z, Is.EqualTo(5.5f).Within(0.15f));

            // FocusBetween frames midpoint between attacker and target
            camCtrl.FocusBetween(new Vector3(2.5f, 0f, 2.5f), new Vector3(4.5f, 0f, 4.5f));
            for (int i = 0; i < 50; i++) camCtrl.SimulateStepForTest(0.05f);
            Assert.That(camCtrl.CurrentFocus.x, Is.EqualTo(3.5f).Within(0.15f));
            Assert.That(camCtrl.CurrentFocus.z, Is.EqualTo(3.5f).Within(0.15f));

            Object.DestroyImmediate(root);
        }

        [Test]
        public void HealthBarOverlay_ScalesDownWhenZoomedOut_AndUnitAnchorHasZeroHorizontalBias()
        {
            float normalScale = BattleUnitHudOverlayController.CalculateScaleForDistance(12.5f, 12.5f, 0.42f, 1.05f);
            float zoomedOutScale = BattleUnitHudOverlayController.CalculateScaleForDistance(25f, 12.5f, 0.42f, 1.05f);
            float clampedFarScale = BattleUnitHudOverlayController.CalculateScaleForDistance(60f, 12.5f, 0.42f, 1.05f);

            Assert.That(normalScale, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(zoomedOutScale, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(clampedFarScale, Is.EqualTo(0.42f).Within(0.001f));

            var go = new GameObject("UnitAnchorTest");
            go.transform.position = new Vector3(4.5f, 0.58f, 7.5f);
            BattleUnitView unitView = go.AddComponent<BattleUnitView>();
            Vector3 anchor = unitView.HealthBarAnchorWorldPosition;

            // Zero world X/Z bias ensures 90/180/270-degree camera rotation never shifts the bar sideways.
            Assert.That(anchor.x, Is.EqualTo(go.transform.position.x).Within(0.0001f));
            Assert.That(anchor.z, Is.EqualTo(go.transform.position.z).Within(0.0001f));
            Assert.That(anchor.y, Is.LessThan(go.transform.position.y));

            Object.DestroyImmediate(go);
        }

        private static GameObject CreateCameraHarness(
            out BattleCameraController camCtrl,
            out Camera cam,
            out GridCursorController cursor,
            out BattleInputRouter router)
        {
            var root = new GameObject("CameraHarness");

            var camGo = new GameObject("TestCam", typeof(Camera));
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.rotation = Quaternion.Euler(48f, 0f, 0f);
            cam = camGo.GetComponent<Camera>();
            cam.orthographic = false;
            cam.fieldOfView = 28f;

            var routerGo = new GameObject("InputRouter", typeof(BattleInputRouter));
            routerGo.transform.SetParent(root.transform, false);
            router = routerGo.GetComponent<BattleInputRouter>();

            var mapGo = new GameObject("GridMapView", typeof(GridMapView));
            mapGo.transform.SetParent(root.transform, false);
            GridMapView mapView = mapGo.GetComponent<GridMapView>();
            TerrainTileCatalog catalog = AssetDatabase.LoadAssetAtPath<TerrainTileCatalog>(
                "Assets/Datas/Terrain/TerrainTileCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            var so = new SerializedObject(mapView);
            so.FindProperty("terrainTileCatalog").objectReferenceValue = catalog;
            so.ApplyModifiedPropertiesWithoutUndo();

            var map = new BattleMap(8, 8);
            var gg = new GridGeometry(Vector3.zero, 1f);
            mapView.CreateTiles(map, gg);

            var cursorGo = new GameObject("Cursor", typeof(GridCursorController));
            cursorGo.transform.SetParent(root.transform, false);
            cursor = cursorGo.GetComponent<GridCursorController>();
            cursor.Init(map, mapView, router);

            var units = new BattleUnitController();
            var player = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                UnitStats.Create(25, 10, 4, 0, 3, speed: 12, dexterity: 10, luck: 8, movement: 4, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(1, 1));
            Assert.That(units.AddUnit(player, map), Is.Not.Null);
            var context = new BattleContext(map, units, new SeededBattleRandom(1), new BattleTurnController(units));

            camCtrl = camGo.AddComponent<BattleCameraController>();
            camCtrl.Init(cam, gg, context, mapView, cursor, router);
            BattleCameraController capturedCamCtrl = camCtrl;
            cursor.BindCameraYawProvider(() => capturedCamCtrl.CurrentYaw);

            return root;
        }
    }
}
