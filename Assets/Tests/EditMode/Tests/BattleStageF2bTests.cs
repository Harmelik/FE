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
    public class BattleStageF2bTests
    {
        private static UnitStats MakeStats(
            int maxHp = 30,
            int patk = 10,
            int phyDef = 3,
            int matk = 10,
            int magicDef = 3,
            int speed = 8,
            int dexterity = 15,
            int luck = 0,
            int movement = 4,
            int maxRange = 1)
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
                maxAttackRange: maxRange);
        }

        [Test]
        public void RedCards_PowerStrikeBuff_EarthshatterHammer3x3_AndPiercingThrustLine4_WorkAndRespectCasterRequirements()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();

            var swordClass = new UnitClassProfile("Sword", WeaponCategory.Sword, 4);
            var sword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 1, 1);
            var bowClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("IronBow", WeaponCategory.Bow, DamageType.Physical, 4, 100, 0, 2, 2);

            var swordsman = new BattleUnit(new UnitId(1), Faction.Player, "剑士", 1, swordClass, sword, MakeStats(patk: 8, speed: 12), new GridCoord(2, 4));
            var archer = new BattleUnit(new UnitId(2), Faction.Player, "弓手", 1, bowClass, bow, MakeStats(patk: 8, speed: 8), new GridCoord(2, 1));
            var enemy1 = new BattleUnit(new UnitId(3), Faction.Enemy, "E1", MakeStats(maxHp: 50, phyDef: 4, speed: 6, luck: 30), new GridCoord(3, 4));
            var enemy2 = new BattleUnit(new UnitId(4), Faction.Enemy, "E2", MakeStats(maxHp: 40, phyDef: 4, speed: 8), new GridCoord(4, 5));
            var enemy3 = new BattleUnit(new UnitId(5), Faction.Enemy, "E3", MakeStats(maxHp: 40, phyDef: 4, speed: 8), new GridCoord(5, 4));
            var lineOutOfRangeEnemy = new BattleUnit(new UnitId(6), Faction.Enemy, "E4", MakeStats(maxHp: 40, phyDef: 4, speed: 8), new GridCoord(7, 4));

            units.AddUnit(swordsman, map);
            units.AddUnit(archer, map);
            units.AddUnit(enemy1, map);
            units.AddUnit(enemy2, map);
            units.AddUnit(enemy3, map);
            units.AddUnit(lineOutOfRangeEnemy, map);

            CardProfile powerStrike = StageFCommanderCatalog.CreatePowerStrikeBuffCard();
            CardProfile hammer = StageFCommanderCatalog.CreateEarthshatterHammerCard();
            CardProfile thrust = StageFCommanderCatalog.CreatePiercingThrustCard();

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(11),
                new BattleTurnController(units),
                energy: new BattleEnergyState(new BattleEnergyRules(startingEnergy: 6, maxEnergy: 6, turnStartEnergy: 0, combatGain: 0, killBonusGain: 0)),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 3, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { powerStrike, hammer, thrust }));
            var processor = new BattleCommandProcessor(context);

            // Archer (range 2 bow) meets Physical for Piercing Thrust, NOT Melee for Earthshatter Hammer.
            Assert.That(CardTargetQuery.DoesCasterMeetWeaponRequirement(swordsman, hammer.CasterRequirement), Is.True);
            Assert.That(CardTargetQuery.DoesCasterMeetWeaponRequirement(archer, hammer.CasterRequirement), Is.False);
            Assert.That(CardTargetQuery.DoesCasterMeetWeaponRequirement(archer, thrust.CasterRequirement), Is.True);

            // Buff swordsman with 重斩蓄力 (+6 first strike only), then attack enemy1 (swordsman doubles: 12 vs 6 SPD).
            CardInstance powerStrikeInst = context.Cards.Hand.First(c => c.Profile.CardId == "power_strike_buff");
            BattleCommandResult buffRes = processor.Execute(
                new PlayCardCommand(powerStrikeInst.InstanceId, CardPlayTarget.ForUnit(swordsman.Id)));
            Assert.That(buffRes.IsSuccess, Is.True);
            Assert.That(swordsman.GetNextStrikeDamageBonus(), Is.EqualTo(6));

            // Base damage per strike = 8 + 4 - 4 = 8; with +6 on first strike: 14 + 8 = 22 -> enemy1 HP 50 -> 28.
            BattleCommandResult atkRes = processor.Execute(
                new MoveAndAttackCommand(swordsman.Id, enemy1.Id, swordsman.CurGrid));
            Assert.That(atkRes.IsSuccess, Is.True);
            Assert.That(enemy1.CurHP, Is.EqualTo(28));
            Assert.That(swordsman.GetNextStrikeDamageBonus(), Is.EqualTo(0));

            // Reset turn so swordsman can test Hammer3x3, then rewind and test Thrust Line(4).
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);

            CardInstance hammerInst = context.Cards.Hand.First(c => c.Profile.CardId == "earthshatter_hammer");
            BattleCommandResult hammerRes = processor.Execute(
                new PlayCardCommand(hammerInst.InstanceId, CardPlayTarget.ForDirection(CardinalDirection.East, swordsman.Id)));
            Assert.That(hammerRes.IsSuccess, Is.True);
            // East 3x3 covers x=3..5, y=3..5 -> hits enemy1 (3,4), enemy2 (4,5), enemy3 (5,4); misses (7,4).
            Assert.That(hammerRes.CardPlayResult.Value.UnitHits.Count, Is.EqualTo(3));
            // Damage = 8 + 5 - 4 = 9 -> enemy2/3 go from 40 to 31.
            Assert.That(enemy2.CurHP, Is.EqualTo(31));
            Assert.That(enemy3.CurHP, Is.EqualTo(31));
            Assert.That(lineOutOfRangeEnemy.CurHP, Is.EqualTo(40));

            // Rewind before Hammer, play Piercing Thrust (Line 4 East: x=3..6, y=4 -> hits enemy1 and enemy3 only).
            Assert.That(processor.TryRewindToBefore(processor.History.Count - 1), Is.True);
            CardInstance thrustInst = context.Cards.Hand.First(c => c.Profile.CardId == "piercing_thrust");
            BattleCommandResult thrustRes = processor.Execute(
                new PlayCardCommand(thrustInst.InstanceId, CardPlayTarget.ForDirection(CardinalDirection.East, swordsman.Id)));
            Assert.That(thrustRes.IsSuccess, Is.True);
            Assert.That(thrustRes.CardPlayResult.Value.UnitHits.Count, Is.EqualTo(2));
            Assert.That(enemy2.CurHP, Is.EqualTo(40)); // Not on line y=4
            Assert.That(enemy3.CurHP, Is.EqualTo(32)); // 8 + 4 - 4 = 8 dmg
        }

        [Test]
        public void BlueCard_RaiseWall_CreatesImpassableWallForOneTurn_AndRevertsAtNextPlayerTurn()
        {
            var map = new BattleMap(6, 6);
            var units = new BattleUnitController();
            var player = new BattleUnit(new UnitId(1), Faction.Player, "盾卫", MakeStats(movement: 3), new GridCoord(1, 2));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌军", MakeStats(), new GridCoord(4, 2));
            units.AddUnit(player, map);
            units.AddUnit(enemy, map);

            CardProfile wallCard = StageFCommanderCatalog.CreateRaiseWallCard();
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(3),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 1, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { wallCard }));
            var processor = new BattleCommandProcessor(context);

            // Cannot target occupied enemy tile.
            Assert.That(
                CardTargetQuery.IsValidTarget(context, wallCard, CardPlayTarget.ForTile(enemy.CurGrid), out _),
                Is.False);

            var wallGrid = new GridCoord(2, 2);
            BattleCommandResult wallRes = processor.Execute(
                new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForTile(wallGrid)));
            Assert.That(wallRes.IsSuccess, Is.True);
            Assert.That(map.GetTerrainType(wallGrid), Is.EqualTo(TerrainType.Wall));
            Assert.That(map.GetTerrain(wallGrid).WalkableByFoot, Is.False);
            Assert.That(MovementQuery.TryCalculate(player, map, units, out MovementRange rangeWithWall), Is.True);
            Assert.That(rangeWithWall.CanStopAt(wallGrid), Is.False);

            // Advance through EnemyPhase back to PlayerPhase -> 1-turn wall expires back to Plain.
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            BattleCommandResult nextPlayerTurn = processor.Execute(new EndPhaseCommand());
            Assert.That(nextPlayerTurn.IsSuccess, Is.True);
            Assert.That(map.GetTerrainType(wallGrid), Is.EqualTo(TerrainType.Plain));
            Assert.That(nextPlayerTurn.PhaseTransition.Value.RevertedTerrainGrids, Contains.Item(wallGrid));

            // Rewind restores the wall cleanly.
            Assert.That(processor.TryRewindToBefore(1), Is.True);
            Assert.That(map.GetTerrainType(wallGrid), Is.EqualTo(TerrainType.Wall));
        }

        [Test]
        public void GreenCards_GaleStepGrantsFollowUp_AndVenomCoatingAppliesPoisonOnHit()
        {
            var map = new BattleMap(6, 6);
            var units = new BattleUnitController();
            var archerClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("IronBow", WeaponCategory.Bow, DamageType.Physical, 4, 100, 0, 1, 2);
            var axeClass = new UnitClassProfile("Brigand", WeaponCategory.Axe, 4);
            var axe = new WeaponProfile("IronAxe", WeaponCategory.Axe, DamageType.Physical, 4, 80, 0, 1, 1);

            // Attacker SPD 8 == Defender SPD 8 -> no natural follow-up; after +4 AS (疾风步), 12 - 8 = 4 -> doubles!
            var archer = new BattleUnit(new UnitId(1), Faction.Player, "猎手", 1, archerClass, bow, MakeStats(patk: 6, speed: 8), new GridCoord(1, 2));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "重甲兵", 1, axeClass, axe, MakeStats(maxHp: 40, patk: 6, phyDef: 4, speed: 8, luck: 30), new GridCoord(3, 2));
            units.AddUnit(archer, map);
            units.AddUnit(enemy, map);

            CardProfile galeStep = StageFCommanderCatalog.CreateGaleStepCard();
            CardProfile venomCoating = StageFCommanderCatalog.CreateVenomCoatingCard();

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(7),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 2, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { galeStep, venomCoating }));
            var processor = new BattleCommandProcessor(context);

            CardInstance galeInst = context.Cards.Hand.First(c => c.Profile.CardId == "gale_step");
            CardInstance venomInst = context.Cards.Hand.First(c => c.Profile.CardId == "venom_coating");

            Assert.That(processor.Execute(new PlayCardCommand(galeInst.InstanceId, CardPlayTarget.ForUnit(archer.Id))).IsSuccess, Is.True);
            Assert.That(processor.Execute(new PlayCardCommand(venomInst.InstanceId, CardPlayTarget.ForUnit(archer.Id))).IsSuccess, Is.True);
            Assert.That(archer.AttackSpeed, Is.EqualTo(12));
            Assert.That(archer.HasApplyPoisonOnHit(out _), Is.True);

            // Bow damage per strike = 6 + 4 - 4 = 6; doubled = 12 damage -> enemy 40 -> 28 HP, plus Poisoned(4) applied.
            BattleCommandResult atkRes = processor.Execute(new MoveAndAttackCommand(archer.Id, enemy.Id, archer.CurGrid));
            Assert.That(atkRes.IsSuccess, Is.True);
            Assert.That(atkRes.AttackResult.Value.Strikes.Count, Is.EqualTo(2));
            Assert.That(enemy.CurHP, Is.EqualTo(28));
            Assert.That(enemy.Statuses.Any(s => s.Type == UnitStatusType.Poisoned && s.Value == 4), Is.True);
            Assert.That(archer.HasApplyPoisonOnHit(out _), Is.False); // Consumed on strike

            // EnemyPhase start ticks Poisoned for 4 damage -> 28 -> 24 HP.
            BattleCommandResult enemyTurn = processor.Execute(new EndPhaseCommand());
            Assert.That(enemyTurn.IsSuccess, Is.True);
            Assert.That(enemy.CurHP, Is.EqualTo(24));
            Assert.That(enemyTurn.PhaseTransition.Value.TurnStartStatusEvents.Any(e =>
                e.UnitId == enemy.Id && e.StatusType == UnitStatusType.Poisoned && e.DamageDealt == 4), Is.True);
        }

        [Test]
        public void PurpleCards_HealingLight_AndSanctuaryPrayerSelfDiamond13TilesIncludingCaster()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("FireTome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);

            var mage = new BattleUnit(new UnitId(1), Faction.Player, "法师", 1, mageClass, tome, MakeStats(maxHp: 30), new GridCoord(3, 3));
            var nearAlly = new BattleUnit(new UnitId(2), Faction.Player, "近侧友军", MakeStats(maxHp: 30), new GridCoord(4, 4));
            var farAlly = new BattleUnit(new UnitId(3), Faction.Player, "远端友军", MakeStats(maxHp: 30), new GridCoord(6, 3)); // dist 3 > 2
            var enemy = new BattleUnit(new UnitId(4), Faction.Enemy, "敌军", MakeStats(maxHp: 30), new GridCoord(7, 7));

            mage.ApplyDamage(15);       // 15 / 30
            nearAlly.ApplyDamage(20);   // 10 / 30
            farAlly.ApplyDamage(12);    // 18 / 30

            units.AddUnit(mage, map);
            units.AddUnit(nearAlly, map);
            units.AddUnit(farAlly, map);
            units.AddUnit(enemy, map);

            CardProfile healingLight = StageFCommanderCatalog.CreateHealingLightCard();
            CardProfile sanctuaryPrayer = StageFCommanderCatalog.CreateSanctuaryPrayerCard();

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(9),
                new BattleTurnController(units),
                energy: new BattleEnergyState(new BattleEnergyRules(startingEnergy: 4, maxEnergy: 6, turnStartEnergy: 0, combatGain: 0, killBonusGain: 0)),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 2, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { healingLight, sanctuaryPrayer }));
            var processor = new BattleCommandProcessor(context);

            // Check 13-tile diamond shape + post-move preview ally enumeration includes caster at destination.
            List<GridCoord> diamondTiles = sanctuaryPrayer.AreaShape.ResolveAffectedGrids(map, new GridCoord(3, 3));
            Assert.That(diamondTiles.Count, Is.EqualTo(13));
            List<BattleUnit> projectedAllies = CardTargetQuery.GetAffectedAllyTargetsInShape(context, sanctuaryPrayer, mage, new GridCoord(3, 3));
            Assert.That(projectedAllies, Contains.Item(mage));
            Assert.That(projectedAllies, Contains.Item(nearAlly));
            Assert.That(projectedAllies.Contains(farAlly), Is.False);

            // 治愈之光 heals nearAlly +10 (10 -> 20).
            CardInstance lightInst = context.Cards.Hand.First(c => c.Profile.CardId == "healing_light");
            Assert.That(processor.Execute(new PlayCardCommand(lightInst.InstanceId, CardPlayTarget.ForUnit(nearAlly.Id))).IsSuccess, Is.True);
            Assert.That(nearAlly.CurHP, Is.EqualTo(20));

            // 圣域祷言 heals both caster (15 -> 23) and nearAlly (20 -> 28); farAlly stays 18.
            CardInstance prayerInst = context.Cards.Hand.First(c => c.Profile.CardId == "sanctuary_prayer");
            BattleCommandResult prayerRes = processor.Execute(new PlayCardCommand(prayerInst.InstanceId, CardPlayTarget.ForSelf(mage.Id)));
            Assert.That(prayerRes.IsSuccess, Is.True);
            Assert.That(mage.CurHP, Is.EqualTo(23));
            Assert.That(nearAlly.CurHP, Is.EqualTo(28));
            Assert.That(farAlly.CurHP, Is.EqualTo(18));
        }

        [Test]
        public void HealthBarAndUnitInfoView_DisplayStatusBadgesWithOverflow_AndFormattedStatusSummary()
        {
            var unit = new BattleUnit(new UnitId(1), Faction.Player, "测试角色", MakeStats(maxHp: 30), new GridCoord(1, 1));
            unit.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 5, 1));
            unit.AddStatus(new UnitStatusInstance(UnitStatusType.Rooted, 0, 2, StatusScope.MultiTurn, StatusStackMode.RefreshDuration));
            unit.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 20, 2, StatusScope.MultiTurn));
            unit.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, 4, 2, StatusScope.MultiTurn));
            unit.AddStatus(new UnitStatusInstance(UnitStatusType.NextStrikeDamageBonus, 6, 1, StatusScope.NextStrike));

            var canvasGo = new GameObject("TestCanvas", typeof(RectTransform));
            var barGo = new GameObject("HealthBar", typeof(RectTransform));
            barGo.transform.SetParent(canvasGo.transform, false);
            BattleUnitHealthBarView barView = barGo.AddComponent<BattleUnitHealthBarView>();
            barView.SetHealth(unit.CurHP, unit.BaseStats.MaxHP, unit.Shield);
            barView.SetStatuses(unit.Statuses);

            // Engage HUD model: Shield goes to left StS badge; Rooted & Poison/Dot show compact icons;
            // temporary Strike damage bonus displays Buff up-arrow; non-status passives remain excluded.
            Assert.That(barView.IsRootedIconVisible, Is.True);
            Assert.That(barView.IsPoisonIconVisible, Is.True);
            Assert.That(barView.HasBuffArrow, Is.True);
            Assert.That(barView.HasDebuffArrow, Is.False);
            Assert.That(barView.IsBrokenSlashVisible, Is.False);
            Assert.That(barView.VisibleStatusBadgeCount, Is.EqualTo(3));
            Assert.That(barView.VisibleStatusLabels, Is.EqualTo(new[] { "禁", "毒", "↑" }));

            var infoGo = new GameObject("UnitInfo", typeof(RectTransform), typeof(CanvasGroup));
            infoGo.transform.SetParent(canvasGo.transform, false);
            UnitInfoView infoView = infoGo.AddComponent<UnitInfoView>();
            infoView.Show(unit);

            Assert.That(infoView.StatusSummaryText, Is.Not.Null);
            Assert.That(infoView.StatusSummaryText.text, Does.Contain("禁足(2回合)"));
            Assert.That(infoView.StatusSummaryText.text, Does.Contain("下次攻击+6"));
            Assert.That(infoView.StatusSummaryText.gameObject.activeSelf, Is.True);

            // Clearing statuses hides both cleanly.
            barView.SetStatuses(null);
            Assert.That(barView.VisibleStatusBadgeCount, Is.EqualTo(0));

            Object.DestroyImmediate(canvasGo);
        }

        [Test]
        public void SkillTargetingController_SanctuaryPrayer_EntersSelfDiamondConfirming_AndSubmitsForSelf()
        {
            var map = new BattleMap(7, 7);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("FireTome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);
            var origin = new GridCoord(3, 3);

            var mage = new BattleUnit(new UnitId(1), Faction.Player, "法师", 1, mageClass, tome, MakeStats(), origin);
            var ally = new BattleUnit(new UnitId(2), Faction.Player, "友军", MakeStats(), new GridCoord(4, 3));
            mage.ApplyDamage(10);
            ally.ApplyDamage(10);
            units.AddUnit(mage, map);
            units.AddUnit(ally, map);

            CardProfile prayer = StageFCommanderCatalog.CreateSanctuaryPrayerCard();
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(4),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 1, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { prayer }));

            var targeting = new BattleSkillTargetingController();
            targeting.Bind(context, null, null, null, null);

            Assert.That(targeting.Begin(mage, context.Cards.Hand[0], origin, new List<BattleUnit> { mage, ally }), Is.True);
            Assert.That(targeting.Mode, Is.EqualTo(SkillTargetingMode.SelfDiamondConfirming));
            Assert.That(targeting.CurrentAffectedAllies, Contains.Item(mage));
            Assert.That(targeting.CurrentAffectedAllies, Contains.Item(ally));

            Assert.That(targeting.TrySubmit(out CardPlayTarget readyTarget), Is.True);
            Assert.That(readyTarget.CasterUnitId, Is.EqualTo(mage.Id));
            Assert.That(readyTarget.CasterDestination, Is.EqualTo(origin));
            Assert.That(readyTarget.TargetUnitId.HasValue, Is.False);
        }

        [Test]
        public void CommanderPresets_ContainAllEightCategoryACardsAcrossArcherAndMage()
        {
            BattleLaunchData archerLaunch = StageFCommanderCatalog.CreatePresetLaunchData(BattleCommanderPreset.Archer);
            BattleLaunchData mageLaunch = StageFCommanderCatalog.CreatePresetLaunchData(BattleCommanderPreset.Mage);

            Assert.That(archerLaunch, Is.Not.Null);
            Assert.That(mageLaunch, Is.Not.Null);
            Assert.That(archerLaunch.BattleDeck.Count, Is.EqualTo(10));
            Assert.That(mageLaunch.BattleDeck.Count, Is.EqualTo(10));

            var combinedIds = archerLaunch.BattleDeck
                .Concat(mageLaunch.BattleDeck)
                .Select(c => c.CardId)
                .ToHashSet();

            string[] expectedEightIds =
            {
                "power_strike_buff",
                "earthshatter_hammer",
                "piercing_thrust",
                "raise_wall",
                "gale_step",
                "venom_coating",
                "healing_light",
                "sanctuary_prayer"
            };

            for (int i = 0; i < expectedEightIds.Length; i++)
            {
                Assert.That(combinedIds, Contains.Item(expectedEightIds[i]));
            }
        }

        [Test]
        public void SkillTargetingController_DirectionalAiming_HighlightsOnlyAdjacentRedTilesForEnemyHittingDirections_AndCyclesValidOnly()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();
            var archerClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("IronBow", WeaponCategory.Bow, DamageType.Physical, 4, 90, 0, 2, 2);
            var origin = new GridCoord(4, 4);

            var archer = new BattleUnit(new UnitId(1), Faction.Player, "猎手", 1, archerClass, bow, MakeStats(patk: 8), origin);
            var northEnemy = new BattleUnit(new UnitId(2), Faction.Enemy, "北侧敌军", MakeStats(maxHp: 30), new GridCoord(4, 6));
            var eastEnemy = new BattleUnit(new UnitId(3), Faction.Enemy, "东侧敌军", MakeStats(maxHp: 30), new GridCoord(6, 4));
            units.AddUnit(archer, map);
            units.AddUnit(northEnemy, map);
            units.AddUnit(eastEnemy, map);

            CardProfile volley = StageFCommanderCatalog.CreateVolley1x3Card();
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(6),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 1, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { volley }));

            var targeting = new BattleSkillTargetingController();
            targeting.Bind(context, null, null, null, null);

            Assert.That(targeting.Begin(archer, context.Cards.Hand[0], origin, new List<BattleUnit> { northEnemy, eastEnemy }), Is.True);
            Assert.That(targeting.Mode, Is.EqualTo(SkillTargetingMode.DirectionalAiming));

            // Only North (4,5) and East (5,4) adjacent tiles are marked valid; South (4,3) and West (3,4) are excluded.
            Assert.That(targeting.ValidDirectionAdjacentGrids.Count, Is.EqualTo(2));
            Assert.That(targeting.ValidDirectionAdjacentGrids, Contains.Item(new GridCoord(4, 5)));
            Assert.That(targeting.ValidDirectionAdjacentGrids, Contains.Item(new GridCoord(5, 4)));
            Assert.That(targeting.ValidDirectionAdjacentGrids.Contains(new GridCoord(4, 3)), Is.False);
            Assert.That(targeting.ValidDirectionAdjacentGrids.Contains(new GridCoord(3, 4)), Is.False);

            // Cycle only steps among validDirections (North <-> East), never South or West.
            Assert.That(targeting.HoveredDirection, Is.EqualTo(CardinalDirection.North));
            targeting.Cycle(1);
            Assert.That(targeting.HoveredDirection, Is.EqualTo(CardinalDirection.East));
            targeting.Cycle(1);
            Assert.That(targeting.HoveredDirection, Is.EqualTo(CardinalDirection.North));

            // HandleNavigationStep ignores invalid empty directions (Down -> South).
            targeting.HandleNavigationStep(GridDirection.Down);
            Assert.That(targeting.HoveredDirection, Is.EqualTo(CardinalDirection.North));

            // Hovering empty South quadrant clears affected enemies cleanly.
            targeting.HandleHoverGrid(new GridCoord(4, 1));
            Assert.That(targeting.HoveredDirection, Is.EqualTo(CardinalDirection.South));
            Assert.That(targeting.CurrentAffectedEnemies.Count, Is.EqualTo(0));
            Assert.That(targeting.ValidDirectionAdjacentGrids.Count, Is.EqualTo(2));
        }
    }
}
