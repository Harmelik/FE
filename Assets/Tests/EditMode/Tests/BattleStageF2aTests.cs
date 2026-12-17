using System.Collections.Generic;
using System.Linq;
using FE.Battle;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FE.Tests
{
    public class BattleStageF2aTests
    {
        private static UnitStats MakeStats(
            int maxHp = 24,
            int patk = 8,
            int phyDef = 3,
            int matk = 8,
            int magicDef = 3,
            int speed = 8,
            int dexterity = 10,
            int luck = 5,
            int movement = 4)
        {
            return UnitStats.Create(
                maxHp,
                patk,
                phyDef,
                matk,
                magicDef,
                speed,
                dexterity,
                luck,
                movement: movement,
                minAttackRange: 1,
                maxAttackRange: 1);
        }

        [Test]
        public void CommanderDefeat_WhenPlayerCommanderDies_ImmediatelyTriggersPlayerDefeat()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();

            var commander = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "猎手指挥官",
                MakeStats(maxHp: 10),
                new GridCoord(1, 1),
                isCommander: true);
            var survivor = new BattleUnit(
                new UnitId(2),
                Faction.Player,
                "队友",
                MakeStats(maxHp: 30),
                new GridCoord(0, 1));
            var enemy = new BattleUnit(
                new UnitId(3),
                Faction.Enemy,
                "敌兵",
                MakeStats(maxHp: 20, patk: 18, dexterity: 120),
                new GridCoord(2, 1));

            units.AddUnit(commander, map);
            units.AddUnit(survivor, map);
            units.AddUnit(enemy, map);

            var context = new BattleContext(map, units, new SeededBattleRandom(1), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);

            // End player turn so enemy attacks and kills commander while survivor is still alive.
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            BattleCommandResult result = processor.Execute(new MoveAndAttackCommand(enemy.Id, commander.Id, enemy.CurGrid));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(commander.IsDead, Is.True);
            Assert.That(survivor.IsDead, Is.False);
            Assert.That(result.BattleOutcome.HasValue, Is.True);
            Assert.That(result.BattleOutcome.Value.OutcomeType, Is.EqualTo(BattleOutcomeType.PlayerDefeat));
            Assert.That(result.BattleOutcome.Value.Reason, Is.EqualTo(BattleOutcomeReason.CommanderDefeated));
        }

        [Test]
        public void ArcherPreset_MarksBowUnitAsCommander_BoostsTrapRangeToSix_AndVolleyHitsFlying3x()
        {
            BattleEncounterConfig encounter = AssetDatabase.LoadAssetAtPath<BattleEncounterConfig>(
                "Assets/Datas/BattleEncounters/Chapter01Encounter.asset");
            Assert.That(encounter, Is.Not.Null);

            var factory = new BattleSetUpFactory();
            BattleContext presetContext = factory.CreateContext(encounter, battleRandomSeed: 7, BattleCommanderPreset.Archer);

            BattleUnit bowCommander = presetContext.Units.AllUnits.FirstOrDefault(u => u.IsCommander);
            Assert.That(bowCommander, Is.Not.Null);
            Assert.That(bowCommander.EquippedWeapon.Category, Is.EqualTo(WeaponCategory.Bow));

            CardProfile trapCard = StageFCommanderCatalog.CreateSnareTrapCard();
            Assert.That(presetContext.Rules.GetEffectiveMaxRange(presetContext, trapCard), Is.EqualTo(6));

            // Focused verification of 1x3 Volley flying 3x effectiveness on an open board.
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();
            var archerClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("IronBow", WeaponCategory.Bow, DamageType.Physical, 4, 85, 5, 2, 2);
            var archer = new BattleUnit(new UnitId(1), Faction.Player, "猎手", 1, archerClass, bow, MakeStats(patk: 8), new GridCoord(4, 4), isCommander: true);
            var pegasusClass = new UnitClassProfile("Pegasus", WeaponCategory.Lance, 5, MovementType.Flying);
            var lance = new WeaponProfile("Lance", WeaponCategory.Lance, DamageType.Physical, 4, 80, 0, 1, 1);
            var flyer = new BattleUnit(new UnitId(2), Faction.Enemy, "天马骑士", 1, pegasusClass, lance, MakeStats(maxHp: 40, phyDef: 5), new GridCoord(6, 4));
            units.AddUnit(archer, map);
            units.AddUnit(flyer, map);

            CardProfile volley = StageFCommanderCatalog.CreateVolley1x3Card();
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(3),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.MoraleDefault, new[] { volley, volley, volley, volley }));
            var processor = new BattleCommandProcessor(context);

            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForDirection(CardinalDirection.East, archer.Id)));

            Assert.That(result.IsSuccess, Is.True);
            // (8 + 4) * 3 - 5 = 31 damage => 40 - 31 = 9 HP
            Assert.That(flyer.CurHP, Is.EqualTo(9));
        }

        [Test]
        public void MagePreset_DiscountsFirstPurpleUnitSkillPerTurn_AndRewindRestoresDiscount()
        {
            var map = new BattleMap(7, 7);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("FireTome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);
            var mage = new BattleUnit(new UnitId(1), Faction.Player, "法师", 1, mageClass, tome, MakeStats(matk: 9), new GridCoord(2, 2), isCommander: true);
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌人", MakeStats(maxHp: 35, magicDef: 2), new GridCoord(4, 2));
            units.AddUnit(mage, map);
            units.AddUnit(enemy, map);

            CardProfile bolt = StageFCommanderCatalog.CreatePurpleArcaneBoltCard();
            var rules = new BattleRulePipeline();
            rules.Register(new MageFirstPurpleDiscountPassive());

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(2),
                new BattleTurnController(units),
                energy: new BattleEnergyState(new BattleEnergyRules(startingEnergy: 4, maxEnergy: 6, turnStartEnergy: 0, combatGain: 1, killBonusGain: 1)),
                cards: new BattleCardController(BattleCardRules.MoraleDefault, new[] { bolt, bolt, bolt, bolt }),
                rules: rules);
            var processor = new BattleCommandProcessor(context);

            // First Purple UnitSkill costs 2 - 1 = 1.
            Assert.That(context.Rules.GetEffectiveEnergyCost(context, bolt), Is.EqualTo(1));
            BattleCommandResult play1 = processor.Execute(
                new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(enemy.Id, mage.Id)));
            Assert.That(play1.IsSuccess, Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(3));
            Assert.That(context.Cards.PurpleUnitSkillsPlayedThisTurn, Is.EqualTo(1));

            // Second Purple UnitSkill this turn returns to full cost 2.
            Assert.That(context.Rules.GetEffectiveEnergyCost(context, bolt), Is.EqualTo(2));

            // Rewind before first card play restores PurpleUnitSkillsPlayedThisTurn back to 0 and discount back to 1.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(context.Cards.PurpleUnitSkillsPlayedThisTurn, Is.EqualTo(0));
            Assert.That(context.Rules.GetEffectiveEnergyCost(context, bolt), Is.EqualTo(1));
        }

        [Test]
        public void MagePreset_ManaShortageLocksPurpleSkillsUntilCleared_AndArcaneStormHitsMultiTargets()
        {
            var map = new BattleMap(7, 7);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("FireTome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);
            var mage = new BattleUnit(new UnitId(1), Faction.Player, "法师", 1, mageClass, tome, MakeStats(matk: 8), new GridCoord(3, 3), isCommander: true);
            var enemy1 = new BattleUnit(new UnitId(2), Faction.Enemy, "E1", MakeStats(maxHp: 24, magicDef: 2), new GridCoord(3, 5));
            var enemy2 = new BattleUnit(new UnitId(3), Faction.Enemy, "E2", MakeStats(maxHp: 24, magicDef: 3), new GridCoord(4, 4));
            units.AddUnit(mage, map);
            units.AddUnit(enemy1, map);
            units.AddUnit(enemy2, map);

            CardProfile storm = StageFCommanderCatalog.CreateArcaneStormCard();
            CardProfile shortage = StageFCommanderCatalog.CreateManaShortageWeaknessCard();
            var rules = new BattleRulePipeline();
            rules.Register(new MageFirstPurpleDiscountPassive());

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(4),
                new BattleTurnController(units),
                energy: new BattleEnergyState(new BattleEnergyRules(startingEnergy: 3, maxEnergy: 6, turnStartEnergy: 0, combatGain: 1, killBonusGain: 1)),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 2, turnStartDrawCount: 1, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { storm, shortage }),
                rules: rules);
            var processor = new BattleCommandProcessor(context);

            CardInstance stormInst = context.Cards.Hand.First(c => c.Profile.CardId == "arcane_storm");
            CardInstance shortageInst = context.Cards.Hand.First(c => c.Profile.CardId == "mana_shortage");

            // While 法力短缺 is in hand, 奥术风暴 is blocked.
            Assert.That(context.Rules.CanPlayCard(context, storm, out _), Is.False);
            Assert.That(processor.Execute(new PlayCardCommand(stormInst.InstanceId, CardPlayTarget.ForSelf(mage.Id))).IsSuccess, Is.False);

            // Spend 2 energy to clear 法力短缺; 1 energy remains for discounted 奥术风暴 (2 - 1 = 1).
            Assert.That(processor.Execute(new PlayCardCommand(shortageInst.InstanceId, CardPlayTarget.ForSelf())).IsSuccess, Is.True);
            Assert.That(context.Rules.CanPlayCard(context, storm, out _), Is.True);

            BattleCommandResult stormResult = processor.Execute(
                new PlayCardCommand(stormInst.InstanceId, CardPlayTarget.ForSelf(mage.Id)));
            Assert.That(stormResult.IsSuccess, Is.True);
            Assert.That(stormResult.CardPlayResult.Value.UnitHits.Count, Is.EqualTo(2));
            // 8 + 5 - 2 = 11 -> 13 HP; 8 + 5 - 3 = 10 -> 14 HP
            Assert.That(enemy1.CurHP, Is.EqualTo(13));
            Assert.That(enemy2.CurHP, Is.EqualTo(14));
        }

        [Test]
        public void SkillTargetingController_DirectionalTwoStep_HighlightsThenShowsForecastOnClick_AndCancelReturnsToAiming()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();
            var archerClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("IronBow", WeaponCategory.Bow, DamageType.Physical, 4, 90, 5, 2, 2);
            var origin = new GridCoord(4, 4);

            var archer = new BattleUnit(new UnitId(1), Faction.Player, "猎手", 1, archerClass, bow, MakeStats(patk: 8), origin);
            var eastEnemy = new BattleUnit(new UnitId(2), Faction.Enemy, "东侧敌军", MakeStats(maxHp: 30, phyDef: 3), new GridCoord(6, 4));
            units.AddUnit(archer, map);
            units.AddUnit(eastEnemy, map);

            CardProfile volley = StageFCommanderCatalog.CreateVolley1x3Card();
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(5),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { volley, volley, volley, volley }));

            var controller = new BattleSkillTargetingController();
            controller.Bind(context, null, null, null, null);

            Assert.That(controller.Begin(archer, context.Cards.Hand[0], origin, new List<BattleUnit> { eastEnemy }), Is.True);
            Assert.That(controller.Mode, Is.EqualTo(SkillTargetingMode.DirectionalAiming));
            Assert.That(controller.HoveredDirection, Is.EqualTo(CardinalDirection.East));

            // Hover north updates preview direction cleanly.
            controller.HandleHoverGrid(new GridCoord(4, 6));
            Assert.That(controller.HoveredDirection, Is.EqualTo(CardinalDirection.North));

            // Clicking east aims East and advances Step 1 -> Step 2 (DirectionalConfirming), NOT immediate cast.
            bool readyOnFirstClick = controller.TryHandleGridClick(new GridCoord(6, 4), out _);
            Assert.That(readyOnFirstClick, Is.False);
            Assert.That(controller.Mode, Is.EqualTo(SkillTargetingMode.DirectionalConfirming));
            Assert.That(controller.LockedDirection, Is.EqualTo(CardinalDirection.East));
            Assert.That(controller.PrimaryTarget, Is.SameAs(eastEnemy));

            // Canceling once returns to DirectionalAiming rather than closing skill targeting completely.
            Assert.That(controller.CancelStep(), Is.False);
            Assert.That(controller.Mode, Is.EqualTo(SkillTargetingMode.DirectionalAiming));

            // Lock East again, then confirm on Step 2 to produce final CardPlayTarget.
            Assert.That(controller.TryHandleGridClick(new GridCoord(6, 4), out _), Is.False);
            Assert.That(controller.TryHandleGridClick(new GridCoord(6, 4), out CardPlayTarget readyTarget), Is.True);
            Assert.That(readyTarget.Direction, Is.EqualTo(CardinalDirection.East));
            Assert.That(readyTarget.CasterUnitId, Is.EqualTo(archer.Id));
        }

        [Test]
        public void TerrainInfoView_DisplaysSplitPhysicalMagicAvoid_AndPlayerTrapHint()
        {
            var canvasGo = new GameObject("HudCanvas", typeof(RectTransform));
            var unitRect = new GameObject("InfoPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            unitRect.SetParent(canvasGo.transform, false);

            var terrainGo = new GameObject("TerrainInfo", typeof(RectTransform), typeof(CanvasGroup));
            terrainGo.transform.SetParent(canvasGo.transform, false);
            TerrainInfoView terrainView = terrainGo.AddComponent<TerrainInfoView>();

            TerrainProfile forestWithMist = TerrainProfile.CombineWithOverlay(
                TerrainCatalog.Get(TerrainType.Forest),
                TileOverlayCatalog.Get(TileOverlayType.Mist));

            terrainView.Show(forestWithMist, hasUnitAbove: false, unitRect);
            Assert.That(terrainView.IsVisible, Is.True);
            Assert.That(terrainView.AvoidText.text, Is.EqualTo("物+60% 魔+30%"));
            Assert.That(terrainView.TerrainNameText.text, Is.EqualTo("森林 · 迷雾"));

            var trapOverlay = new TileOverlayInstance(new GridCoord(2, 2), TileOverlayType.Trap, Faction.Player, 0, 2, 20);
            terrainView.Show(TerrainCatalog.Get(TerrainType.Plain), hasUnitAbove: false, unitRect, trapOverlay);
            Assert.That(terrainView.RestrictionText.text, Does.Contain("暗置陷阱"));

            Object.DestroyImmediate(canvasGo);
        }
    }
}
