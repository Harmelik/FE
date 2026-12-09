using System.Collections.Generic;
using System.Linq;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Tests
{
    public class BattleCardInteractionTests
    {
        [Test]
        public void CanPlayCard_RespectsEnergyAndSchemeAMovementReachability()
        {
            CardProfile arcaneBolt = DefaultBattleCardCatalog.CreateArcaneBoltCard();
            CardProfile empower = DefaultBattleCardCatalog.CreateEmpowermentArrayCard();
            var deck = new List<CardProfile> { arcaneBolt, empower, empower, empower };

            BattleContext context = CreateContext(
                deck,
                heroPos: new GridCoord(0, 0),
                enemyPos: new GridCoord(5, 0),
                mapWidth: 10,
                mapHeight: 6,
                out _,
                out _);

            var processor = new BattleCommandProcessor(context);
            var controller = new BattleCardInteractionController();
            controller.Init(
                context,
                processor,
                hudView: null,
                mapView: null,
                pointerController: null,
                unitsController: null,
                combatController: null,
                selection: null,
                turns: null,
                router: null,
                cardIconLookup: null);

            CardInstance boltCard = context.Cards.Hand.First(c => c.Profile.CardId == "arcane_bolt");
            CardInstance empowerCard = context.Cards.Hand.First(c => c.Profile.CardId == "empowerment_array");

            // Hero at (0,0) with move 3 reaches (3,0), within range 2 of (5,0) -> playable at 2 energy.
            Assert.That(controller.CanPlayCard(boltCard), Is.True);
            Assert.That(controller.CanPlayCard(empowerCard), Is.True);

            // Spending 1 energy drops energy to 1 -> 2-cost ArcaneBolt becomes unplayable.
            Assert.That(
                processor.Execute(
                    new PlayCardCommand(
                        empowerCard.InstanceId,
                        CardPlayTarget.ForTile(new GridCoord(0, 1)))).IsSuccess,
                Is.True);
            Assert.That(controller.CanPlayCard(boltCard), Is.False);

            controller.Dispose();
        }

        [Test]
        public void CanPlayCard_ReturnsFalseWhenEnemyIsOutsideMovePlusSkillRange()
        {
            CardProfile arcaneBolt = DefaultBattleCardCatalog.CreateArcaneBoltCard();
            var deck = new List<CardProfile> { arcaneBolt, arcaneBolt, arcaneBolt, arcaneBolt };

            BattleContext context = CreateContext(
                deck,
                heroPos: new GridCoord(0, 0),
                enemyPos: new GridCoord(9, 5),
                mapWidth: 10,
                mapHeight: 6,
                out _,
                out _);

            var processor = new BattleCommandProcessor(context);
            var controller = new BattleCardInteractionController();
            controller.Init(
                context,
                processor,
                null, null, null, null, null, null, null, null, null);

            Assert.That(controller.CanPlayCard(context.Cards.Hand[0]), Is.False);
            controller.Dispose();
        }

        [Test]
        public void TryStageUnitSkill_EvaluatesDestinations_AndAutoClearsWhenUnitActsOrRewinds()
        {
            CardProfile arcaneBolt = DefaultBattleCardCatalog.CreateArcaneBoltCard();
            var deck = new List<CardProfile> { arcaneBolt, arcaneBolt, arcaneBolt, arcaneBolt };

            // Enemy at (6,0): stationary Hero at (0,0) distance=6 (too far for range 1-3);
            // after moving 3 right to (3,0), distance=3 -> in range!
            BattleContext context = CreateContext(
                deck,
                heroPos: new GridCoord(0, 0),
                enemyPos: new GridCoord(6, 0),
                mapWidth: 8,
                mapHeight: 5,
                out BattleUnit hero,
                out BattleUnit enemy);

            var processor = new BattleCommandProcessor(context);
            var controller = new BattleCardInteractionController();
            controller.Init(
                context,
                processor,
                null, null, null, null, null, null, null, null, null);

            CardInstance boltCard = context.Cards.Hand[0];
            Assert.That(controller.TryStageUnitSkill(boltCard, hero), Is.True);
            Assert.That(controller.StagedCard, Is.SameAs(boltCard));
            Assert.That(controller.StagedCasterUnitId, Is.EqualTo(hero.Id));

            List<GridCoord> castDestinations = controller.GetStagedCastableDestinations(hero);
            Assert.That(castDestinations, Has.Member(new GridCoord(3, 0)));
            Assert.That(castDestinations, Has.No.Member(new GridCoord(0, 0)));

            // At out-of-range destination (0,0), skill slot still exists but with 0 valid targets.
            Assert.That(
                controller.TryGetStagedSkillForUnit(
                    hero,
                    new GridCoord(0, 0),
                    out CardInstance outOfRangeCard,
                    out List<BattleUnit> outOfRangeTargets),
                Is.True);
            Assert.That(outOfRangeCard, Is.SameAs(boltCard));
            Assert.That(outOfRangeTargets.Count, Is.EqualTo(0));

            // At castable destination (3,0), enemy is in targets.
            Assert.That(
                controller.TryGetStagedSkillForUnit(
                    hero,
                    new GridCoord(3, 0),
                    out _,
                    out List<BattleUnit> validTargets),
                Is.True);
            Assert.That(validTargets, Is.EqualTo(new[] { enemy }));

            // Acting with the unit invalidates & returns the staged card cleanly.
            Assert.That(
                processor.Execute(new MoveAndWaitCommand(hero.Id, hero.CurGrid)).IsSuccess,
                Is.True);
            Assert.That(controller.StagedCard, Is.Null);
            Assert.That(controller.StagedCasterUnitId, Is.Null);

            // Rewind restores unacted hero & fresh card instance; verify RefreshAfterRewind clears staged state.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            BattleUnit rewoundHero = context.Units.GetUnitById(hero.Id);
            CardInstance rewoundBolt = context.Cards.Hand[0];
            Assert.That(controller.TryStageUnitSkill(rewoundBolt, rewoundHero), Is.True);
            controller.RefreshAfterRewind();
            Assert.That(controller.StagedCard, Is.Null);

            controller.Dispose();
        }

        [Test]
        public void BattleProtoScene_WiresCardHudPrefabReference()
        {
            string sceneText = System.IO.File.ReadAllText("Assets/Scenes/BattleProto.unity");
            Assert.That(
                sceneText,
                Does.Contain("cardHudPrefab: {fileID: 1005, guid: 8e51b2c3f6074d45e90f2a3b4c5d6e75, type: 3}"));
            Assert.That(
                sceneText,
                Does.Contain("unitHudOverlayPrefab: {fileID: 1004, guid: 8e51b2c3f6074d45e90f2a3b4c5d6e82, type: 3}"));
            Assert.That(
                AssetDatabase.GUIDToAssetPath("8e51b2c3f6074d45e90f2a3b4c5d6e75"),
                Is.EqualTo("Assets/Prefabs/UI/BattleCardHudCanvas.prefab"));
            Assert.That(
                AssetDatabase.GUIDToAssetPath("8e51b2c3f6074d45e90f2a3b4c5d6e82"),
                Is.EqualTo("Assets/Prefabs/UI/BattleUnitHudOverlayCanvas.prefab"));
        }

        [Test]
        public void BattleActionMenuView_ShowsDynamicStagedCardButton_AndInvokesCallback()
        {
            var root = new GameObject("ActionMenuTest", typeof(RectTransform), typeof(CanvasGroup));
            root.SetActive(false);

            Button attackBtn = CreateMenuButton(root.transform, "AttackButton", "Attack");
            Button waitBtn = CreateMenuButton(root.transform, "WaitButton", "Wait");
            Button cancelBtn = CreateMenuButton(root.transform, "CancelButton", "Cancel");

            BattleActionMenuView menu = root.AddComponent<BattleActionMenuView>();
            var serializedMenu = new SerializedObject(menu);
            serializedMenu.FindProperty("attackButton").objectReferenceValue = attackBtn;
            serializedMenu.FindProperty("waitButton").objectReferenceValue = waitBtn;
            serializedMenu.FindProperty("cancelButton").objectReferenceValue = cancelBtn;
            serializedMenu.ApplyModifiedPropertiesWithoutUndo();

            root.SetActive(true);

            var unit = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "Hero",
                CreateStats(),
                new GridCoord(0, 0));

            bool skillCalled = false;
            menu.Show(
                unit,
                canAttack: false,
                attackCallback: null,
                waitCallback: null,
                cancelCallback: null,
                skillLabel: "奥术飞弹",
                canUseSkill: true,
                skillCallback: () => skillCalled = true);

            Transform skillTransform = root.transform.Find("StagedCardSkillButton");
            Assert.That(skillTransform, Is.Not.Null);
            Assert.That(skillTransform.gameObject.activeSelf, Is.True);

            Button skillButton = skillTransform.GetComponent<Button>();
            Assert.That(skillButton.interactable, Is.True);
            Assert.That(
                skillTransform.GetComponentInChildren<TMP_Text>(true).text,
                Is.EqualTo("奥术飞弹"));

            skillButton.onClick.Invoke();
            Assert.That(skillCalled, Is.True);

            // Standard Show without staged card hides the dynamic skill button.
            menu.Show(unit, canAttack: true, () => { }, () => { }, () => { });
            Assert.That(skillTransform.gameObject.activeSelf, Is.False);

            Object.DestroyImmediate(root);
        }

        [Test]
        public void BattleCardHudView_MovesStagedCardOutOfHandFan_AndRaisesStagedClick()
        {
            GameObject hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleCardHudCanvas.prefab");
            Assert.That(hudPrefab, Is.Not.Null);

            GameObject hudInstance = Object.Instantiate(hudPrefab);
            BattleCardHudView hudView = hudInstance.GetComponent<BattleCardHudView>();
            Assert.That(hudView, Is.Not.Null);

            CardProfile arcaneBolt = DefaultBattleCardCatalog.CreateArcaneBoltCard();
            CardProfile empower = DefaultBattleCardCatalog.CreateEmpowermentArrayCard();
            BattleContext context = CreateContext(
                new List<CardProfile> { arcaneBolt, empower, empower, empower },
                new GridCoord(0, 0),
                new GridCoord(2, 0),
                6,
                5,
                out _,
                out _);

            CardInstance stagedCard = context.Cards.Hand.First(c => c.Profile.CardId == "arcane_bolt");
            CardInstanceId? clickedId = null;
            hudView.StagedCardClicked += id => clickedId = id;

            hudView.Refresh(
                context,
                canInteract: true,
                isCardPlayable: _ => true,
                iconLookup: null,
                selectedCardId: null,
                stagedCardId: stagedCard.InstanceId);

            // Staged card must not appear in hand fan, while StagedSlotRoot activates with preview card.
            Assert.That(hudView.TryGetCardView(stagedCard.InstanceId, out _), Is.False);

            var serializedHud = new SerializedObject(hudView);
            var stagedRoot = serializedHud.FindProperty("stagedSlotRoot").objectReferenceValue as GameObject;
            Assert.That(stagedRoot, Is.Not.Null);
            Assert.That(stagedRoot.activeSelf, Is.True);

            BattleCardItemView stagedPreview = stagedRoot.GetComponentInChildren<BattleCardItemView>(true);
            Assert.That(stagedPreview, Is.Not.Null);
            Assert.That(stagedPreview.BoundCard, Is.SameAs(stagedCard));

            stagedPreview.OnPointerClick(new UnityEngine.EventSystems.PointerEventData(null)
            {
                button = UnityEngine.EventSystems.PointerEventData.InputButton.Left,
                dragging = false
            });
            Assert.That(clickedId, Is.EqualTo(stagedCard.InstanceId));

            // SetDeckHudVisible(false) hides hand fan, orb & counters during combat forecast, then restores.
            var handRect = serializedHud.FindProperty("handContainer").objectReferenceValue as RectTransform;
            var orbRect = serializedHud.FindProperty("energyOrbRoot").objectReferenceValue as RectTransform;
            Assert.That(handRect, Is.Not.Null);
            Assert.That(orbRect, Is.Not.Null);

            hudView.SetDeckHudVisible(false);
            Assert.That(handRect.gameObject.activeSelf, Is.False);
            Assert.That(orbRect.gameObject.activeSelf, Is.False);
            Assert.That(stagedRoot.activeSelf, Is.False);

            hudView.SetDeckHudVisible(true);
            Assert.That(handRect.gameObject.activeSelf, Is.True);
            Assert.That(orbRect.gameObject.activeSelf, Is.True);
            Assert.That(stagedRoot.activeSelf, Is.True);

            Object.DestroyImmediate(hudInstance);
        }

        [Test]
        public void BattleHistoryView_FiltersEnemyPhaseTransitions_AndRewindKeepsPlayerPhaseValid()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                new GridCoord(0, 0),
                new GridCoord(4, 0),
                6,
                5,
                out BattleUnit hero,
                out _);

            var processor = new BattleCommandProcessor(context);
            // 0: Player MoveAndWait (BeforeState: Turn 1 PlayerPhase, hero HasActed=false)
            Assert.That(processor.Execute(new MoveAndWaitCommand(hero.Id, new GridCoord(1, 0))).IsSuccess, Is.True);
            // 1: End PlayerPhase -> EnemyPhase (BeforeState: Turn 1 PlayerPhase)
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            // 2: End EnemyPhase -> Turn 2 PlayerPhase (BeforeState: EnemyPhase -> unsafe to expose in UI!)
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);

            Assert.That(processor.History.Count, Is.EqualTo(3));

            var historyGo = new GameObject("HistoryViewTest", typeof(RectTransform), typeof(CanvasGroup));
            historyGo.SetActive(false);

            var viewport = new GameObject("Viewport", typeof(RectTransform)).GetComponent<RectTransform>();
            viewport.SetParent(historyGo.transform, false);
            var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(viewport, false);

            GameObject entryPrefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleHistoryCanvas.prefab");
            BattleHistoryView templateHistoryView = entryPrefabAsset != null
                ? entryPrefabAsset.GetComponentInChildren<BattleHistoryView>(true)
                : null;
            BattleHistoryEntryView entryPrefab = null;
            if (templateHistoryView != null)
            {
                var serializedTemplate = new SerializedObject(templateHistoryView);
                entryPrefab = serializedTemplate.FindProperty("entryPrefab").objectReferenceValue as BattleHistoryEntryView;
            }

            Assert.That(entryPrefab, Is.Not.Null);

            BattleHistoryView historyView = historyGo.AddComponent<BattleHistoryView>();
            var serializedView = new SerializedObject(historyView);
            serializedView.FindProperty("viewport").objectReferenceValue = viewport;
            serializedView.FindProperty("content").objectReferenceValue = content;
            serializedView.FindProperty("entryPrefab").objectReferenceValue = entryPrefab;
            serializedView.ApplyModifiedPropertiesWithoutUndo();
            historyGo.SetActive(true);

            historyView.Show(processor.History.Entries, context);

            // Only entries 0 & 1 have BeforeState.Phase == PlayerPhase; default selected is real index 1!
            Assert.That(historyView.SelectedHistoryIndex, Is.EqualTo(1));

            // Rewinding to selected safe index restores Turn 1 PlayerPhase (not EnemyPhase).
            Assert.That(processor.TryRewindToBefore(historyView.SelectedHistoryIndex), Is.True);
            Assert.That(context.Turns.CurrentPhase, Is.EqualTo(BattlePhase.PlayerPhase));
            Assert.That(context.Turns.TurnNumber, Is.EqualTo(1));
            Assert.That(hero.HasActed, Is.True);

            // Rewinding again to entry 0 restores hero before action!
            historyView.Show(processor.History.Entries, context);
            Assert.That(historyView.SelectedHistoryIndex, Is.EqualTo(0));
            Assert.That(processor.TryRewindToBefore(historyView.SelectedHistoryIndex), Is.True);
            Assert.That(context.Turns.CurrentPhase, Is.EqualTo(BattlePhase.PlayerPhase));
            Assert.That(hero.HasActed, Is.False);
            Assert.That(hero.CurGrid, Is.EqualTo(new GridCoord(0, 0)));

            Object.DestroyImmediate(historyGo);
        }

        [Test]
        public void BattleForecastView_DisplaysSkillNameAndAoeExtraTargetCount()
        {
            var root = new GameObject("ForecastViewTest", typeof(RectTransform), typeof(CanvasGroup));
            var ourPanel = new GameObject("OurBattleInfo", typeof(RectTransform));
            ourPanel.transform.SetParent(root.transform, false);
            var targetPanel = new GameObject("TargetBattleInfo", typeof(RectTransform));
            targetPanel.transform.SetParent(root.transform, false);

            TMP_Text pName = CreateForecastText(ourPanel.transform, "UnitName");
            TMP_Text pWeapon = CreateForecastText(ourPanel.transform, "WeaponName");
            TMP_Text pHp = CreateForecastText(ourPanel.transform, "LeftHP");
            TMP_Text pAtk = CreateForecastText(ourPanel.transform, "AtkText");
            TMP_Text pHit = CreateForecastText(ourPanel.transform, "HitText");
            Slider pSlider = CreateForecastSlider(ourPanel.transform, "HPSlider");

            TMP_Text eName = CreateForecastText(targetPanel.transform, "UnitName");
            TMP_Text eWeapon = CreateForecastText(targetPanel.transform, "WeaponName");
            TMP_Text eHp = CreateForecastText(targetPanel.transform, "LeftHP");
            TMP_Text eAtk = CreateForecastText(targetPanel.transform, "AtkText");
            TMP_Text eHit = CreateForecastText(targetPanel.transform, "HitText");
            Slider eSlider = CreateForecastSlider(targetPanel.transform, "HPSlider");

            BattleForecastView view = root.AddComponent<BattleForecastView>();
            var so = new SerializedObject(view);
            so.FindProperty("playerUnitName").objectReferenceValue = pName;
            so.FindProperty("playerLeftHP").objectReferenceValue = pHp;
            so.FindProperty("playerAtk").objectReferenceValue = pAtk;
            so.FindProperty("playerHit").objectReferenceValue = pHit;
            so.FindProperty("playerHPSlider").objectReferenceValue = pSlider;
            so.FindProperty("enemyUnitName").objectReferenceValue = eName;
            so.FindProperty("enemyLeftHP").objectReferenceValue = eHp;
            so.FindProperty("enemyAtk").objectReferenceValue = eAtk;
            so.FindProperty("enemyHit").objectReferenceValue = eHit;
            so.FindProperty("enemyHPSlider").objectReferenceValue = eSlider;
            so.FindProperty("canvasGroup").objectReferenceValue = root.GetComponent<CanvasGroup>();
            so.ApplyModifiedPropertiesWithoutUndo();

            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var fireTome = new WeaponProfile("火焰", WeaponCategory.Tome, DamageType.Magical, 5, 85, 0, 1, 2);
            var player = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "法师",
                1,
                mageClass,
                fireTome,
                CreateStats(maxHp: 20, patk: 3, matk: 8, movement: 4),
                new GridCoord(0, 0));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "盗贼",
                CreateStats(maxHp: 24, patk: 5, matk: 0, movement: 4),
                new GridCoord(2, 0));

            var forecast = new CombatForecastResult(
                player.Id,
                enemy.Id,
                2,
                new CombatSideForecast(player.Id, 20, 20, 13, 100, 20, true),
                new CombatSideForecast(enemy.Id, 24, 24, 0, 0, 11, false));

            view.Show(forecast, player, enemy);
            Assert.That(pWeapon.text, Is.EqualTo("火焰"));
            Assert.That(eName.text, Is.EqualTo("盗贼"));
            Assert.That(eAtk.text, Is.EqualTo("--"));

            view.Show(forecast, player, enemy, "奥术飞弹", additionalAffectedEnemyCount: 2);
            Assert.That(pWeapon.text, Is.EqualTo("奥术飞弹"));
            Assert.That(eName.text, Is.EqualTo("盗贼 (+2)"));
            Assert.That(pAtk.text, Is.EqualTo("13"));
            Assert.That(pHit.text, Is.EqualTo("100%"));
            Assert.That(eHp.text, Is.EqualTo("11"));

            Object.DestroyImmediate(root);
        }

        [Test]
        public void UnitInfoView_ShowSetsNonBlockingRaycasts()
        {
            var go = new GameObject("UnitInfoTest", typeof(RectTransform), typeof(CanvasGroup));
            CanvasGroup canvasGroup = go.GetComponent<CanvasGroup>();
            UnitInfoView infoView = go.AddComponent<UnitInfoView>();
            var so = new SerializedObject(infoView);
            so.FindProperty("canvasGroup").objectReferenceValue = canvasGroup;
            so.ApplyModifiedPropertiesWithoutUndo();

            var unit = new BattleUnit(
                new UnitId(1),
                Faction.Enemy,
                "盗贼",
                CreateStats(maxHp: 20, patk: 6, matk: 0, movement: 4),
                new GridCoord(1, 1));

            infoView.Show(unit, new BattleMap(4, 4));
            Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
            Assert.That(canvasGroup.interactable, Is.False);
            Assert.That(canvasGroup.blocksRaycasts, Is.False);

            infoView.Hide();
            Assert.That(canvasGroup.alpha, Is.EqualTo(0f));

            Object.DestroyImmediate(go);
        }

        private static TMP_Text CreateForecastText(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            return go.GetComponent<TextMeshProUGUI>();
        }

        private static Slider CreateForecastSlider(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            return go.GetComponent<Slider>();
        }

        private static Button CreateMenuButton(Transform parent, string name, string label)
        {
            var go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button));
            go.transform.SetParent(parent, false);

            var textGo = new GameObject(
                "Text (TMP)",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            textGo.GetComponent<TextMeshProUGUI>().text = label;

            return go.GetComponent<Button>();
        }

        private static BattleContext CreateContext(
            IReadOnlyList<CardProfile> deck,
            GridCoord heroPos,
            GridCoord enemyPos,
            int mapWidth,
            int mapHeight,
            out BattleUnit hero,
            out BattleUnit enemy)
        {
            var map = new BattleMap(mapWidth, mapHeight);
            var units = new BattleUnitController();

            hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "Hero",
                CreateStats(maxHp: 20, patk: 6, matk: 8, movement: 3),
                heroPos);

            enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "Bandit",
                CreateStats(maxHp: 20, patk: 5, matk: 0, movement: 3),
                enemyPos);

            Assert.That(units.AddUnit(hero, map), Is.Not.Null);
            Assert.That(units.AddUnit(enemy, map), Is.Not.Null);

            return new BattleContext(
                map,
                units,
                new SeededBattleRandom(42),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, deck));
        }

        private static UnitStats CreateStats(
            int maxHp = 20,
            int patk = 6,
            int matk = 8,
            int movement = 3)
        {
            return new UnitStats(
                maxHp,
                patk,
                phyDef: 0,
                matk: matk,
                magicDef: 0,
                hit: 100,
                avoid: 0,
                movement: movement,
                minAttackRange: 1,
                maxAttackRange: 1);
        }
    }
}
