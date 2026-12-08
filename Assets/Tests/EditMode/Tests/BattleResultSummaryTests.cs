using FE.Core;
using NUnit.Framework;

namespace FE.Tests
{
    public class BattleResultSummaryTests
    {
        [Test]
        public void SummaryCapturesBattleCounters()
        {
            BattleContext context = CreateContext(
                out BattleUnit player,
                out BattleUnit deadPlayer,
                out BattleUnit enemy,
                out BattleUnit deadEnemy);
            enemy.ApplyDamage(9999);
            deadEnemy.ApplyDamage(9999);
            deadPlayer.ApplyDamage(9999);
            BattleCommandResult commandResult =
                new BattleCommandProcessor(context).Execute(
                    new EndPhaseCommand());
            Assert.That(commandResult.IsSuccess, Is.True);
            Assert.That(
                context.Turns.CurrentPhase,
                Is.EqualTo(BattlePhase.BattleEnded));

            BattleResultSummary summary =
                BattleResultSummaryQuery.Create(
                    context,
                    rewindCount: 2);

            Assert.That(summary.TurnNumber, Is.EqualTo(1));
            Assert.That(summary.DefeatedEnemies, Is.EqualTo(2));
            Assert.That(summary.TotalEnemies, Is.EqualTo(2));
            Assert.That(summary.SurvivingPlayers, Is.EqualTo(1));
            Assert.That(summary.TotalPlayers, Is.EqualTo(2));
            Assert.That(summary.RewindCount, Is.EqualTo(2));
        }

        [Test]
        public void SummaryRejectsUnfinishedBattle()
        {
            BattleContext context = CreateContext(
                out _,
                out _,
                out _,
                out _);

            Assert.Throws<System.InvalidOperationException>(
                () => BattleResultSummaryQuery.Create(
                    context,
                    rewindCount: 0));
        }

        private static BattleContext CreateContext(
            out BattleUnit player,
            out BattleUnit secondPlayer,
            out BattleUnit enemy,
            out BattleUnit secondEnemy)
        {
            var map = new BattleMap(6, 1);
            var units = new BattleUnitController();

            player = CreateUnit(
                new UnitId(0),
                Faction.Player,
                "Player",
                new GridCoord(0, 0));
            secondPlayer = CreateUnit(
                new UnitId(1),
                Faction.Player,
                "Player2",
                new GridCoord(1, 0));
            enemy = CreateUnit(
                new UnitId(2),
                Faction.Enemy,
                "Enemy",
                new GridCoord(4, 0));
            secondEnemy = CreateUnit(
                new UnitId(3),
                Faction.Enemy,
                "Enemy2",
                new GridCoord(5, 0));

            Assert.That(units.AddUnit(player, map), Is.Not.Null);
            Assert.That(units.AddUnit(secondPlayer, map), Is.Not.Null);
            Assert.That(units.AddUnit(enemy, map), Is.Not.Null);
            Assert.That(units.AddUnit(secondEnemy, map), Is.Not.Null);

            return new BattleContext(
                map,
                units,
                new SeededBattleRandom(1),
                new BattleTurnController(units));
        }

        private static BattleUnit CreateUnit(
            UnitId id,
            Faction faction,
            string displayName,
            GridCoord grid)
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
                grid);
        }
    }
}
