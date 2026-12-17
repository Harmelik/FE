using System.Collections.Generic;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;

namespace FE.Tests
{
    public class BattleQuickEngageAndWeaponSwitchTests
    {
        private static UnitStats MakeStats(
            int maxHp = 30,
            int patk = 10,
            int phyDef = 3,
            int matk = 10,
            int magicDef = 3,
            int speed = 8,
            int dexterity = 20,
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
        public void FullInventory_AttackRangeQueryAndEnemyThreatQuery_UnionAllEquippableWeaponsAndIgnoreWrongCategory()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var swordClass = new UnitClassProfile("Swordmaster", WeaponCategory.Sword, 3);
            var ironSword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 5, 95, 0, 1, 1);
            var stormBlade = new WeaponProfile("StormBlade", WeaponCategory.Sword, DamageType.Physical, 4, 90, 0, 2, 2);
            var unequippableBow = new WeaponProfile("LongBow", WeaponCategory.Bow, DamageType.Physical, 5, 85, 0, 3, 4);

            var enemy = new BattleUnit(
                new UnitId(1),
                Faction.Enemy,
                "敌方剑圣",
                1,
                swordClass,
                ironSword,
                MakeStats(movement: 2),
                new GridCoord(0, 0),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(ironSword),
                    InventoryItemEntry.FromWeapon(stormBlade),
                    InventoryItemEntry.FromWeapon(unequippableBow)
                });
            units.AddUnit(enemy, map);

            // Exact range from (0,0) covers dist 1 (ironSword) and dist 2 (stormBlade), NOT dist 3 (unequippable bow).
            HashSet<GridCoord> exactRange = AttackRangeQuery.TryCalculateAttackRangesByGrid(enemy, map, new GridCoord(0, 0));
            Assert.That(exactRange, Contains.Item(new GridCoord(1, 0)));
            Assert.That(exactRange, Contains.Item(new GridCoord(2, 0)));
            Assert.That(exactRange.Contains(new GridCoord(3, 0)), Is.False);

            // With single-weapon mode explicit flag false, dist 2 is not included.
            HashSet<GridCoord> equippedOnlyRange = AttackRangeQuery.TryCalculateAttackRangesByGrid(
                enemy,
                map,
                new GridCoord(0, 0),
                useAllEquippableWeapons: false);
            Assert.That(equippedOnlyRange.Contains(new GridCoord(2, 0)), Is.False);

            // Enemy with movement 2 + 2-range StormBlade threatens (4, 0) even while holding 1-range IronSword.
            var context = new BattleContext(map, units, new SeededBattleRandom(1), new BattleTurnController(units));
            IReadOnlyList<EnemyThreatSource> threatAt4 = EnemyThreatQuery.GetThreatSources(context, new GridCoord(4, 0));
            Assert.That(threatAt4.Count, Is.EqualTo(1));
            Assert.That(threatAt4[0].AttackPosition, Is.EqualTo(new GridCoord(2, 0)));

            // Unequippable dist 3-4 bow does NOT project threat at (6, 0).
            IReadOnlyList<EnemyThreatSource> threatAt6 = EnemyThreatQuery.GetThreatSources(context, new GridCoord(6, 0));
            Assert.That(threatAt6.Count, Is.EqualTo(0));
        }

        [Test]
        public void QuickEngageQuery_WeaponRoute_PicksFarthestDistanceAndLongestWeapon_WithStayCostAndTerrainTieBreaks()
        {
            var map = new BattleMap(9, 9);
            map.SetTerrain(new GridCoord(2, 5), TerrainType.Forest);

            var units = new BattleUnitController();
            var swordClass = new UnitClassProfile("Hero", WeaponCategory.Sword, 4);
            var shortSword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 6, 95, 0, 1, 1);
            var javelinSword = new WeaponProfile("LightBrand", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 2);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "主角",
                1,
                swordClass,
                shortSword,
                MakeStats(movement: 3),
                new GridCoord(1, 4),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(shortSword),
                    InventoryItemEntry.FromWeapon(javelinSword)
                });
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌军", MakeStats(), new GridCoord(4, 4));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var context = new BattleContext(map, units, new SeededBattleRandom(2), new BattleTurnController(units));
            Assert.That(MovementQuery.TryCalculate(hero, map, units, out MovementRange movement), Is.True);

            // Distance from (1,4) to (4,4) is 3 -> must move. Farthest attack distance is 2 (javelinSword in slot 1).
            // Candidate distance-2 tiles include (2,4) [Plain, moveCost 1], (2,5) [Forest, moveCost 3], etc.
            // Fewer steps wins before terrain, so (2,4) wins at dist=2, slot=1.
            Assert.That(
                QuickEngageQuery.TryPlanQuickEngage(context, hero, enemy, movement, stagedSkillCard: null, out QuickEngagePlan plan),
                Is.True);
            Assert.That(plan.Kind, Is.EqualTo(QuickEngageKind.WeaponAttack));
            Assert.That(plan.Destination, Is.EqualTo(new GridCoord(2, 4)));
            Assert.That(plan.WeaponSlotIndex, Is.EqualTo(1));

            // Now move hero to (2, 4) -> already at max distance 2 -> tie-break prefers staying in place at (2, 4).
            new BattleCommandProcessor(context).Execute(new MoveAndWaitCommand(hero.Id, new GridCoord(2, 4)));
            hero.ResetActionState();
            Assert.That(MovementQuery.TryCalculate(hero, map, units, out MovementRange stayMovement), Is.True);
            Assert.That(
                QuickEngageQuery.TryPlanQuickEngage(context, hero, enemy, stayMovement, stagedSkillCard: null, out QuickEngagePlan stayPlan),
                Is.True);
            Assert.That(stayPlan.Destination, Is.EqualTo(new GridCoord(2, 4)));

            // Compare equal moveCost=1 Plain vs EmpowermentArray at same distance -> EmpowermentArray wins on terrain bonus!
            var map4 = new BattleMap(7, 7);
            map4.SetOverlay(new GridCoord(2, 3), TileOverlayType.EmpowermentArray, Faction.Player, 2);
            var units4 = new BattleUnitController();
            var empHero = new BattleUnit(new UnitId(1), Faction.Player, "主角", 1, swordClass, shortSword, MakeStats(movement: 3), new GridCoord(2, 2));
            var empEnemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌军", MakeStats(), new GridCoord(3, 3));
            units4.AddUnit(empHero, map4);
            units4.AddUnit(empEnemy, map4);
            var ctx4 = new BattleContext(map4, units4, new SeededBattleRandom(3), new BattleTurnController(units4));
            Assert.That(MovementQuery.TryCalculate(empHero, map4, units4, out MovementRange move4), Is.True);
            Assert.That(QuickEngageQuery.TryPlanQuickEngage(ctx4, empHero, empEnemy, move4, null, out QuickEngagePlan terrainPlan), Is.True);
            // Both (2,3) [EmpowermentArray, cost 1, dist 1] and (3,2) [Plain, cost 1, dist 1] tie on distance and cost -> EmpowermentArray wins!
            Assert.That(terrainPlan.Destination, Is.EqualTo(new GridCoord(2, 3)));
        }

        [Test]
        public void QuickEngageQuery_PrefersStagedOffensiveSkill_AndFallsBackToWeaponForHealingOrOutOfRangeSkill()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var shortTome = new WeaponProfile("FireTome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);
            var longTome = new WeaponProfile("LongTome", WeaponCategory.Tome, DamageType.Magical, 3, 90, 0, 1, 3);

            var mage = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "法师",
                1,
                mageClass,
                shortTome,
                MakeStats(matk: 10, movement: 2),
                new GridCoord(1, 4),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(shortTome),
                    InventoryItemEntry.FromWeapon(longTome)
                });
            // Enemy at (5,4) is distance 4 from (1,4): mage can move +2 to (3,4), or move +1 to (2,4) for 3-range Arcane Bolt!
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌军", MakeStats(maxHp: 30), new GridCoord(5, 4));
            units.AddUnit(mage, map);
            units.AddUnit(enemy, map);

            CardProfile arcaneBolt = StageFCommanderCatalog.CreatePurpleArcaneBoltCard();
            CardProfile sanctuaryPrayer = StageFCommanderCatalog.CreateSanctuaryPrayerCard();
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(4),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { arcaneBolt, sanctuaryPrayer }));

            Assert.That(MovementQuery.TryCalculate(mage, map, units, out MovementRange movement), Is.True);

            // Staged Arcane Bolt (maxRange 3): stops at (2,4) at distance 3 from (5,4)!
            Assert.That(
                QuickEngageQuery.TryPlanQuickEngage(context, mage, enemy, movement, arcaneBolt, out QuickEngagePlan boltPlan),
                Is.True);
            Assert.That(boltPlan.Kind, Is.EqualTo(QuickEngageKind.StagedCardSkill));
            Assert.That(boltPlan.Destination, Is.EqualTo(new GridCoord(2, 4)));

            // Staged ally-healing Sanctuary Prayer falls back cleanly to LongTome weapon attack from (2,4).
            Assert.That(
                QuickEngageQuery.TryPlanQuickEngage(context, mage, enemy, movement, sanctuaryPrayer, out QuickEngagePlan healFallbackPlan),
                Is.True);
            Assert.That(healFallbackPlan.Kind, Is.EqualTo(QuickEngageKind.WeaponAttack));
            Assert.That(healFallbackPlan.WeaponSlotIndex, Is.EqualTo(1));

            // Staged directional Volley1x3 for an Archer (East direction auto-locked)
            var units2 = new BattleUnitController();
            var archerClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("IronBow", WeaponCategory.Bow, DamageType.Physical, 4, 90, 0, 2, 2);
            var archer = new BattleUnit(new UnitId(10), Faction.Player, "猎手", 1, archerClass, bow, MakeStats(movement: 3), new GridCoord(1, 4));
            var flyEnemy = new BattleUnit(new UnitId(11), Faction.Enemy, "敌军", MakeStats(), new GridCoord(4, 4));
            units2.AddUnit(archer, map);
            units2.AddUnit(flyEnemy, map);
            CardProfile volley = StageFCommanderCatalog.CreateVolley1x3Card();
            var ctx2 = new BattleContext(
                map,
                units2,
                new SeededBattleRandom(5),
                new BattleTurnController(units2),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { volley }));
            Assert.That(MovementQuery.TryCalculate(archer, map, units2, out MovementRange archerMove), Is.True);

            Assert.That(
                QuickEngageQuery.TryPlanQuickEngage(ctx2, archer, flyEnemy, archerMove, volley, out QuickEngagePlan volleyPlan),
                Is.True);
            // (2,3) hits (4,4) at Manhattan distance 3 via East Volley corner offset (2,+1), strictly farther than (2,4) dist 2!
            Assert.That(volleyPlan.Kind, Is.EqualTo(QuickEngageKind.StagedCardSkill));
            Assert.That(volleyPlan.Destination, Is.EqualTo(new GridCoord(2, 3)));
            Assert.That(volleyPlan.SkillDirection, Is.EqualTo(CardinalDirection.East));

            // Test BattleSkillTargetingController with prelocked direction jumps straight to DirectionalConfirming!
            var targeting = new BattleSkillTargetingController();
            targeting.Bind(ctx2, null, null, null, null);
            Assert.That(
                targeting.Begin(
                    archer,
                    ctx2.Cards.Hand[0],
                    volleyPlan.Destination,
                    new List<BattleUnit> { flyEnemy },
                    preselectedTarget: flyEnemy,
                    prelockedDirection: volleyPlan.SkillDirection),
                Is.True);
            Assert.That(targeting.Mode, Is.EqualTo(SkillTargetingMode.DirectionalConfirming));
            Assert.That(targeting.LockedDirection, Is.EqualTo(CardinalDirection.East));
            Assert.That(targeting.PrimaryTarget, Is.SameAs(flyEnemy));

            // Stepping back returns to DirectionalAiming cleanly.
            Assert.That(targeting.CancelStep(), Is.False);
            Assert.That(targeting.Mode, Is.EqualTo(SkillTargetingMode.DirectionalAiming));
        }

        [Test]
        public void AutoWeaponSwitch_AndRewind_EquipFirstMatchingSlotForTwoRangeAttack_AndRestoreOneRangeSlotOnRewind()
        {
            var map = new BattleMap(6, 6);
            var units = new BattleUnitController();
            var heroClass = new UnitClassProfile("Hero", WeaponCategory.Sword, 4);
            var range1Sword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 5, 100, 0, 1, 1);
            var range2SwordA = new WeaponProfile("StormSwordA", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 2, 2);
            var range2SwordB = new WeaponProfile("StormSwordB", WeaponCategory.Sword, DamageType.Physical, 6, 100, 0, 2, 2);

            // Equipped slot 0 is 1-range; slots 1 and 2 are both 2-range.
            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑士",
                1,
                heroClass,
                range1Sword,
                MakeStats(movement: 3, dexterity: 100),
                new GridCoord(0, 2),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(range1Sword),
                    InventoryItemEntry.FromWeapon(range2SwordA),
                    InventoryItemEntry.FromWeapon(range2SwordB)
                });
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌兵", MakeStats(maxHp: 30, phyDef: 2, speed: 5), new GridCoord(3, 2));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var context = new BattleContext(map, units, new SeededBattleRandom(8), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);

            // At destination (1, 2), distance to enemy (3, 2) is 2.
            var destination = new GridCoord(1, 2);
            List<int> matchingSlots = hero.GetEquippableWeaponSlotsForDistance(2);
            Assert.That(matchingSlots, Is.EqualTo(new[] { 1, 2 }));

            // First matching slot in inventory is slot 1 (StormSwordA).
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(0));
            Assert.That(hero.TryEquipWeaponAt(matchingSlots[0]), Is.True);
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(1));

            // Reset preMoveSlot back to 0 and commit MoveAndAttackCommand with equipWeaponSlotIndex = 1.
            hero.TryEquipWeaponAt(0);
            BattleCommandResult result = processor.Execute(
                new MoveAndAttackCommand(hero.Id, enemy.Id, destination, equipWeaponSlotIndex: matchingSlots[0]));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(hero.CurGrid, Is.EqualTo(destination));

            // Rewind restores both pre-move position AND original 1-range equipped slot 0.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(0));
            Assert.That(hero.CurGrid, Is.EqualTo(new GridCoord(0, 2)));
        }
    }
}
