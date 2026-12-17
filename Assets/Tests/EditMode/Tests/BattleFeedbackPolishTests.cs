using System.Collections.Generic;
using System.Linq;
using FE.Battle;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleFeedbackPolishTests
    {
        private sealed class ZeroRollRandom : IBattleRandom
        {
            public int RollPercent() => 0;
            public int NextInt(int maxExclusive) => 0;
            public BattleRandomState CaptureState() => new BattleRandomState(1);
            public void RestoreState(BattleRandomState state) { }
        }

        [Test]
        public void OverkillDamage_ExceedsTargetMaxHp_WhileHpClampsAtZero_AndShieldStillAbsorbs()
        {
            var swordClass = new UnitClassProfile("剑圣", WeaponCategory.Sword, 5);
            var enemySwordClass = new UnitClassProfile("重甲", WeaponCategory.Sword, 4);
            var killingEdge = new WeaponProfile("必杀剑", WeaponCategory.Sword, DamageType.Physical, 7, 100, 100, 1, 1);
            var enemySword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 4, 80, 0, 1, 1);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                1,
                swordClass,
                killingEdge,
                UnitStats.Create(28, 13, 5, 10, 4, speed: 14, dexterity: 13, luck: 9),
                new GridCoord(0, 0));

            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "脆弱敌兵",
                1,
                enemySwordClass,
                enemySword,
                UnitStats.Create(15, 6, 2, 0, 2, speed: 6, dexterity: 8, luck: 0),
                new GridCoord(1, 0));

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            Assert.That(units.AddUnit(hero, map), Is.Not.Null);
            Assert.That(units.AddUnit(enemy, map), Is.Not.Null);

            // Grant enemy 4 shield via 0-cost card so we verify shield absorbs before overkill damage is reported.
            var shieldCard = new CardProfile(
                "test_enemy_shield",
                "测试护盾",
                "Shield",
                0,
                CardCastMode.CommanderTactic,
                CardTargetKind.EnemyUnit,
                CardEffectKind.GrantShield,
                power: 4,
                durationTurns: 1);
            var boltCard = new CardProfile(
                "test_overkill_bolt",
                "测试魔弹",
                "Overkill magic",
                0,
                CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit,
                CardEffectKind.MagicDamageNoCounter,
                power: 20,
                minRange: 1,
                maxRange: 3);

            var context = new BattleContext(
                map,
                units,
                new ZeroRollRandom(),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { shieldCard, boltCard, boltCard, boltCard }));
            var processor = new BattleCommandProcessor(context);

            // Give enemy 4 shield
            CardInstance shieldInst = context.Cards.Hand.First(c => c.Profile.CardId == "test_enemy_shield");
            Assert.That(processor.Execute(new PlayCardCommand(shieldInst.InstanceId, CardPlayTarget.ForUnit(enemy.Id))).IsSuccess, Is.True);
            Assert.That(enemy.Shield, Is.EqualTo(4));

            // 1. 3x Crit attack: raw = (13+7 - 2) * 3 = 54. Shield absorbs 4 -> uncapped damage = 50 > enemy MaxHP(15)!
            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult forecast), Is.True);
            CombatAttackResult attackResult = CombatAttackResolver.Resolve(context, hero, enemy, forecast);
            Assert.That(attackResult.AttackerCritted, Is.True);
            Assert.That(attackResult.AttackerDamage, Is.EqualTo(50));
            Assert.That(attackResult.Strikes[0].ShieldAbsorbed, Is.EqualTo(4));
            Assert.That(attackResult.Strikes[0].Damage, Is.EqualTo(50));
            Assert.That(enemy.CurHP, Is.EqualTo(0));
            Assert.That(enemy.IsDead, Is.True);

            // 2. Magic skill overkill on another fragile enemy
            var enemy2 = new BattleUnit(
                new UnitId(3),
                Faction.Enemy,
                "法师靶子",
                1,
                enemySwordClass,
                enemySword,
                UnitStats.Create(10, 5, 2, 0, 2, speed: 6, dexterity: 8, luck: 0),
                new GridCoord(2, 0));
            Assert.That(units.AddUnit(enemy2, map), Is.Not.Null);

            CardInstance boltInst = context.Cards.Hand.First(c => c.Profile.CardId == "test_overkill_bolt");
            BattleCommandResult boltRes = processor.Execute(
                new PlayCardCommand(boltInst.InstanceId, CardPlayTarget.ForUnit(enemy2.Id, hero.Id, hero.CurGrid)));
            Assert.That(boltRes.IsSuccess, Is.True);
            // Raw = MAtk(10) + Power(20) - MagicDef(2) = 28 > enemy2 MaxHP(10)
            Assert.That(boltRes.CardPlayResult.Value.AppliedAmount, Is.EqualTo(28));
            Assert.That(enemy2.CurHP, Is.EqualTo(0));
        }

        [Test]
        public void BattlePathView_BuildsProceduralRibbonMeshWithTurnAndArrowhead_AndHidesCleanly()
        {
            var go = new GameObject("PathViewTest");
            BattlePathView pathView = go.AddComponent<BattlePathView>();
            var gg = new GridGeometry(Vector3.zero, 1f);
            pathView.Init(gg, null);

            Assert.That(pathView.IsVisible, Is.False);

            // L-shaped 4-tile path
            var path = new List<GridCoord>
            {
                new GridCoord(0, 0),
                new GridCoord(1, 0),
                new GridCoord(2, 0),
                new GridCoord(2, 1)
            };

            pathView.ShowPath(path);
            Assert.That(pathView.IsVisible, Is.True);
            Assert.That(pathView.VertexCount, Is.GreaterThan(24));

            pathView.HidePath();
            Assert.That(pathView.IsVisible, Is.False);

            Object.DestroyImmediate(go);
        }

        [Test]
        public void ThreatArrowView_AnimatesExtendHoldFadePauseCycle_AndHidesCleanly()
        {
            var go = new GameObject("ThreatArrowTest", typeof(LineRenderer));
            ThreatArrowView arrow = go.AddComponent<ThreatArrowView>();

            arrow.Show(
                new Vector3(0f, 0.75f, 0f),
                new Vector3(3f, 0.55f, 2f),
                camera: null,
                lateralOffset: 0f,
                phaseOffset: 0f,
                resetAnimation: true);

            Assert.That(arrow.IsShowing, Is.True);
            LineRenderer lr = go.GetComponent<LineRenderer>();

            // Extend midpoint
            arrow.EvaluateAtTimeForTest(0.25f);
            Assert.That(arrow.CurrentHeadT, Is.GreaterThan(0.1f).And.LessThan(1f));
            Assert.That(arrow.CurrentAlpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(lr.enabled, Is.True);

            // Hold
            arrow.EvaluateAtTimeForTest(0.65f);
            Assert.That(arrow.CurrentHeadT, Is.EqualTo(1f).Within(0.001f));
            Assert.That(arrow.CurrentAlpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(lr.enabled, Is.True);

            // Fade midpoint
            arrow.EvaluateAtTimeForTest(1.01f);
            Assert.That(arrow.CurrentHeadT, Is.EqualTo(1f).Within(0.001f));
            Assert.That(arrow.CurrentAlpha, Is.GreaterThan(0.05f).And.LessThan(0.95f));

            // Pause
            arrow.EvaluateAtTimeForTest(1.30f);
            Assert.That(arrow.CurrentAlpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(lr.enabled, Is.False);

            // Next cycle wraps back to Extend
            arrow.EvaluateAtTimeForTest(arrow.TotalCycleDuration + 0.25f);
            Assert.That(arrow.CurrentHeadT, Is.GreaterThan(0.1f).And.LessThan(1f));
            Assert.That(arrow.CurrentAlpha, Is.EqualTo(1f).Within(0.01f));

            arrow.Hide();
            Assert.That(arrow.IsShowing, Is.False);
            Assert.That(go.activeSelf, Is.False);

            Object.DestroyImmediate(go);
        }
    }
}
