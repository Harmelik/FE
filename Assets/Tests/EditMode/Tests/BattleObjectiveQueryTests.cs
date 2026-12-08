using FE.Core;
using NUnit.Framework;

namespace FE.Tests
{
    public class BattleObjectiveQueryTests
    {
        [Test]
        public void RoutDoesNotEndWhenOnlyBossIsDefeated()
        {
            BattleContext context = CreateContext(
                new RoutBattleObjective(),
                out _,
                out _,
                out BattleUnit boss,
                out _);
            boss.ApplyDamage(9999);

            bool ended = BattleOutcomeQuery.TryEvaluate(
                context,
                out BattleOutcomeResult result);

            Assert.That(ended, Is.False);
            Assert.That(
                result.OutcomeType,
                Is.EqualTo(BattleOutcomeType.None));
        }

        [Test]
        public void DefeatBossEndsBattleWhenBossDies()
        {
            BattleContext context = CreateContext(
                new DefeatBossBattleObjective(),
                out _,
                out _,
                out BattleUnit boss,
                out _);
            boss.ApplyDamage(9999);

            bool ended = BattleOutcomeQuery.TryEvaluate(
                context,
                out BattleOutcomeResult result);

            Assert.That(ended, Is.True);
            Assert.That(
                result.OutcomeType,
                Is.EqualTo(BattleOutcomeType.PlayerVictory));
            Assert.That(
                result.Reason,
                Is.EqualTo(BattleOutcomeReason.BossDefeated));
        }

        [Test]
        public void DefeatBossProgressCountsOnlyBossUnits()
        {
            BattleContext context = CreateContext(
                new DefeatBossBattleObjective(),
                out _,
                out _,
                out BattleUnit boss,
                out _);

            BattleObjectiveProgress before =
                context.Objective.GetProgress(context);
            boss.ApplyDamage(9999);
            BattleObjectiveProgress after =
                context.Objective.GetProgress(context);

            Assert.That(before.Completed, Is.EqualTo(0));
            Assert.That(before.Required, Is.EqualTo(1));
            Assert.That(after.Completed, Is.EqualTo(1));
            Assert.That(after.IsSatisfied, Is.True);
        }

        [Test]
        public void PlayerDefeatTakesPriorityOverBossObjective()
        {
            BattleContext context = CreateContext(
                new DefeatBossBattleObjective(),
                out BattleUnit player,
                out _,
                out _,
                out _);
            player.ApplyDamage(9999);

            bool ended = BattleOutcomeQuery.TryEvaluate(
                context,
                out BattleOutcomeResult result);

            Assert.That(ended, Is.True);
            Assert.That(
                result.OutcomeType,
                Is.EqualTo(BattleOutcomeType.PlayerDefeat));
            Assert.That(
                result.Reason,
                Is.EqualTo(BattleOutcomeReason.AllPlayersDefeated));
        }

        private static BattleContext CreateContext(
            IBattleObjective objective,
            out BattleUnit player,
            out BattleUnit normalEnemy,
            out BattleUnit boss,
            out BattleUnit bossAlly)
        {
            var map = new BattleMap(5, 1);
            var units = new BattleUnitController();

            player = CreateUnit(
                new UnitId(1),
                Faction.Player,
                "Player",
                new GridCoord(0, 0));
            normalEnemy = CreateUnit(
                new UnitId(2),
                Faction.Enemy,
                "Enemy",
                new GridCoord(3, 0));
            boss = CreateUnit(
                new UnitId(3),
                Faction.Enemy,
                "Boss",
                new GridCoord(4, 0),
                isBoss: true);
            bossAlly = CreateUnit(
                new UnitId(4),
                Faction.Enemy,
                "BossAlly",
                new GridCoord(2, 0));

            Assert.That(units.AddUnit(player, map), Is.Not.Null);
            Assert.That(
                units.AddUnit(normalEnemy, map),
                Is.Not.Null);
            Assert.That(units.AddUnit(boss, map), Is.Not.Null);
            Assert.That(units.AddUnit(bossAlly, map), Is.Not.Null);

            return new BattleContext(
                map,
                units,
                new SeededBattleRandom(1),
                new BattleTurnController(units),
                objective);
        }

        private static BattleUnit CreateUnit(
            UnitId id,
            Faction faction,
            string displayName,
            GridCoord grid,
            bool isBoss = false)
        {
            return new BattleUnit(
                id,
                faction,
                displayName,
                new UnitStats(
                    20,
                    5,
                    1,
                    0,
                    0,
                    100,
                    0,
                    1,
                    1,
                    1),
                grid,
                isBoss);
        }
    }
}
