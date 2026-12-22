using System.Collections.Generic;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Tests
{
    public class BattleWeaponTriangleAndBreakTests
    {
        private sealed class FixedRollRandom : IBattleRandom
        {
            private readonly Queue<int> rolls;

            public FixedRollRandom(params int[] values)
            {
                rolls = new Queue<int>(values);
            }

            public int RollPercent()
            {
                return rolls.Count > 0 ? rolls.Dequeue() : 0;
            }

            public int NextInt(int maxExclusive) => 0;
            public BattleRandomState CaptureState() => new BattleRandomState(1);
            public void RestoreState(BattleRandomState state) { }
        }

        [TearDown]
        public void TearDown()
        {
            WeaponTriangleResolver.RequireHpDamageForBreak = true;
        }

        private static UnitStats MakeStats(
            int maxHp = 30,
            int patk = 8,
            int phyDef = 4,
            int matk = 8,
            int magicDef = 4,
            int speed = 8,
            int dexterity = 10,
            int luck = 10,
            int movement = 4)
        {
            return UnitStats.Create(
                maxHP: maxHp,
                patk: patk,
                phyDef: phyDef,
                matk: matk,
                magicDef: magicDef,
                speed: speed,
                dexterity: dexterity,
                luck: luck,
                movement: movement);
        }

        private static WeaponProfile MakeWeapon(
            string name,
            WeaponCategory category,
            int might = 5,
            int hit = 80,
            int minRange = 1,
            int maxRange = 1,
            bool reverses = false,
            DamageType damageType = DamageType.Physical)
        {
            return new WeaponProfile(
                name,
                category,
                damageType,
                might: might,
                hit: hit,
                crit: 0,
                minRange: minRange,
                maxRange: maxRange,
                avoid: 0,
                reversesWeaponTriangle: reverses);
        }

        [Test]
        public void ColorTriangle_MapsAllSixWeaponCategories_AndAppliesStandardModifiers()
        {
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.Sword), Is.EqualTo(WeaponTriangleColor.Red));
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.Tome), Is.EqualTo(WeaponTriangleColor.Red));
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.Axe), Is.EqualTo(WeaponTriangleColor.Green));
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.Bow), Is.EqualTo(WeaponTriangleColor.Green));
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.Lance), Is.EqualTo(WeaponTriangleColor.Blue));
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.Crossbow), Is.EqualTo(WeaponTriangleColor.Blue));
            Assert.That(WeaponTriangleResolver.GetColor(WeaponCategory.None), Is.EqualTo(WeaponTriangleColor.None));

            WeaponProfile sword = MakeWeapon("铁剑", WeaponCategory.Sword);
            WeaponProfile tome = MakeWeapon("火球书", WeaponCategory.Tome, damageType: DamageType.Magical);
            WeaponProfile axe = MakeWeapon("铁斧", WeaponCategory.Axe);
            WeaponProfile bow = MakeWeapon("铁弓", WeaponCategory.Bow, minRange: 1, maxRange: 2);
            WeaponProfile lance = MakeWeapon("铁枪", WeaponCategory.Lance);
            WeaponProfile crossbow = MakeWeapon("猎手轻弩", WeaponCategory.Crossbow);

            // Red > Green (Tome vs Bow)
            WeaponTriangleResult tomeVsBow = WeaponTriangleResolver.Evaluate(tome, bow);
            Assert.That(tomeVsBow.AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Advantage));
            Assert.That(tomeVsBow.DefenderOutcome, Is.EqualTo(WeaponTriangleOutcome.Disadvantage));
            Assert.That(tomeVsBow.AttackerDamageDelta, Is.EqualTo(2));
            Assert.That(tomeVsBow.AttackerHitDelta, Is.EqualTo(20));
            Assert.That(tomeVsBow.DefenderDamageDelta, Is.EqualTo(-2));
            Assert.That(tomeVsBow.DefenderHitDelta, Is.EqualTo(-20));
            Assert.That(tomeVsBow.CanBreakDefender, Is.True);

            // Green > Blue (Axe vs Crossbow)
            WeaponTriangleResult axeVsCrossbow = WeaponTriangleResolver.Evaluate(axe, crossbow);
            Assert.That(axeVsCrossbow.AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Advantage));
            Assert.That(axeVsCrossbow.AttackerDamageDelta, Is.EqualTo(2));
            Assert.That(axeVsCrossbow.AttackerHitDelta, Is.EqualTo(20));
            Assert.That(axeVsCrossbow.CanBreakDefender, Is.True);

            // Blue > Red (Crossbow vs Sword)
            WeaponTriangleResult crossbowVsSword = WeaponTriangleResolver.Evaluate(crossbow, sword);
            Assert.That(crossbowVsSword.AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Advantage));
            Assert.That(crossbowVsSword.AttackerDamageDelta, Is.EqualTo(2));
            Assert.That(crossbowVsSword.AttackerHitDelta, Is.EqualTo(20));
            Assert.That(crossbowVsSword.CanBreakDefender, Is.True);

            // Same-color matchups stay Neutral (Sword vs Tome, Axe vs Bow, Lance vs Crossbow)
            Assert.That(WeaponTriangleResolver.Evaluate(sword, tome).AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Neutral));
            Assert.That(WeaponTriangleResolver.Evaluate(axe, bow).AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Neutral));
            Assert.That(WeaponTriangleResolver.Evaluate(lance, crossbow).AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Neutral));
        }

        [Test]
        public void ReaverWeapon_ReversesAndDoublesModifiers_AndCancelsWhenBothSidesReverse()
        {
            WeaponProfile lancereaverSword = MakeWeapon("破枪剑", WeaponCategory.Sword, reverses: true);
            WeaponProfile ironLance = MakeWeapon("铁枪", WeaponCategory.Lance);
            WeaponProfile swordreaverAxe = MakeWeapon("破剑斧", WeaponCategory.Axe, reverses: true);

            // Single-side Reaver flips Red < Blue into Advantage with +4 / +40 vs -4 / -40
            WeaponTriangleResult reaverAdv = WeaponTriangleResolver.Evaluate(lancereaverSword, ironLance);
            Assert.That(reaverAdv.IsReversed, Is.True);
            Assert.That(reaverAdv.AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Advantage));
            Assert.That(reaverAdv.DefenderOutcome, Is.EqualTo(WeaponTriangleOutcome.Disadvantage));
            Assert.That(reaverAdv.AttackerDamageDelta, Is.EqualTo(4));
            Assert.That(reaverAdv.AttackerHitDelta, Is.EqualTo(40));
            Assert.That(reaverAdv.DefenderDamageDelta, Is.EqualTo(-4));
            Assert.That(reaverAdv.DefenderHitDelta, Is.EqualTo(-40));
            Assert.That(reaverAdv.CanBreakDefender, Is.True);

            // Defender holding Swordreaver flips Sword > Axe into Disadvantage for attacker (-4 / -40)
            WeaponProfile normalSword = MakeWeapon("铁剑", WeaponCategory.Sword);
            WeaponTriangleResult defenderReaver = WeaponTriangleResolver.Evaluate(normalSword, swordreaverAxe);
            Assert.That(defenderReaver.IsReversed, Is.True);
            Assert.That(defenderReaver.AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Disadvantage));
            Assert.That(defenderReaver.AttackerDamageDelta, Is.EqualTo(-4));
            Assert.That(defenderReaver.AttackerHitDelta, Is.EqualTo(-40));
            Assert.That(defenderReaver.DefenderDamageDelta, Is.EqualTo(4));
            Assert.That(defenderReaver.DefenderHitDelta, Is.EqualTo(40));
            Assert.That(defenderReaver.CanBreakDefender, Is.False);

            // Double Reaver cancels completely to Neutral (0 / 0, no Break)
            WeaponTriangleResult bothReaver = WeaponTriangleResolver.Evaluate(lancereaverSword, swordreaverAxe);
            Assert.That(bothReaver.IsReversed, Is.False);
            Assert.That(bothReaver.AttackerOutcome, Is.EqualTo(WeaponTriangleOutcome.Neutral));
            Assert.That(bothReaver.AttackerDamageDelta, Is.EqualTo(0));
            Assert.That(bothReaver.AttackerHitDelta, Is.EqualTo(0));
            Assert.That(bothReaver.CanBreakDefender, Is.False);

            // Verify forecast numbers match 2x reversal
            var map = new BattleMap(4, 4);
            var units = new BattleUnitController();
            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 4);
            var lanceClass = new UnitClassProfile("枪兵", WeaponCategory.Lance, 4);
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "勇者", 1, swordClass, lancereaverSword, MakeStats(patk: 8, phyDef: 4, dexterity: 10), new GridCoord(1, 1));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "重枪兵", 1, lanceClass, ironLance, MakeStats(patk: 8, phyDef: 5, dexterity: 10, speed: 6), new GridCoord(2, 1));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var context = new BattleContext(map, units, new FixedRollRandom(0), new BattleTurnController(units));
            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult forecast), Is.True);
            // Attacker: 8 + 5 + 4(Reaver) - 5(Def) = 12 dmg; Hit: (80+10+40) - 6(enemy AS) = 100%
            Assert.That(forecast.AttackerForecast.Damage, Is.EqualTo(12));
            Assert.That(forecast.AttackerForecast.HitChance, Is.EqualTo(100));
            Assert.That(forecast.WillBreakDefender, Is.True);
            Assert.That(forecast.DefenderForecast.CanAttack, Is.False);
            Assert.That(forecast.DefenderCounterFallbackForecast.Damage, Is.EqualTo(5)); // 8+5-4-4 = 5 if missed
            Assert.That(forecast.DefenderCounterFallbackForecast.HitChance, Is.EqualTo(42)); // (80+10-40) - 8 = 42
        }

        [Test]
        public void BreakRule_RespectsShieldToggle_MissCounter_NextCombatClear_TurnStartClear_Immunity_AndRewind()
        {
            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 4);
            var axeClass = new UnitClassProfile("斧兵", WeaponCategory.Axe, 4);
            var bossAxeClass = new UnitClassProfile("重装首领", WeaponCategory.Axe, 4, MovementType.Foot, immuneToBreak: true);
            WeaponProfile sword = MakeWeapon("铁剑", WeaponCategory.Sword, might: 5, hit: 80);
            WeaponProfile axe = MakeWeapon("铁斧", WeaponCategory.Axe, might: 6, hit: 80);

            // 1. Shield absorbs full damage -> RequireHpDamageForBreak = true blocks Break; false allows Break
            {
                var map = new BattleMap(4, 4);
                var units = new BattleUnitController();
                var attacker = new BattleUnit(new UnitId(1), Faction.Player, "剑士A", 1, swordClass, sword, MakeStats(patk: 5, dexterity: 10), new GridCoord(1, 1));
                var ally2 = new BattleUnit(new UnitId(2), Faction.Player, "剑士B", 1, swordClass, sword, MakeStats(patk: 8, dexterity: 10), new GridCoord(2, 2));
                var defender = new BattleUnit(new UnitId(3), Faction.Enemy, "护盾斧兵", 1, axeClass, axe, MakeStats(maxHp: 30, patk: 8, phyDef: 5, dexterity: 10), new GridCoord(2, 1));
                units.AddUnit(attacker, map);
                units.AddUnit(ally2, map);
                units.AddUnit(defender, map);

                // First strike dmg = 5 + 5 + 2 - 5 = 7; give 7 shield so HP damage is 0.
                defender.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 7, remainingTurns: 2, StatusScope.MultiTurn));
                var context = new BattleContext(map, units, new FixedRollRandom(0, 0, 0, 0), new BattleTurnController(units));

                WeaponTriangleResolver.RequireHpDamageForBreak = true;
                Assert.That(CombatForecastQuery.TryCalculate(context, attacker, defender, attacker.CurGrid, out CombatForecastResult blockedForecast), Is.True);
                Assert.That(blockedForecast.WillBreakDefender, Is.False);
                Assert.That(blockedForecast.DefenderForecast.CanAttack, Is.True);

                CombatAttackResult blockedRes = CombatAttackResolver.Resolve(context, attacker, defender, blockedForecast);
                Assert.That(blockedRes.DefenderBroken, Is.False);
                Assert.That(blockedRes.Countered, Is.True);
                Assert.That(defender.IsBroken, Is.False);

                // Toggle OFF RequireHpDamageForBreak -> shield hit still Breaks!
                WeaponTriangleResolver.RequireHpDamageForBreak = false;
                defender.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 10, remainingTurns: 2, StatusScope.MultiTurn));
                Assert.That(CombatForecastQuery.TryCalculate(context, ally2, defender, ally2.CurGrid, out CombatForecastResult forcedForecast), Is.True);
                Assert.That(forcedForecast.WillBreakDefender, Is.True);

                CombatAttackResult forcedRes = CombatAttackResolver.Resolve(context, ally2, defender, forcedForecast);
                Assert.That(forcedRes.DefenderBroken, Is.True);
                Assert.That(forcedRes.Countered, Is.False);
                Assert.That(defender.IsBroken, Is.True);
                WeaponTriangleResolver.RequireHpDamageForBreak = true;
            }

            // 2. Miss on first strike -> Defender does NOT Break and still counters via fallback forecast
            {
                var map = new BattleMap(4, 4);
                var units = new BattleUnitController();
                var attacker = new BattleUnit(new UnitId(1), Faction.Player, "剑士", 1, swordClass, MakeWeapon("低命中剑", WeaponCategory.Sword, might: 5, hit: 50), MakeStats(patk: 8, dexterity: 0), new GridCoord(1, 1));
                var defender = new BattleUnit(new UnitId(2), Faction.Enemy, "斧兵", 1, axeClass, axe, MakeStats(maxHp: 30, patk: 8, phyDef: 4, dexterity: 10), new GridCoord(2, 1));
                units.AddUnit(attacker, map);
                units.AddUnit(defender, map);

                // Roll 95 -> attacker misses (<70 fails), then defender hits (<70 succeeds: 10)
                var context = new BattleContext(map, units, new FixedRollRandom(95, 10, 50), new BattleTurnController(units));
                Assert.That(CombatForecastQuery.TryCalculate(context, attacker, defender, attacker.CurGrid, out CombatForecastResult forecast), Is.True);
                Assert.That(forecast.WillBreakDefender, Is.True);
                CombatAttackResult missResult = CombatAttackResolver.Resolve(context, attacker, defender, forecast);
                Assert.That(missResult.AttackerHit, Is.False);
                Assert.That(missResult.DefenderBroken, Is.False);
                Assert.That(missResult.Countered, Is.True);
                Assert.That(missResult.DefenderHit, Is.True);
                Assert.That(defender.IsBroken, Is.False);
            }

            // 3. Broken persists into next combat (blocks counter) & clears at END of next combat, plus Rewind & TurnStart clear & Immunity
            {
                var map = new BattleMap(5, 5);
                var units = new BattleUnitController();
                var sword1 = new BattleUnit(new UnitId(1), Faction.Player, "剑士1", 1, swordClass, sword, MakeStats(patk: 8, speed: 8), new GridCoord(1, 1));
                var sword2 = new BattleUnit(new UnitId(2), Faction.Player, "剑士2", 1, swordClass, sword, MakeStats(patk: 8, speed: 8), new GridCoord(2, 2));
                var allyAxe = new BattleUnit(new UnitId(3), Faction.Player, "友军斧", 1, axeClass, axe, MakeStats(patk: 6, speed: 8), new GridCoord(3, 1));
                var target = new BattleUnit(new UnitId(4), Faction.Enemy, "普通斧兵", 1, axeClass, axe, MakeStats(maxHp: 40, patk: 8, phyDef: 4, speed: 8), new GridCoord(2, 1));
                var boss = new BattleUnit(new UnitId(5), Faction.Enemy, "免疫首领", 1, bossAxeClass, axe, MakeStats(maxHp: 40, patk: 8, phyDef: 4, speed: 8), new GridCoord(0, 1));
                units.AddUnit(sword1, map);
                units.AddUnit(sword2, map);
                units.AddUnit(allyAxe, map);
                units.AddUnit(target, map);
                units.AddUnit(boss, map);

                var context = new BattleContext(map, units, new FixedRollRandom(0, 0, 0, 0, 0, 0, 0, 0), new BattleTurnController(units));
                var processor = new BattleCommandProcessor(context);

                // sword1 attacks boss (ImmuneToBreak) -> boss takes +2 dmg (8+5+2-4=11 -> 29 HP) and still counters!
                Assert.That(CombatForecastQuery.TryCalculate(context, sword1, boss, sword1.CurGrid, out CombatForecastResult bossForecast), Is.True);
                Assert.That(bossForecast.WillBreakDefender, Is.False);
                Assert.That(bossForecast.DefenderForecast.CanAttack, Is.True);
                BattleCommandResult bossRes = processor.Execute(new MoveAndAttackCommand(sword1.Id, boss.Id, new GridCoord(1, 1)));
                Assert.That(bossRes.AttackResult.Value.DefenderBroken, Is.False);
                Assert.That(bossRes.AttackResult.Value.Countered, Is.True);
                Assert.That(boss.IsBroken, Is.False);
                Assert.That(boss.CurHP, Is.EqualTo(29));

                // Rewind sword1's attack cleanly so sword1 can attack `target`
                Assert.That(processor.TryRewindToBefore(0), Is.True);
                Assert.That(boss.CurHP, Is.EqualTo(40));
                Assert.That(sword1.HasActed, Is.False);

                // sword1 breaks `target` (Sword > Axe)
                BattleCommandResult breakRes = processor.Execute(new MoveAndAttackCommand(sword1.Id, target.Id, sword1.CurGrid));
                Assert.That(breakRes.AttackResult.Value.DefenderBroken, Is.True);
                Assert.That(breakRes.AttackResult.Value.Countered, Is.False);
                Assert.That(target.IsBroken, Is.True);

                // Rewind removes Broken, then re-execute to proceed
                Assert.That(processor.TryRewindToBefore(0), Is.True);
                Assert.That(target.IsBroken, Is.False);
                Assert.That(processor.Execute(new MoveAndAttackCommand(sword1.Id, target.Id, sword1.CurGrid)).IsSuccess, Is.True);
                Assert.That(target.IsBroken, Is.True);

                // 2nd combat in same turn (`allyAxe` attacks Broken `target`): forecast shows DefenderAlreadyBroken & CanAttack=false,
                // target does not counter, and Broken clears at END of 2nd combat!
                Assert.That(CombatForecastQuery.TryCalculate(context, allyAxe, target, allyAxe.CurGrid, out CombatForecastResult secondForecast), Is.True);
                Assert.That(secondForecast.DefenderAlreadyBroken, Is.True);
                Assert.That(secondForecast.DefenderForecast.CanAttack, Is.False);

                BattleCommandResult secondRes = processor.Execute(new MoveAndAttackCommand(allyAxe.Id, target.Id, allyAxe.CurGrid));
                Assert.That(secondRes.AttackResult.Value.Countered, Is.False);
                Assert.That(target.IsBroken, Is.False);

                // Re-apply Break via sword2, then EndPhase -> Enemy Turn start clears Broken automatically!
                BattleCommandResult breakAgain = processor.Execute(new MoveAndAttackCommand(sword2.Id, target.Id, sword2.CurGrid));
                Assert.That(breakAgain.AttackResult.Value.DefenderBroken, Is.True);
                Assert.That(target.IsBroken, Is.True);

                Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
                Assert.That(context.Turns.CurrentPhase, Is.EqualTo(BattlePhase.EnemyPhase));
                Assert.That(target.IsBroken, Is.False);
            }
        }

        [Test]
        public void EnemyAi_EvaluatesAllInventoryWeapons_AndSwitchesToBreakOrReaverSlot()
        {
            var map = new BattleMap(4, 4);
            var units = new BattleUnitController();
            var multiClass = new UnitClassProfile("将领", WeaponCategory.Sword | WeaponCategory.Axe, 4);
            var lanceClass = new UnitClassProfile("圣骑士", WeaponCategory.Lance, 4);

            WeaponProfile ironSword = MakeWeapon("铁剑", WeaponCategory.Sword, might: 5, hit: 85);
            WeaponProfile lancereaver = MakeWeapon("破枪剑", WeaponCategory.Sword, might: 5, hit: 85, reverses: true);
            WeaponProfile ironLance = MakeWeapon("铁枪", WeaponCategory.Lance, might: 5, hit: 85);

            var enemy = new BattleUnit(
                new UnitId(1),
                Faction.Enemy,
                "敌方将领",
                1,
                multiClass,
                ironSword,
                MakeStats(maxHp: 30, patk: 8, phyDef: 4, dexterity: 10),
                new GridCoord(1, 1),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(ironSword),
                    InventoryItemEntry.FromWeapon(lancereaver)
                });
            var player = new BattleUnit(
                new UnitId(2),
                Faction.Player,
                "枪骑士",
                1,
                lanceClass,
                ironLance,
                MakeStats(maxHp: 30, patk: 8, phyDef: 4, dexterity: 10),
                new GridCoord(2, 1));

            units.AddUnit(enemy, map);
            units.AddUnit(player, map);

            var context = new BattleContext(map, units, new FixedRollRandom(0, 0, 0, 0), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True); // Switch to Enemy Phase

            var ai = new AggressiveEnemyActionProvider();
            Assert.That(ai.TryPlan(context, enemy, out EnemyActionPlan plan), Is.True);
            Assert.That(plan.ActionType, Is.EqualTo(EnemyActionType.Attack));
            Assert.That(plan.EquipWeaponSlotIndex, Is.EqualTo(1));

            BattleCommandResult exec = processor.Execute(
                new MoveAndAttackCommand(enemy.Id, player.Id, plan.Destination, plan.EquipWeaponSlotIndex));
            Assert.That(exec.IsSuccess, Is.True);
            Assert.That(enemy.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(enemy.EquippedWeapon.DisplayName, Is.EqualTo("破枪剑"));
            Assert.That(exec.AttackResult.Value.DefenderBroken, Is.True);
            Assert.That(exec.AttackResult.Value.Countered, Is.False);
            Assert.That(player.IsBroken, Is.True);
        }

        [Test]
        public void PresentationFeedback_DisplaysTriangleAndBreakInForecast_HealthBarBadge_AndUnitInfoSummary()
        {
            var root = new GameObject("ForecastTriangleTest", typeof(RectTransform), typeof(CanvasGroup));
            var ourPanel = new GameObject("OurBattleInfo", typeof(RectTransform));
            ourPanel.transform.SetParent(root.transform, false);
            var targetPanel = new GameObject("TargetBattleInfo", typeof(RectTransform));
            targetPanel.transform.SetParent(root.transform, false);

            TMP_Text pName = CreateTmpText(ourPanel.transform, "UnitName");
            TMP_Text pWeapon = CreateTmpText(ourPanel.transform, "WeaponName");
            TMP_Text pHp = CreateTmpText(ourPanel.transform, "LeftHP");
            TMP_Text pAtk = CreateTmpText(ourPanel.transform, "AtkText");
            TMP_Text pHit = CreateTmpText(ourPanel.transform, "HitText");
            Slider pSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            pSlider.transform.SetParent(ourPanel.transform, false);

            TMP_Text eName = CreateTmpText(targetPanel.transform, "UnitName");
            TMP_Text eWeapon = CreateTmpText(targetPanel.transform, "WeaponName");
            TMP_Text eHp = CreateTmpText(targetPanel.transform, "LeftHP");
            TMP_Text eAtk = CreateTmpText(targetPanel.transform, "AtkText");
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

            var swordClass = new UnitClassProfile("剑圣", WeaponCategory.Sword, 5);
            var axeClass = new UnitClassProfile("斧兵", WeaponCategory.Axe, 4);
            WeaponProfile sword = MakeWeapon("铁剑", WeaponCategory.Sword);
            WeaponProfile reaverAxe = MakeWeapon("破剑斧", WeaponCategory.Axe, reverses: true);
            WeaponProfile normalAxe = MakeWeapon("铁斧", WeaponCategory.Axe);

            var player = new BattleUnit(new UnitId(1), Faction.Player, "剑圣", 1, swordClass, sword, MakeStats(), new GridCoord(0, 0));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "斧兵", 1, axeClass, normalAxe, MakeStats(), new GridCoord(1, 0));

            // 1. Standard Advantage + BREAK!
            var map = new BattleMap(4, 4);
            var units = new BattleUnitController();
            units.AddUnit(player, map);
            units.AddUnit(enemy, map);
            var context = new BattleContext(map, units, new FixedRollRandom(0), new BattleTurnController(units));

            Assert.That(CombatForecastQuery.TryCalculate(context, player, enemy, player.CurGrid, out CombatForecastResult advForecast), Is.True);
            view.Show(advForecast, player, enemy);
            Assert.That(pWeapon.text, Does.Contain("铁剑"));
            Assert.That(pWeapon.text, Does.Contain("▲"));
            Assert.That(eWeapon.text, Does.Contain("▼"));
            Assert.That(eWeapon.text, Does.Contain("BREAK!"));
            Assert.That(eAtk.text, Is.EqualTo("--"));

            // 2. Reaver 2x Disadvantage (▼▼ for player, ▲▲ for enemy)
            var reaverEnemy = new BattleUnit(new UnitId(3), Faction.Enemy, "破剑斧兵", 1, axeClass, reaverAxe, MakeStats(), new GridCoord(0, 1));
            units.AddUnit(reaverEnemy, map);
            Assert.That(CombatForecastQuery.TryCalculate(context, player, reaverEnemy, player.CurGrid, out CombatForecastResult revForecast), Is.True);
            view.Show(revForecast, player, reaverEnemy);
            Assert.That(pWeapon.text, Does.Contain("▼▼"));
            Assert.That(eWeapon.text, Does.Contain("▲▲"));

            // 3. HealthBar badge + UnitInfoView summary for Broken status
            enemy.AddStatus(new UnitStatusInstance(UnitStatusType.Broken, 1, remainingTurns: 1, StatusScope.FullTurn));
            Assert.That(CombatForecastQuery.TryCalculate(context, player, enemy, player.CurGrid, out CombatForecastResult brokenForecast), Is.True);
            view.Show(brokenForecast, player, enemy);
            Assert.That(eWeapon.text, Does.Contain("破防中"));

            var barGo = new GameObject("HealthBar", typeof(RectTransform));
            barGo.transform.SetParent(root.transform, false);
            BattleUnitHealthBarView barView = barGo.AddComponent<BattleUnitHealthBarView>();
            barView.SetHealth(enemy.CurHP, enemy.BaseStats.MaxHP, enemy.Shield);
            barView.SetStatuses(enemy.Statuses);
            Assert.That(barView.IsBrokenSlashVisible, Is.True);
            Assert.That(barView.VisibleStatusLabels, Is.EqualTo(new[] { "破" }));

            var infoGo = new GameObject("UnitInfo", typeof(RectTransform), typeof(CanvasGroup));
            infoGo.transform.SetParent(root.transform, false);
            UnitInfoView infoView = infoGo.AddComponent<UnitInfoView>();
            infoView.Show(enemy);
            Assert.That(infoView.StatusSummaryText.text, Does.Contain("破防(无法反击)"));

            Object.DestroyImmediate(root);
        }

        private static TMP_Text CreateTmpText(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            return go.GetComponent<TextMeshProUGUI>();
        }
    }
}
