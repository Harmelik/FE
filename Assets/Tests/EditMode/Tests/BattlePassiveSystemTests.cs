using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using FE.Core.Config;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattlePassiveSystemTests
    {
        private sealed class FixedSequenceRandom : IBattleRandom
        {
            private readonly Queue<int> percentRolls;

            public FixedSequenceRandom(params int[] rolls)
            {
                percentRolls = new Queue<int>(rolls);
            }

            public int RollPercent() => percentRolls.Count > 0 ? percentRolls.Dequeue() : 50;
            public int NextInt(int maxExclusive) => 0;
            public BattleRandomState CaptureState() => new BattleRandomState(1);
            public void RestoreState(BattleRandomState state) { }
        }

        [SetUp]
        public void SetUp()
        {
            BattleConfigLoader.EnsureLoaded();
        }

        [TearDown]
        public void TearDown()
        {
            Config.Clear();
        }

        [Test]
        public void CounterStore_TurnReset_MageDiscount_AndRewind_WorkEndToEnd()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var energy = new BattleEnergyState(new BattleEnergyRules(startingEnergy: 5, maxEnergy: 6, turnStartEnergy: 0, combatGain: 1, killBonusGain: 1));
            CardProfile purpleSkill = StageFCommanderCatalog.CreatePurpleArcaneBoltCard();
            var cards = new BattleCardController(
                new BattleCardRules(openingHandSize: 2, turnStartDrawCount: 0, maxHandSize: 6, discardHandAtTurnEnd: false),
                new[] { purpleSkill, purpleSkill });

            var mageClass = new UnitClassProfile("法师", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("火球", WeaponCategory.Tome, DamageType.Magical, 5, 90, 0, 1, 2);
            var caster = new BattleUnit(new UnitId(1), Faction.Player, "主角法师", 1, mageClass, tome, MakeStats(maxHp: 25, mAtk: 10), new GridCoord(2, 2), isCommander: true);
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "靶子", 1, mageClass, tome, MakeStats(maxHp: 25, mAtk: 5), new GridCoord(2, 4));
            units.AddUnit(caster, map);
            units.AddUnit(enemy, map);

            var rules = new BattleRulePipeline();
            rules.Register(new MageFirstPurpleDiscountPassive());

            var context = new BattleContext(map, units, new FixedSequenceRandom(0), turns, energy: energy, cards: cards, rules: rules);
            var processor = new BattleCommandProcessor(context);

            Assert.AreEqual(1, context.Rules.GetEffectiveEnergyCost(context, purpleSkill));
            CardInstance firstCard = context.Cards.Hand[0];
            CardInstance secondCard = context.Cards.Hand[1];

            BattleCommandResult res1 = processor.Execute(new PlayCardCommand(firstCard.InstanceId, CardPlayTarget.ForUnit(enemy.Id, caster.Id)));
            Assert.IsTrue(res1.IsSuccess);
            Assert.AreEqual(1, context.Counters.GetTurn(BattleCounterStore.CardPlayedTotalKey));
            Assert.AreEqual(1, context.Counters.GetTurn(BattleCounterStore.CardPlayedColorModeKey(CardColor.Purple, CardCastMode.UnitSkill)));
            Assert.AreEqual(2, context.Rules.GetEffectiveEnergyCost(context, secondCard.Profile));

            // End player phase + end enemy phase -> next player phase resets turn counters cleanly
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.AreEqual(0, context.Counters.GetTurn(BattleCounterStore.CardPlayedTotalKey));
            Assert.AreEqual(1, context.Rules.GetEffectiveEnergyCost(context, secondCard.Profile));

            // Rewind back to turn 1 before first card play restores counter state cleanly
            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.AreEqual(0, context.Counters.GetTurn(BattleCounterStore.CardPlayedTotalKey));
            Assert.AreEqual(1, context.Rules.GetEffectiveEnergyCost(context, firstCard.Profile));
        }

        [Test]
        public void StaticAndMovementPassives_ImmuneToBreak_PreventAllFollowUp_AndTerrainMoveCostDelta()
        {
            var map = new BattleMap(8, 8);
            map.SetTerrain(new GridCoord(3, 2), TerrainType.Forest);

            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var context = new BattleContext(map, units, new FixedSequenceRandom(0, 0), turns);

            var armorClass = new UnitClassProfile("重甲", WeaponCategory.Lance, 4, classPassiveIds: new[] { 1 }); // 1 不动如山
            var cavalierClass = new UnitClassProfile("骑兵", WeaponCategory.Sword, 4, classPassiveIds: new[] { 4 }); // 4 疾驱
            var lance = new WeaponProfile("铁枪", WeaponCategory.Lance, DamageType.Physical, 5, 90, 0, 1, 1);
            var axe = new WeaponProfile("铁斧", WeaponCategory.Axe, DamageType.Physical, 6, 90, 0, 1, 1);
            var sword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);

            var knight = new BattleUnit(new UnitId(1), Faction.Player, "重甲", 1, armorClass, lance, MakeStats(maxHp: 30, phyDef: 5, speed: 3), new GridCoord(2, 2), equippedPassiveIds: new[] { 34 }); // 34 守备队形
            var rider = new BattleUnit(new UnitId(2), Faction.Player, "疾驱骑", 1, cavalierClass, sword, MakeStats(maxHp: 25, speed: 15), new GridCoord(4, 2));
            var enemyAxe = new BattleUnit(new UnitId(3), Faction.Enemy, "斧兵", 1, new UnitClassProfile("斧手", WeaponCategory.Axe, 4), axe, MakeStats(maxHp: 30, pAtk: 12, speed: 15), new GridCoord(2, 3));

            units.AddUnit(knight, map);
            units.AddUnit(rider, map);
            units.AddUnit(enemyAxe, map);

            Assert.IsTrue(knight.IsImmuneToBreak);
            Assert.IsTrue(CombatForecastQuery.TryCalculate(context, enemyAxe, knight, enemyAxe.CurGrid, out CombatForecastResult forecast));
            Assert.IsFalse(forecast.WillBreakDefender);
            Assert.AreEqual(1, forecast.AttackerForecast.AttackCount); // PreventAllFollowUp despite 15 vs 3 speed
            Assert.AreEqual(1, forecast.DefenderForecast.AttackCount);

            // 疾驱 reduces forest move cost from 2 -> 1
            Assert.IsTrue(MovementQuery.TryCalculate(rider, map, units, out MovementRange range));
            Assert.IsTrue(range.TryGetCost(new GridCoord(3, 2), out int forestCost));
            Assert.AreEqual(1, forestCost);
        }

        [Test]
        public void TerrainPhaseAndThresholdPassives_MatchForecastAndCombat()
        {
            var map = new BattleMap(8, 8);
            map.SetTerrain(new GridCoord(2, 2), TerrainType.Forest); // favorable for self
            map.SetTerrain(new GridCoord(2, 3), TerrainType.Mountain); // impassable by foot (flying)
            map.SetTerrain(new GridCoord(4, 2), TerrainType.Forest); // opponent favorable

            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var context = new BattleContext(map, units, new FixedSequenceRandom(0, 0), turns);

            var bowClass = new UnitClassProfile("弓手", WeaponCategory.Bow, 5, MovementType.Foot);
            var flyClass = new UnitClassProfile("天马", WeaponCategory.Lance, 5, MovementType.Flying, classPassiveIds: new[] { 3 }); // 空战优势
            var bow = new WeaponProfile("长弓", WeaponCategory.Bow, DamageType.Physical, 5, 80, 0, 1, 2);
            var lance = new WeaponProfile("细枪", WeaponCategory.Lance, DamageType.Physical, 5, 80, 0, 1, 1);

            // 11 占地 (+10 avd, +2 defs on forest), 13 突破围城 (+20 hit vs favorable), 31 杀意 (+10 crit on initiate), 41 状态绝佳 (+3 dmg, +5 avd at 100% HP)
            var sniper = new BattleUnit(new UnitId(1), Faction.Player, "精锐弓", 1, bowClass, bow,
                MakeStats(maxHp: 20, pAtk: 10, phyDef: 4, magicDef: 4, speed: 10, dex: 10, luck: 0),
                new GridCoord(2, 2), personalPassiveIds: new[] { 11, 31 }, equippedPassiveIds: new[] { 13, 41 });

            // 2 后攻坚守 (+3 phyDef on defend), 33 无慈悲 (+3 dmg, +15 hit, +10 crit vs no-counter), 43 卑劣 (+20 hit, +3 dmg vs <=50% HP)
            var target = new BattleUnit(new UnitId(2), Faction.Enemy, "山贼", 1, flyClass, lance,
                MakeStats(maxHp: 20, pAtk: 10, phyDef: 5, speed: 10, dex: 10, luck: 0),
                new GridCoord(4, 2), personalPassiveIds: new[] { 2 });

            units.AddUnit(sniper, map);
            units.AddUnit(target, map);

            Assert.IsTrue(CombatForecastQuery.TryCalculate(context, sniper, target, sniper.CurGrid, out CombatForecastResult forecast));
            // Attacker Atk = 10+5 + 3(状态绝佳) + 2(弓克枪三角) = 20
            // Target Def = 5 + 1(Forest) + 3(后攻坚守) = 9 -> Damage = 11
            Assert.AreEqual(11, forecast.AttackerForecast.Damage);
            // Attacker Hit = 80+10(dex) + 20(突破围城) + 20(绿克蓝) = 130; Target Avoid = 10 + 30(Forest) = 40 -> 90%
            Assert.AreEqual(90, forecast.AttackerForecast.HitChance);
            // Attacker Crit = 5(dex/2) + 10(杀意) = 15%
            Assert.AreEqual(15, forecast.AttackerForecast.CritChance);
            Assert.IsFalse(forecast.DefenderForecast.CanAttack);

            // Resolve combat cleanly (roll 0 -> crits) and verify damage matches 11 * 3 = 33
            CombatAttackResult atkRes = CombatAttackResolver.Resolve(context, sniper, target, forecast);
            Assert.AreEqual(33, atkRes.AttackerDamage);
            Assert.IsTrue(target.IsDead);
        }

        [Test]
        public void AuraPassivesAndTileAuraQuery_IncludeBothFactionsOnEmptyTile_AndExcludeSelfWhenMinRange1()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var context = new BattleContext(map, units, new FixedSequenceRandom(99), turns);

            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 4);
            var mageClass = new UnitClassProfile("法师", WeaponCategory.Tome, 4, classPassiveIds: new[] { 25 }); // 魔风 (AuraEnemies 1-2)
            var sword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var tome = new WeaponProfile("火球", WeaponCategory.Tome, DamageType.Magical, 5, 90, 0, 1, 2);

            var supporter = new BattleUnit(new UnitId(1), Faction.Player, "近卫", 1, swordClass, sword, MakeStats(maxHp: 30, pAtk: 10, phyDef: 5, magicDef: 5), new GridCoord(2, 3), personalPassiveIds: new[] { 21 }); // 援护阵型 (AuraAllies 1-1)
            var vanguard = new BattleUnit(new UnitId(2), Faction.Player, "前锋", 1, swordClass, sword, MakeStats(maxHp: 30, pAtk: 10, phyDef: 5, magicDef: 5), new GridCoord(2, 4));
            var enemyMage = new BattleUnit(new UnitId(3), Faction.Enemy, "黑魔", 1, mageClass, tome, MakeStats(maxHp: 25, mAtk: 10, phyDef: 3, magicDef: 3), new GridCoord(3, 4), personalPassiveIds: new[] { 24 }, equippedPassiveIds: new[] { 26 }); // 威压, 低压领域

            units.AddUnit(supporter, map);
            units.AddUnit(vanguard, map);
            units.AddUnit(enemyMage, map);

            // Empty tile (3, 3): dist 1 from supporter (2,3) AND dist 1 from enemyMage (3,4) -> BOTH player & enemy auras!
            List<TileAuraEntry> emptyTileAuras = PassiveRuleEvaluator.QueryTileAuras(context, new GridCoord(3, 3));
            Assert.IsTrue(emptyTileAuras.Exists(a => a.PassiveId == 21 && a.SourceFaction == Faction.Player));
            Assert.IsTrue(emptyTileAuras.Exists(a => a.PassiveId == 24 && a.SourceFaction == Faction.Enemy));
            Assert.IsTrue(emptyTileAuras.Exists(a => a.PassiveId == 25 && a.SourceFaction == Faction.Enemy));
            Assert.IsTrue(emptyTileAuras.Exists(a => a.PassiveId == 26 && a.SourceFaction == Faction.Enemy));

            // Self-exclusion: supporter at minRange=1 does NOT receive own 援护阵型; enemyMage at dist=0 is outside own 低压领域(minRange=1)
            CombatForecastQuery.TryCalculate(context, enemyMage, supporter, enemyMage.CurGrid, out CombatForecastResult vsSupporter);
            CombatForecastQuery.TryCalculate(context, enemyMage, vanguard, enemyMage.CurGrid, out CombatForecastResult vsVanguard);
            // vsSupporter: 15 + 2(魔风) - 2(低压damageTaken on supporter) - 5(def) = 10
            // vsVanguard:  15 + 2(魔风) - 2(低压damageTaken on vanguard) - (5+2 援护阵型) = 8
            Assert.AreEqual(10, vsSupporter.AttackerForecast.Damage);
            Assert.AreEqual(8, vsVanguard.AttackerForecast.Damage);
        }

        [Test]
        public void ProcPassives_Deterministic100Percent_AndAegisVsMagic_ShowInForecastAndCombat()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var random = new FixedSequenceRandom(0, 0, 0, 0);
            var context = new BattleContext(map, units, random, turns);

            var mageClass = new UnitClassProfile("法师", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("雷电", WeaponCategory.Tome, DamageType.Magical, 10, 100, 0, 1, 2);

            // Dex=100 makes Dex% procs (51 月光, 53 圣盾) deterministic 100%, so forecast includes them!
            var mage = new BattleUnit(new UnitId(1), Faction.Player, "贤者", 1, mageClass, tome,
                MakeStats(maxHp: 30, mAtk: 10, phyDef: 4, magicDef: 4, speed: 10, dex: 100, luck: 100),
                new GridCoord(2, 2), equippedPassiveIds: new[] { 51 }); // 月光 (ignore 50% def)

            var aegisEnemy = new BattleUnit(new UnitId(2), Faction.Enemy, "魔防盾", 1, mageClass, tome,
                MakeStats(maxHp: 30, mAtk: 5, phyDef: 4, magicDef: 10, speed: 10, dex: 100, luck: 100),
                new GridCoord(2, 4), equippedPassiveIds: new[] { 53 }); // 圣盾 (halve magical dmg)

            units.AddUnit(mage, map);
            units.AddUnit(aegisEnemy, map);

            Assert.IsTrue(CombatForecastQuery.TryCalculate(context, mage, aegisEnemy, mage.CurGrid, out CombatForecastResult forecast));
            // 20 mAtk vs 10 magicDef -> 月光 ignores 50% -> netDef=5 -> raw=15 -> 圣盾 halves 15 -> 7!
            Assert.AreEqual(7, forecast.AttackerForecast.Damage);

            CombatAttackResult res = CombatAttackResolver.Resolve(context, mage, aegisEnemy, forecast);
            Assert.AreEqual(7, res.AttackerDamage);
            Assert.IsTrue(res.Strikes[0].TriggeredPassives.Count == 2); // 月光 + 圣盾 popups
        }

        [Test]
        public void ProcPassives_ExactMoonPaviseSolRolls_AndPostCombatAndCustomPassives_WithRewind()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var random = new FixedSequenceRandom(0, 0, 0, 0, 0, 0);
            var context = new BattleContext(map, units, random, turns);
            var processor = new BattleCommandProcessor(context);

            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 4);
            var sword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 10, 100, 0, 1, 1);

            // luck = 100 so critChance = 0 -> no crit roll needed!
            // dex = 40 -> 月光(40%) & 大盾(40%) trigger on roll 0! Fixed 35% 太阳 also triggers on roll 0!
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "勇者", 1, swordClass, sword,
                MakeStats(maxHp: 30, pAtk: 10, phyDef: 8, speed: 10, dex: 40, luck: 100),
                new GridCoord(2, 2), personalPassiveIds: new[] { 61 }, equippedPassiveIds: new[] { 51, 54 }); // 弱点洞悉 + 月光 + 太阳
            hero.ApplyDamage(10); // 20/30

            var healerAlly = new BattleUnit(new UnitId(2), Faction.Player, "医官", 1, swordClass, sword,
                MakeStats(maxHp: 25, pAtk: 5, speed: 10, dex: 5, luck: 100),
                new GridCoord(1, 2), personalPassiveIds: new[] { 62 }); // 急救 (AuraAllies 1-1 heal 5 post-combat)

            var boss = new BattleUnit(new UnitId(3), Faction.Enemy, "魔王", 1, swordClass, sword,
                MakeStats(maxHp: 40, pAtk: 10, phyDef: 10, speed: 10, dex: 40, luck: 100),
                new GridCoord(2, 3), equippedPassiveIds: new[] { 52, 72 }); // 大盾 + 戏法

            units.AddUnit(hero, map);
            units.AddUnit(healerAlly, map);
            units.AddUnit(boss, map);

            Assert.IsTrue(CombatForecastQuery.TryCalculate(context, hero, boss, hero.CurGrid, out CombatForecastResult forecast));
            // 戏法 doesn't change equal 20 vs 20; forecast damage = 20 - 10 = 10
            Assert.AreEqual(10, forecast.AttackerForecast.Damage);

            // Resolve:
            // Strike 1: hero hits -> 月光 ignores 50% of 10 = 5 def -> raw 15; 大盾 halves 15 -> 7 damage! 太阳 heals floor(7*50%)=3 -> hero 23 HP!
            // Counter: boss hits hero for 20 - 8 = 12 -> hero 11 HP!
            // PostCombat: 弱点洞悉 lowers boss phyDef/magicDef by 2; 急救 heals hero +5 -> 16 HP!
            BattleCommandResult cmdRes = processor.Execute(new MoveAndAttackCommand(hero.Id, boss.Id, hero.CurGrid));
            Assert.IsTrue(cmdRes.IsSuccess);
            var atkRes = cmdRes.AttackResult.Value;

            Assert.AreEqual(33, boss.CurHP); // 40 - 7
            Assert.AreEqual(7, atkRes.Strikes[0].Damage);
            Assert.AreEqual(3, atkRes.Strikes[0].LifestealHeal);
            Assert.AreEqual(12, atkRes.DefenderDamage);
            Assert.AreEqual(16, hero.CurHP); // 20 + 3 (太阳) - 12 (反击) + 5 (急救)
            Assert.AreEqual(-2, boss.GetStatusSum(UnitStatusType.PhyDefDelta));
            Assert.AreEqual(8, boss.GetEffectiveDefense(DamageType.Physical, TerrainCatalog.Get(TerrainType.Plain)));

            // Rewind reverts HP, lifesteal, 弱点洞悉 debuff, and 急救 heal!
            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.AreEqual(20, hero.CurHP);
            Assert.AreEqual(40, boss.CurHP);
            Assert.AreEqual(0, boss.GetStatusSum(UnitStatusType.PhyDefDelta));
        }

        [Test]
        public void CustomPassives_TrickEqualizeAtk_AndNeverGiveUpOncePerBattleWithRewind()
        {
            var map = new BattleMap(8, 8);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var random = new FixedSequenceRandom(0, 0, 0, 0);
            var context = new BattleContext(map, units, random, turns);
            var processor = new BattleCommandProcessor(context);

            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 4);
            var strongSword = new WeaponProfile("勇者剑", WeaponCategory.Sword, DamageType.Physical, 15, 100, 0, 1, 1);
            var weakSword = new WeaponProfile("木剑", WeaponCategory.Sword, DamageType.Physical, 2, 100, 0, 1, 1);

            // Attacker panel atk = 15 + 15 = 30; give 63 战意高昂 (AttackSpeed+2 on kill)
            var crusher = new BattleUnit(new UnitId(1), Faction.Player, "重炮", 1, swordClass, strongSword,
                MakeStats(maxHp: 30, pAtk: 15, phyDef: 5, speed: 10, dex: 10, luck: 100),
                new GridCoord(2, 2), equippedPassiveIds: new[] { 63 });

            // Defender panel atk = 8 + 2 = 10 -> 戏法(72) averages (10 + 30) / 2 = 20 for BOTH sides!
            // Also has 永不言弃(71) -> on lethal incoming hit, evades death & heals 30% of 20 = 6 HP & gains AllStatsDelta(+1)!
            // Also give 63 战意高昂 test in same or separate check: let's test NeverGiveUp cleanly here.
            var survivor = new BattleUnit(new UnitId(2), Faction.Enemy, "顽强首领", 1, swordClass, weakSword,
                MakeStats(maxHp: 20, pAtk: 8, phyDef: 0, speed: 10, dex: 10, luck: 100),
                new GridCoord(2, 3), personalPassiveIds: new[] { 71, 72 });
            survivor.ApplyDamage(15); // 5/20 HP (lethal threshold: incoming equalized atk 20 - def 0 = 20 >= 5!)

            units.AddUnit(crusher, map);
            units.AddUnit(survivor, map);

            Assert.IsTrue(CombatForecastQuery.TryCalculate(context, crusher, survivor, crusher.CurGrid, out CombatForecastResult forecast));
            Assert.AreEqual(20, forecast.AttackerForecast.Damage); // Equalized 20 - 0
            Assert.AreEqual(15, forecast.DefenderForecast.Damage); // Equalized 20 - 5

            // Execute first lethal combat: 永不言弃 triggers!
            BattleCommandResult cmd1 = processor.Execute(new MoveAndAttackCommand(crusher.Id, survivor.Id, crusher.CurGrid));
            Assert.IsTrue(cmd1.IsSuccess);
            var res1 = cmd1.AttackResult.Value;
            Assert.IsTrue(res1.Strikes[0].LethalEvaded);
            Assert.AreEqual(6, res1.Strikes[0].LethalHealAmount);
            Assert.IsFalse(survivor.IsDead);
            Assert.AreEqual(11, survivor.CurHP); // 5 + 6
            Assert.AreEqual(1, survivor.GetStatusSum(UnitStatusType.AllStatsDelta)); // Post-combat +1 all stats!
            Assert.AreEqual(1, context.Counters.GetBattle(BattleCounterStore.PassiveBattleUsageKey(survivor.Id, 71)));

            // Rewind resets battle counter AND AllStatsDelta!
            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.AreEqual(5, survivor.CurHP);
            Assert.AreEqual(0, survivor.GetStatusSum(UnitStatusType.AllStatsDelta));
            Assert.AreEqual(0, context.Counters.GetBattle(BattleCounterStore.PassiveBattleUsageKey(survivor.Id, 71)));

            // Execute again, then next turn crusher attacks a second time -> 永不言弃 must NOT trigger a second time!
            Assert.IsTrue(processor.Execute(new MoveAndAttackCommand(crusher.Id, survivor.Id, crusher.CurGrid)).IsSuccess);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            BattleCommandResult cmd2 = processor.Execute(new MoveAndAttackCommand(crusher.Id, survivor.Id, crusher.CurGrid));
            Assert.IsTrue(cmd2.IsSuccess);
            Assert.IsTrue(survivor.IsDead);
            Assert.AreEqual(12, crusher.AttackSpeed); // 10 + 2 from 战意高昂 on kill!
        }

        [Test]
        public void PresentationViews_TerrainInfoShowsAllyAndEnemyAuras_AndUnitInfoFormatsPassives()
        {
            var go = new GameObject("TerrainInfoViewTest", typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                TerrainInfoView view = go.AddComponent<TerrainInfoView>();
                var auras = new List<TileAuraEntry>
                {
                    new TileAuraEntry(new UnitId(1), "近卫", Faction.Player, 21, "援护阵型", "双防+2", "", PassiveScope.AuraAllies, 1),
                    new TileAuraEntry(new UnitId(2), "黑魔", Faction.Enemy, 24, "威压", "命中-10", "", PassiveScope.AuraEnemies, 2)
                };

                view.Show(TerrainCatalog.Get(TerrainType.Plain), false, null, null, auras);
                Assert.AreEqual(2, view.ActiveAuraBadgeCount);
                StringAssert.Contains("[友] 援护阵型", view.AuraSummaryText);
                StringAssert.Contains("[敌] 威压", view.AuraSummaryText);

                view.Show(TerrainCatalog.Get(TerrainType.Plain), false, null, null, null);
                Assert.AreEqual(0, view.ActiveAuraBadgeCount);
                Assert.AreEqual(string.Empty, view.AuraSummaryText);

                var c = new UnitClassProfile("重甲", WeaponCategory.Lance, 4, classPassiveIds: new[] { 1 });
                var w = new WeaponProfile("铁枪", WeaponCategory.Lance, DamageType.Physical, 5, 80, 0, 1, 1);
                var unit = new BattleUnit(new UnitId(10), Faction.Player, "近卫", 1, c, w, MakeStats(), new GridCoord(0, 0),
                    personalPassiveIds: new[] { 21 }, equippedPassiveIds: new[] { 34 });

                string passiveSummary = UnitInfoView.FormatPassiveSummary(unit);
                Assert.AreEqual("特技：援护阵型 · 不动如山 · 守备队形", passiveSummary);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static UnitStats MakeStats(
            int maxHp = 25,
            int pAtk = 10,
            int phyDef = 5,
            int mAtk = 10,
            int magicDef = 5,
            int speed = 10,
            int dex = 10,
            int luck = 5)
        {
            return UnitStats.Create(maxHp, pAtk, phyDef, mAtk, magicDef, speed, dex, luck);
        }
    }
}
