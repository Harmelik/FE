using FE.Core;
using FE.Presentation;
using NUnit.Framework;

namespace FE.Tests
{
    public class BattleTargetSelectionTests
    {
        [Test]
        public void BeginSelectsFirstTargetWhenNoPreferredTargetExists()
        {
            BattleUnit first = CreateUnit(1);
            BattleUnit second = CreateUnit(2);
            var selection = new BattleTargetSelection();

            bool started = selection.Begin(
                new[] { first, second },
                null);

            Assert.That(started, Is.True);
            Assert.That(selection.ActiveTarget, Is.SameAs(first));
        }

        [Test]
        public void BeginUsesPreferredLegalTarget()
        {
            BattleUnit first = CreateUnit(1);
            BattleUnit second = CreateUnit(2);
            var selection = new BattleTargetSelection();

            selection.Begin(new[] { first, second }, second);

            Assert.That(selection.ActiveTarget, Is.SameAs(second));
        }

        [Test]
        public void HoveringLegalTargetChangesActiveTargetAndClearingHoverKeepsIt()
        {
            BattleUnit first = CreateUnit(1);
            BattleUnit second = CreateUnit(2);
            var selection = new BattleTargetSelection();
            selection.Begin(new[] { first, second }, null);

            selection.TryHover(second);
            selection.ClearHover();

            Assert.That(selection.ActiveTarget, Is.SameAs(second));
            Assert.That(selection.HoveredTarget, Is.Null);
        }

        [Test]
        public void HoveringIllegalTargetDoesNotChangeActiveTarget()
        {
            BattleUnit first = CreateUnit(1);
            BattleUnit second = CreateUnit(2);
            BattleUnit illegal = CreateUnit(3);
            var selection = new BattleTargetSelection();
            selection.Begin(new[] { first, second }, null);

            bool changed = selection.TryHover(illegal);

            Assert.That(changed, Is.False);
            Assert.That(selection.ActiveTarget, Is.SameAs(first));
            Assert.That(selection.HoveredTarget, Is.Null);
        }

        [Test]
        public void CyclingTargetsWrapsAroundTargetList()
        {
            BattleUnit first = CreateUnit(1);
            BattleUnit second = CreateUnit(2);
            var selection = new BattleTargetSelection();
            selection.Begin(new[] { first, second }, null);

            selection.SelectPrevious();
            Assert.That(selection.ActiveTarget, Is.SameAs(second));

            selection.SelectNext();
            Assert.That(selection.ActiveTarget, Is.SameAs(first));
        }

        [Test]
        public void ClearRemovesActiveAndHoveredTargets()
        {
            BattleUnit first = CreateUnit(1);
            var selection = new BattleTargetSelection();
            selection.Begin(new[] { first }, null);
            selection.TryHover(first);

            selection.Clear();

            Assert.That(selection.ActiveTarget, Is.Null);
            Assert.That(selection.HoveredTarget, Is.Null);
            Assert.That(selection.HasTargets, Is.False);
        }

        private static BattleUnit CreateUnit(int id)
        {
            return new BattleUnit(
                new UnitId(id),
                Faction.Enemy,
                $"Enemy{id}",
                new UnitStats(20, 5, 1, 0, 0, 80, 0, 3, 1, 1),
                new GridCoord(id, 0));
        }
    }
}
