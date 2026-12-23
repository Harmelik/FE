using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Tests
{
    public class BattleCombatRulesTests
    {
        private sealed class FixedSequenceRandom : IBattleRandom
        {
            private readonly Queue<int> percentRolls;

            public FixedSequenceRandom(params int[] rolls)
            {
                percentRolls = new Queue<int>(rolls);
            }

            public int RollPercent()
            {
                return percentRolls.Count > 0 ? percentRolls.Dequeue() : 0;
            }

            public int NextInt(int maxExclusive) => 0;

            public BattleRandomState CaptureState() => new BattleRandomState(1);

            public void RestoreState(BattleRandomState state)
            {
            }
        }

        [Test]
        public void FortunesWeaveFormulas_ComputePhysicalMagicalHitAvoidAndCrit()
        {
            var swordClass = new UnitClassProfile("Swordmaster", WeaponCategory.Sword, 5);
            var tomeClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);

            var sword = new WeaponProfile("必杀剑", WeaponCategory.Sword, DamageType.Physical, might: 6, hit: 85, crit: 20, minRange: 1, maxRange: 1, avoid: 5);
            var tome = new WeaponProfile("火焰", WeaponCategory.Tome, DamageType.Magical, might: 5, hit: 90, crit: 5, minRange: 1, maxRange: 2, avoid: 0);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                1,
                swordClass,
                sword,
                UnitStats.Create(maxHP: 28, patk: 12, phyDef: 5, matk: 4, magicDef: 4, speed: 14, dexterity: 13, luck: 9),
                new GridCoord(0, 0));

            var enemyMage = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "敌法师",
                1,
                tomeClass,
                tome,
                UnitStats.Create(maxHP: 24, patk: 3, phyDef: 3, matk: 10, magicDef: 6, speed: 10, dexterity: 12, luck: 6),
                new GridCoord(1, 0));

            // Physical panel Hit = 85 + Dex(13) = 98
            Assert.That(hero.GetPanelHit(), Is.EqualTo(98));
            // Physical panel Crit = 20 + (Dex(13)+Luck(9))/2 = 20 + 11 = 31
            Assert.That(hero.GetPanelCrit(), Is.EqualTo(31));
            // Enemy Crit Avoid = Luck(6)
            Assert.That(enemyMage.GetCritAvoid(), Is.EqualTo(6));

            // Magical panel Hit = 90 + (Dex(12)+Luck(6))/2 = 99
            Assert.That(enemyMage.GetPanelHit(), Is.EqualTo(99));
            // Hero Physical Avoid on Forest(+30) = Speed(14) + WeaponAvoid(5) + 30 = 49
            Assert.That(hero.GetPanelAvoid(DamageType.Physical, TerrainCatalog.Get(TerrainType.Forest)), Is.EqualTo(49));
            // Hero Magical Avoid on Plain = (Speed(14)+Luck(9))/2 + WeaponAvoid(5) = 11 + 5 = 16
            Assert.That(hero.GetPanelAvoid(DamageType.Magical, TerrainCatalog.Get(TerrainType.Plain)), Is.EqualTo(16));

            var map = new BattleMap(5, 5);
            map.SetTerrain(enemyMage.CurGrid, TerrainType.Forest, durationTurns: 0);
            var units = new BattleUnitController();
            Assert.That(units.AddUnit(hero, map), Is.Not.Null);
            Assert.That(units.AddUnit(enemyMage, map), Is.Not.Null);

            var context = new BattleContext(
                map,
                units,
                new FixedSequenceRandom(0),
                new BattleTurnController(units));

            Assert.That(
                CombatForecastQuery.TryCalculate(context, hero, enemyMage, hero.CurGrid, out CombatForecastResult forecast),
                Is.True);

            // Physical damage = (12+6) - (3 + Forest PhyDef 1) = 14
            Assert.That(forecast.AttackerForecast.Damage, Is.EqualTo(14));
            // Hit = 98 - (Speed(10) + TomeAvoid(0) + ForestAvoid(30)) = 58%
            Assert.That(forecast.AttackerForecast.HitChance, Is.EqualTo(58));
            // Crit = 31 - 6 = 25%
            Assert.That(forecast.AttackerForecast.CritChance, Is.EqualTo(25));
            // Speed diff = 14 - 10 = 4 -> Follow-up!
            Assert.That(forecast.AttackerForecast.AttackCount, Is.EqualTo(2));
            Assert.That(forecast.AttackerForecast.CanFollowUp, Is.True);
            // Total damage 14*2 = 28 >= 24 HP -> lethal after follow-up
            Assert.That(forecast.DefenderForecast.ProjectedHp, Is.EqualTo(0));
            // Defender counters once with magic: Hit = 99 - 16 = 83%, Crit = (5 + 9) - 9 = 5%, Dmg = (10+5)-4 = 11
            Assert.That(forecast.DefenderForecast.AttackCount, Is.EqualTo(1));
            Assert.That(forecast.DefenderForecast.HitChance, Is.EqualTo(83));
            Assert.That(forecast.DefenderForecast.CritChance, Is.EqualTo(5));
            Assert.That(forecast.AttackerForecast.ProjectedHp, Is.EqualTo(17));
        }

        [Test]
        public void CombatAttackResolver_ExecutesFollowUpOrder_AndThreeTimesCritDamage()
        {
            var swordClass = new UnitClassProfile("Swordmaster", WeaponCategory.Sword, 5);
            var knightSwordClass = new UnitClassProfile("Knight", WeaponCategory.Sword, 4);

            var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, might: 5, hit: 90, crit: 20, minRange: 1, maxRange: 1);
            var knightSword = new WeaponProfile("重剑", WeaponCategory.Sword, DamageType.Physical, might: 4, hit: 85, crit: 0, minRange: 1, maxRange: 1);

            var fastHero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "快剑",
                1,
                swordClass,
                ironSword,
                UnitStats.Create(maxHP: 30, patk: 5, phyDef: 3, matk: 0, magicDef: 2, speed: 15, dexterity: 10, luck: 10),
                new GridCoord(0, 0));

            var slowKnight = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "重甲",
                1,
                knightSwordClass,
                knightSword,
                UnitStats.Create(maxHP: 40, patk: 8, phyDef: 4, matk: 0, magicDef: 2, speed: 6, dexterity: 10, luck: 5),
                new GridCoord(1, 0));

            var map = new BattleMap(4, 4);
            var units = new BattleUnitController();
            Assert.That(units.AddUnit(fastHero, map), Is.Not.Null);
            Assert.That(units.AddUnit(slowKnight, map), Is.Not.Null);

            // Rolls:
            // Strike 1 (Attacker): hitRoll=10 (<94), critRoll=50 (>=25 -> normal 6 dmg; knight HP 40->34)
            // Strike 2 (Defender): hitRoll=20 (<80), critRoll=90 (>=5 -> normal 9 dmg; hero HP 30->21)
            // Strike 3 (Attacker follow-up): hitRoll=5 (<94), critRoll=10 (<25 -> CRIT 6*3=18 dmg; knight HP 34->16)
            var rng = new FixedSequenceRandom(10, 50, 20, 90, 5, 10);
            var context = new BattleContext(map, units, rng, new BattleTurnController(units));

            Assert.That(CombatForecastQuery.TryCalculate(context, fastHero, slowKnight, fastHero.CurGrid, out CombatForecastResult forecast), Is.True);
            CombatAttackResult result = CombatAttackResolver.Resolve(context, fastHero, slowKnight, forecast);

            Assert.That(result.Strikes.Count, Is.EqualTo(3));
            Assert.That(result.Strikes[0].IsCounterattack, Is.False);
            Assert.That(result.Strikes[0].IsFollowUp, Is.False);
            Assert.That(result.Strikes[0].Damage, Is.EqualTo(6));
            Assert.That(result.Strikes[0].IsCrit, Is.False);

            Assert.That(result.Strikes[1].IsCounterattack, Is.True);
            Assert.That(result.Strikes[1].Damage, Is.EqualTo(9));

            Assert.That(result.Strikes[2].IsCounterattack, Is.False);
            Assert.That(result.Strikes[2].IsFollowUp, Is.True);
            Assert.That(result.Strikes[2].IsCrit, Is.True);
            Assert.That(result.Strikes[2].Damage, Is.EqualTo(18));

            Assert.That(result.AttackerFollowedUp, Is.True);
            Assert.That(result.AttackerCritted, Is.True);
            Assert.That(result.AttackerDamage, Is.EqualTo(24));
            Assert.That(slowKnight.CurHP, Is.EqualTo(16));
            Assert.That(fastHero.CurHP, Is.EqualTo(21));
        }

        [Test]
        public void BattleForecastView_DisplaysFollowUpMultiplierAndCritPercent()
        {
            var root = new GameObject("ForecastCritTest", typeof(RectTransform), typeof(CanvasGroup));
            var ourPanel = new GameObject("OurBattleInfo", typeof(RectTransform));
            ourPanel.transform.SetParent(root.transform, false);
            var targetPanel = new GameObject("TargetBattleInfo", typeof(RectTransform));
            targetPanel.transform.SetParent(root.transform, false);

            TMP_Text pName = CreateTmpText(ourPanel.transform, "UnitName");
            TMP_Text pHp = CreateTmpText(ourPanel.transform, "LeftHP");
            TMP_Text pAtk = CreateTmpText(ourPanel.transform, "AtkText");
            TMP_Text pHitLabel = CreateTmpText(ourPanel.transform, "Hit");
            TMP_Text pHit = CreateTmpText(ourPanel.transform, "HitText");
            Slider pSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            pSlider.transform.SetParent(ourPanel.transform, false);

            TMP_Text eName = CreateTmpText(targetPanel.transform, "UnitName");
            TMP_Text eHp = CreateTmpText(targetPanel.transform, "LeftHP");
            TMP_Text eAtk = CreateTmpText(targetPanel.transform, "AtkText");
            TMP_Text eHitLabel = CreateTmpText(targetPanel.transform, "Hit");
            TMP_Text eHit = CreateTmpText(targetPanel.transform, "HitText");
            Slider eSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            eSlider.transform.SetParent(targetPanel.transform, false);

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

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                UnitStats.Create(28, 12, 5, 0, 4, speed: 14, dexterity: 12, luck: 8, movement: 4, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(0, 0));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "盗贼",
                UnitStats.Create(24, 8, 3, 0, 2, speed: 8, dexterity: 8, luck: 4, movement: 4, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(1, 0));

            var forecast = new CombatForecastResult(
                hero.Id,
                enemy.Id,
                1,
                new CombatSideForecast(hero.Id, 28, 28, 11, 95, 22, true, critChance: 28, attackCount: 2),
                new CombatSideForecast(enemy.Id, 24, 24, 6, 70, 2, true, critChance: 4, attackCount: 1));

            view.Show(forecast, hero, enemy);

            Assert.That(pAtk.text, Is.EqualTo("11 <color=#FFD966>×2</color>"));
            Assert.That(eAtk.text, Is.EqualTo("6"));
            TMP_Text pCrit = ourPanel.transform.Find("CritText")?.GetComponent<TMP_Text>();
            TMP_Text eCrit = targetPanel.transform.Find("CritText")?.GetComponent<TMP_Text>();
            Assert.That(pCrit, Is.Not.Null);
            Assert.That(eCrit, Is.Not.Null);
            Assert.That(pCrit.text, Is.EqualTo("28%"));
            Assert.That(eCrit.text, Is.EqualTo("4%"));

            Object.DestroyImmediate(root);
        }

        [Test]
        public void TerrainInfoView_DisplaysBonusesAndRepositionsBasedOnUnitInfo()
        {
            var canvasGo = new GameObject("HudCanvas", typeof(RectTransform));
            var unitRect = new GameObject("InfoPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            unitRect.SetParent(canvasGo.transform, false);
            unitRect.anchorMin = new Vector2(0f, 1f);
            unitRect.anchorMax = new Vector2(0f, 1f);
            unitRect.pivot = new Vector2(0f, 1f);
            unitRect.anchoredPosition = Vector2.zero;
            unitRect.sizeDelta = new Vector2(395f, 500f);

            var terrainGo = new GameObject("TerrainInfo", typeof(RectTransform), typeof(CanvasGroup));
            terrainGo.transform.SetParent(canvasGo.transform, false);
            TerrainInfoView terrainView = terrainGo.AddComponent<TerrainInfoView>();

            terrainView.Show(TerrainCatalog.Get(TerrainType.Forest), hasUnitAbove: true, unitRect);
            Assert.That(terrainView.IsVisible, Is.True);
            Assert.That(terrainView.AvoidText.text, Is.EqualTo("+30%"));
            Assert.That(terrainView.BonusText.text, Is.EqualTo("双防 +1"));
            Assert.That(terrainView.TerrainNameText.text, Is.EqualTo("森林"));
            Assert.That(terrainView.RestrictionText.text, Is.EqualTo("移动消耗 2"));
            Assert.That(terrainView.RootRect.anchoredPosition.y, Is.EqualTo(-510f).Within(0.1f));
            Assert.That(terrainGo.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);

            terrainView.Show(TerrainCatalog.Get(TerrainType.Mountain), hasUnitAbove: false, unitRect);
            Assert.That(terrainView.AvoidText.text, Is.EqualTo("0%"));
            Assert.That(terrainView.TerrainNameText.text, Is.EqualTo("山地"));
            Assert.That(terrainView.RestrictionText.text, Is.EqualTo("不可步行"));
            Assert.That(terrainView.RootRect.anchoredPosition.y, Is.GreaterThan(-30f));

            terrainView.Show(TerrainCatalog.Get(TerrainType.Wall), hasUnitAbove: false, unitRect);
            Assert.That(terrainView.RestrictionText.text, Is.EqualTo("不可通行"));

            Object.DestroyImmediate(canvasGo);
        }

        [Test]
        public void BattleObjectiveHudPrefab_IsAnchoredToTopRightCorner()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/BattleObjectiveHudCanvas.prefab");
            Assert.That(prefab, Is.Not.Null);

            Transform objectivePanel = prefab.transform.Find("ObjectivePanel");
            Assert.That(objectivePanel, Is.Not.Null);
            RectTransform rect = objectivePanel as RectTransform;
            Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(1f, 1f)));
            Assert.That(rect.anchorMax, Is.EqualTo(new Vector2(1f, 1f)));
            Assert.That(rect.pivot, Is.EqualTo(new Vector2(1f, 1f)));
            Assert.That(rect.anchoredPosition.x, Is.LessThan(0f));
        }

        [Test]
        public void BattleForecastView_DisplaysFirstStrikeDamageAndCritBonus_ForSingleAndFollowUp()
        {
            var root = new GameObject("ForecastFirstStrikeTest", typeof(RectTransform), typeof(CanvasGroup));
            var ourPanel = new GameObject("OurBattleInfo", typeof(RectTransform));
            ourPanel.transform.SetParent(root.transform, false);
            var targetPanel = new GameObject("TargetBattleInfo", typeof(RectTransform));
            targetPanel.transform.SetParent(root.transform, false);

            TMP_Text pName = CreateTmpText(ourPanel.transform, "UnitName");
            TMP_Text pHp = CreateTmpText(ourPanel.transform, "LeftHP");
            TMP_Text pAtk = CreateTmpText(ourPanel.transform, "AtkText");
            CreateTmpText(ourPanel.transform, "Hit");
            TMP_Text pHit = CreateTmpText(ourPanel.transform, "HitText");
            Slider pSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            pSlider.transform.SetParent(ourPanel.transform, false);

            TMP_Text eName = CreateTmpText(targetPanel.transform, "UnitName");
            TMP_Text eHp = CreateTmpText(targetPanel.transform, "LeftHP");
            TMP_Text eAtk = CreateTmpText(targetPanel.transform, "AtkText");
            CreateTmpText(targetPanel.transform, "Hit");
            TMP_Text eHit = CreateTmpText(targetPanel.transform, "HitText");
            Slider eSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            eSlider.transform.SetParent(targetPanel.transform, false);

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

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "主角",
                UnitStats.Create(28, 12, 5, 0, 4, speed: 12, dexterity: 10, luck: 6, movement: 4, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(0, 0));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "盗贼",
                UnitStats.Create(24, 8, 3, 0, 2, speed: 8, dexterity: 8, luck: 4, movement: 4, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(1, 0));

            var singleForecast = new CombatForecastResult(
                hero.Id,
                enemy.Id,
                1,
                new CombatSideForecast(hero.Id, 28, 28, 9, 95, 22, true, critChance: 15, attackCount: 1, firstStrikeDamage: 15, firstStrikeCritChance: 35),
                new CombatSideForecast(enemy.Id, 24, 24, 6, 70, 9, true, critChance: 4, attackCount: 1));
            view.Show(singleForecast, hero, enemy);

            TMP_Text pCrit = ourPanel.transform.Find("CritText")?.GetComponent<TMP_Text>();
            Assert.That(pAtk.text, Is.EqualTo("<color=#6BF29B>15</color>"));
            Assert.That(pCrit.text, Is.EqualTo("<color=#6BF29B>35%</color>"));

            var followUpForecast = new CombatForecastResult(
                hero.Id,
                enemy.Id,
                1,
                new CombatSideForecast(hero.Id, 28, 28, 9, 95, 22, true, critChance: 15, attackCount: 2, firstStrikeDamage: 15, firstStrikeCritChance: 35),
                new CombatSideForecast(enemy.Id, 24, 24, 6, 70, 0, true, critChance: 4, attackCount: 1));
            view.Show(followUpForecast, hero, enemy);

            Assert.That(pAtk.text, Is.EqualTo("<color=#6BF29B>15</color><color=#FFD966>+9</color>"));
            Assert.That(pCrit.text, Is.EqualTo("<color=#6BF29B>35%</color>/15%"));

            Object.DestroyImmediate(root);
        }

        [Test]
        public void UnitSkillCard_AppliesStatDeltas_AndAppliesThenConsumesNextStrikeDamageBonus()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var cls = new UnitClassProfile("Warrior", WeaponCategory.Sword, 5);
            var sword = new WeaponProfile("Sword", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 1, 1);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑士",
                1,
                cls,
                sword,
                UnitStats.Create(28, patk: 10, phyDef: 5, matk: 0, magicDef: 3, speed: 10, dexterity: 10, luck: 5, movement: 5),
                new GridCoord(1, 1));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "敌人",
                1,
                cls,
                sword,
                UnitStats.Create(40, patk: 6, phyDef: 6, matk: 0, magicDef: 3, speed: 6, dexterity: 6, luck: 5, movement: 4),
                new GridCoord(2, 1));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var skillCard = CardProfile.CreateComposable(
                "heavy_smash",
                "重锤",
                "物攻+5",
                energyCost: 1,
                CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit,
                CardColor.Red,
                new[] { CardEffectAtom.PhysicalDamage(5) },
                minRange: 1,
                maxRange: 1);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(7),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { skillCard, skillCard, skillCard, skillCard }));
            var processor = new BattleCommandProcessor(context);

            hero.AddStatus(new UnitStatusInstance(UnitStatusType.PAtkDelta, 3, 1, StatusScope.FullTurn));
            hero.AddStatus(new UnitStatusInstance(UnitStatusType.AllStatsDelta, -2, 0, StatusScope.Permanent));
            hero.AddStatus(new UnitStatusInstance(UnitStatusType.NextStrikeDamageBonus, 6, 1, StatusScope.NextStrike));
            hero.AddStatus(new UnitStatusInstance(UnitStatusType.NextStrikeCritBonus, 20, 1, StatusScope.NextStrike));
            enemy.AddStatus(new UnitStatusInstance(UnitStatusType.PhyDefDelta, 2, 1, StatusScope.FullTurn));

            // Expected: rawAtk = 10 + 3 - 2 + 5 = 16; def = 6 + 2 = 8; base = 8; +6 NextStrike = 14
            Assert.That(CardTargetQuery.TryCalculateSkillCombatForecast(
                context,
                skillCard,
                hero,
                enemy.CurGrid,
                hero.CurGrid,
                out CombatForecastResult forecast,
                out _,
                out _), Is.True);
            Assert.That(forecast.AttackerForecast.Damage, Is.EqualTo(8));
            Assert.That(forecast.AttackerForecast.FirstStrikeDamage, Is.EqualTo(14));
            Assert.That(forecast.DefenderForecast.ProjectedHp, Is.EqualTo(26));

            BattleCommandResult play = processor.Execute(
                new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(enemy.Id, hero.Id, hero.CurGrid)));
            Assert.That(play.IsSuccess, Is.True);
            Assert.That(enemy.CurHP, Is.EqualTo(26));
            Assert.That(hero.GetNextStrikeDamageBonus(), Is.EqualTo(0));
            Assert.That(hero.GetNextStrikeCritBonus(), Is.EqualTo(20));

            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(enemy.CurHP, Is.EqualTo(40));
            Assert.That(hero.GetNextStrikeDamageBonus(), Is.EqualTo(6));
        }

        [Test]
        public void CombatForecastQuery_WeaponOverride_RecalculatesFollowUpWithWeaponWeight()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var cls = new UnitClassProfile("Knight", WeaponCategory.Sword | WeaponCategory.Axe, 5);
            var lightSword = new WeaponProfile("轻剑", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 1, 1, weight: 4);
            var heavyAxe = new WeaponProfile("重斧", WeaponCategory.Axe, DamageType.Physical, 9, 90, 0, 1, 1, weight: 12);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "骑士",
                1,
                cls,
                lightSword,
                UnitStats.Create(30, patk: 10, phyDef: 6, matk: 0, magicDef: 4, speed: 12, dexterity: 10, luck: 5, build: 6),
                new GridCoord(1, 1),
                initialInventory: new[]
                {
                    InventoryItemEntry.FromWeapon(lightSword),
                    InventoryItemEntry.FromWeapon(heavyAxe)
                });
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "步兵",
                1,
                cls,
                lightSword,
                UnitStats.Create(30, patk: 6, phyDef: 5, matk: 0, magicDef: 3, speed: 8, dexterity: 8, luck: 5, build: 6),
                new GridCoord(2, 1));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var context = new BattleContext(map, units, new SeededBattleRandom(3), new BattleTurnController(units));

            // Light sword: AS 12 vs 8 -> follow-up x2
            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult lightForecast, lightSword), Is.True);
            Assert.That(lightForecast.AttackerForecast.AttackCount, Is.EqualTo(2));

            // Heavy axe override: AS 12 - (12 - 6) = 6 vs 8 -> no follow-up
            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult heavyForecast, heavyAxe), Is.True);
            Assert.That(heavyForecast.AttackerForecast.AttackCount, Is.EqualTo(1));
        }

        private static TMP_Text CreateTmpText(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            return go.GetComponent<TextMeshProUGUI>();
        }
    }
}
