using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class GeometryTests
    {
        [Test]
        public void PyramidCornerPocket_JawsFormCorridorOfMouthWidth()
        {
            var g = new TableGeometry(TableSpec.Pyramid12Ft);
            var a = g.Lines[6 + 2 * 3];
            var b = g.Lines[7 + 2 * 3];
            Assert.AreEqual(1, Vec3.Dot(a.Direction, b.Direction), 1e-12);
            Assert.AreEqual(TableSpec.Pyramid12Ft.CornerPocket.Mouth, Vec3.Dot(b.Start - a.Start, a.Normal), 1e-12);
        }

        [Test]
        public void RailsAndJaws_FlowIntoRoundingsWithoutKinks()
        {
            foreach (var spec in new[] { TableSpec.Pyramid12Ft, TableSpec.Pool9Ft })
            {
                var g = new TableGeometry(spec);
                // Центр закругления лежит на нормали к концу прямого участка, на расстоянии радиуса.
                bool Touches(Vec3 point, Vec3 normal) =>
                    g.Arcs.Any(a => (a.Center - (point - normal * a.Radius)).Length < 1e-12);
                for (int i = 0; i < g.Lines.Count; i++)
                {
                    var line = g.Lines[i];
                    Assert.IsTrue(Touches(line.Start, line.Normal), $"{spec.Id}: начало участка {i}");
                    if (i < 6) Assert.IsTrue(Touches(line.End, line.Normal), $"{spec.Id}: конец борта {i}");
                }
            }
        }

        [Test]
        public void Poly_FindsOnlyApproachingRoots()
        {
            // (x − 1)(x − 2)(x − 3)(x − 4): из плюса в минус переходит в 1 и 3.
            var c = new double[] { 24, -50, 35, -10, 1 };
            var roots = new double[Poly.MaxDegree];
            Assert.AreEqual(2, Poly.DownCrossings(c, 4, 0, 5, roots));
            Assert.AreEqual(1, roots[0], 1e-9);
            Assert.AreEqual(3, roots[1], 1e-9);
        }
    }
}
