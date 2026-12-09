using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Tests
{
    public class BattlePresentationTests
    {
        [Test]
        public void EnemyRangeTrackerSnapshotDoesNotRemoveTrackedUnit()
        {
            var tracker = new EnemyRangeSelectionTracker();
            var enemyId = new UnitId(7);

            tracker.Toggle(enemyId);
            tracker.CreateSnapshot();

            Assert.That(tracker.IsTracked(enemyId), Is.True);
        }

        [Test]
        public void EnemyRangeTrackerTogglingSameUnitRemovesTracking()
        {
            var tracker = new EnemyRangeSelectionTracker();
            var enemyId = new UnitId(7);

            tracker.Toggle(enemyId);
            tracker.Toggle(enemyId);

            Assert.That(tracker.IsTracked(enemyId), Is.False);
        }

        [Test]
        public void PlayerHealthBarIsVisiblyBlue()
        {
            Color color = BattleUnitHealthBarView.GetFactionColor(
                Faction.Player);

            Assert.That(color.b, Is.GreaterThan(color.r));
        }

        [Test]
        public void EnemyHealthBarIsVisiblyRed()
        {
            Color color = BattleUnitHealthBarView.GetFactionColor(
                Faction.Enemy);

            Assert.That(color.r, Is.GreaterThan(color.b));
        }

        [Test]
        public void TurnAndPhaseTextUseStableDisplayFormat()
        {
            Assert.That(
                BattleHudTextFormatter.FormatTurn(3),
                Is.EqualTo("TURN 3"));
            Assert.That(
                BattleHudTextFormatter.FormatPhase(
                    BattlePhase.PlayerPhase),
                Is.EqualTo("PLAYER PHASE"));
            Assert.That(
                BattleHudTextFormatter.FormatPhase(
                    BattlePhase.EnemyPhase),
                Is.EqualTo("ENEMY PHASE"));
        }

        [Test]
        public void BattleUnitPrefabSeparatesModelFromPrefabAuthoredWorldHud()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Battle/BattleUnit.prefab");

            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.transform.localScale, Is.EqualTo(Vector3.one));

            Transform modelRoot = prefab.transform.Find("ModelRoot");
            Transform worldHudRoot = prefab.transform.Find("WorldHudRoot");
            Assert.That(modelRoot, Is.Not.Null);
            Assert.That(worldHudRoot, Is.Not.Null);
            Assert.That(modelRoot.localScale, Is.Not.EqualTo(Vector3.one));

            Transform worldCanvas = worldHudRoot.Find("WorldCanvas");
            Assert.That(worldCanvas, Is.Not.Null);
            Canvas canvas = worldCanvas.GetComponent<Canvas>();
            Assert.That(canvas, Is.Not.Null);
            Assert.That(
                canvas.renderMode,
                Is.EqualTo(RenderMode.WorldSpace));
            Assert.That(
                worldCanvas.localScale.x,
                Is.GreaterThan(0f));
            Assert.That(
                ((RectTransform)worldCanvas).sizeDelta.x,
                Is.GreaterThan(0f));
            Assert.That(
                Mathf.DeltaAngle(
                    worldCanvas.localEulerAngles.z,
                    0f),
                Is.EqualTo(0f).Within(0.01f));

            Transform healthBar = worldCanvas.Find("HealthBar");
            Assert.That(healthBar, Is.Not.Null);
            Assert.That(
                healthBar.GetComponent<BattleUnitHealthBarView>(),
                Is.Not.Null);
            Assert.That(
                healthBar.GetComponent<CanvasRenderer>(),
                Is.Not.Null);
            Assert.That(
                worldHudRoot.GetComponent<BattleUnitWorldHudView>(),
                Is.Not.Null);
            Assert.That(
                worldHudRoot.GetComponent<WorldBillboard>(),
                Is.Not.Null);

            Transform shieldFill = healthBar.Find("ShieldFill");
            Transform previewFill = healthBar.Find("Fill/PreviewFill");
            Assert.That(shieldFill, Is.Not.Null);
            Assert.That(previewFill, Is.Not.Null);
        }

        [Test]
        public void BattleCardUiPrefabs_LoadWithWiredComponents()
        {
            GameObject cardItemPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleCardItem.prefab");
            Assert.That(cardItemPrefab, Is.Not.Null);
            Assert.That(
                cardItemPrefab.GetComponent<BattleCardItemView>(),
                Is.Not.Null);

            GameObject hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleCardHudCanvas.prefab");
            Assert.That(hudPrefab, Is.Not.Null);

            BattleCardHudView hudView = hudPrefab.GetComponent<BattleCardHudView>();
            Assert.That(hudView, Is.Not.Null);
            Assert.That(
                hudPrefab.GetComponentInChildren<BattleCardAimArrowView>(true),
                Is.Not.Null);

            var serializedHud = new SerializedObject(hudView);
            Assert.That(
                serializedHud.FindProperty("cardItemPrefab").objectReferenceValue,
                Is.Not.Null);

            BattleCardItemView cardItemView = cardItemPrefab.GetComponent<BattleCardItemView>();
            var serializedCardView = new SerializedObject(cardItemView);
            Assert.That(
                serializedCardView.FindProperty("tacticFrameSprite").objectReferenceValue,
                Is.Not.Null);
            Assert.That(
                serializedCardView.FindProperty("unitSkillFrameSprite").objectReferenceValue,
                Is.Not.Null);

            Object cardAsset = AssetDatabase.LoadMainAssetAtPath(
                "Assets/Datas/BattleCards/Card_EmpowermentArray.asset");
            Assert.That(cardAsset, Is.Not.Null);
            var serializedCard = new SerializedObject(cardAsset);
            Assert.That(
                serializedCard.FindProperty("icon").objectReferenceValue,
                Is.Not.Null);

            Assert.That(
                AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Arts/UI/Cards/sprite_energy_orb.png"),
                Is.Not.Null);
        }

        [Test]
        public void BattleUnitHudOverlayAndStsShieldBadge_WorkAsDesigned()
        {
            GameObject overlayPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleUnitHudOverlayCanvas.prefab");
            Assert.That(overlayPrefab, Is.Not.Null);
            Assert.That(
                overlayPrefab.GetComponent<BattleUnitHudOverlayController>(),
                Is.Not.Null);

            GameObject barPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleUnitHealthBar.prefab");
            Assert.That(barPrefab, Is.Not.Null);

            Assert.That(
                AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Arts/UI/Cards/sprite_unit_shield_badge.png"),
                Is.Not.Null);

            GameObject barGo = Object.Instantiate(barPrefab);
            BattleUnitHealthBarView barView = barGo.GetComponent<BattleUnitHealthBarView>();
            Assert.That(barView, Is.Not.Null);

            Transform shieldBadge = barGo.transform.Find("ShieldBadge");
            Transform previewFill = barGo.transform.Find("Fill/PreviewFill");
            Assert.That(shieldBadge, Is.Not.Null);
            Assert.That(previewFill, Is.Not.Null);

            TMP_Text shieldText = shieldBadge.GetComponentInChildren<TMP_Text>(true);
            Image previewImage = previewFill.GetComponent<Image>();
            Assert.That(shieldText, Is.Not.Null);
            Assert.That(previewImage, Is.Not.Null);

            barView.Init(Faction.Player);

            barView.SetHealth(20, 20, 0);
            Assert.That(shieldBadge.gameObject.activeSelf, Is.False);

            barView.SetHealth(20, 20, 5);
            Assert.That(shieldBadge.gameObject.activeSelf, Is.True);
            Assert.That(shieldText.text, Is.EqualTo("5"));

            barView.ShowShieldPreview(20, 20, 5, 5);
            Assert.That(shieldBadge.gameObject.activeSelf, Is.True);
            Assert.That(shieldText.text, Is.EqualTo("10"));

            // 3 damage <= 5 shield -> remaining shield 2, HP bar does not flash.
            barView.ShowDamagePreview(20, 20, 5, 3);
            Assert.That(shieldBadge.gameObject.activeSelf, Is.True);
            Assert.That(shieldText.text, Is.EqualTo("2"));
            Assert.That(previewImage.enabled, Is.False);

            // 8 damage > 5 shield -> shield breaks (0) AND HP overflow flashes.
            barView.ShowDamagePreview(20, 20, 5, 8);
            Assert.That(shieldBadge.gameObject.activeSelf, Is.True);
            Assert.That(shieldText.text, Is.EqualTo("0"));
            Assert.That(previewImage.enabled, Is.True);

            barView.ClearPreview();
            Assert.That(shieldText.text, Is.EqualTo("5"));
            Assert.That(previewImage.enabled, Is.False);

            Object.DestroyImmediate(barGo);
        }

        [Test]
        public void ChineseFontAndOcclusionAssets_ExistInProject()
        {
            Assert.That(
                System.IO.File.Exists("Assets/Fonts/NotoSerifCJKsc-SemiBold.otf"),
                Is.True);
            Assert.That(
                AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/BattleTerrainDitherFade.shader"),
                Is.Not.Null);
            Assert.That(
                AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/BattleOverlayCursor.shader"),
                Is.Not.Null);
        }
    }
}
