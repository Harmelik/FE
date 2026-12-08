using FE.Core;
using FE.Presentation;
using NUnit.Framework;

namespace FE.Tests
{
    public class GridNavigationTests
    {
        [Test]
        public void DirectionOffsetsLogicalGridCoordinates()
        {
            var origin = new GridCoord(3, 4);

            Assert.That(
                origin.Offset(GridDirection.Up),
                Is.EqualTo(new GridCoord(3, 5)));
            Assert.That(
                origin.Offset(GridDirection.Down),
                Is.EqualTo(new GridCoord(3, 3)));
            Assert.That(
                origin.Offset(GridDirection.Left),
                Is.EqualTo(new GridCoord(2, 4)));
            Assert.That(
                origin.Offset(GridDirection.Right),
                Is.EqualTo(new GridCoord(4, 4)));
        }

        [Test]
        public void RepeaterMovesImmediatelyThenWaitsInitialDelay()
        {
            var repeater =
                new GridNavigationRepeater(0.35f, 0.12f);

            Assert.That(
                repeater.TryUpdate(
                    GridDirection.Right,
                    0f,
                    out GridDirection first),
                Is.True);
            Assert.That(first, Is.EqualTo(GridDirection.Right));

            Assert.That(
                repeater.TryUpdate(
                    GridDirection.Right,
                    0.2f,
                    out _),
                Is.False);
            Assert.That(
                repeater.TryUpdate(
                    GridDirection.Right,
                    0.35f,
                    out GridDirection repeated),
                Is.True);
            Assert.That(
                repeated,
                Is.EqualTo(GridDirection.Right));
        }

        [Test]
        public void ChangingDirectionMovesImmediately()
        {
            var repeater =
                new GridNavigationRepeater(0.35f, 0.12f);
            repeater.TryUpdate(
                GridDirection.Right,
                0f,
                out _);

            Assert.That(
                repeater.TryUpdate(
                    GridDirection.Up,
                    0.05f,
                    out GridDirection changed),
                Is.True);
            Assert.That(
                changed,
                Is.EqualTo(GridDirection.Up));
        }
    }
}
