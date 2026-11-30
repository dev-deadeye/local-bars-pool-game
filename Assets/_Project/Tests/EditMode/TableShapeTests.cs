using System;
using System.Linq;
using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class TableShapeTests
    {
        [Test]
        public void NoseOfTheModel_RunsExactlyWhereThePhysicsSeesIt()
        {
            foreach (var spec in TableSpec.All)
            {
                var shape = new TableShape(new TableGeometry(spec));
                for (int rail = 0; rail < 6; rail++)
                {
                    var nose = shape.Rail(rail)[2];
                    var line = shape.Geometry.Lines[rail];
                    Assert.AreEqual(0, (nose[TableShape.ArcSteps + 1].Horizontal - line.Start).Length, 1e-12, spec.Id);
                    Assert.AreEqual(0, (nose[TableShape.ArcSteps + 2].Horizontal - line.End).Length, 1e-12, spec.Id);
                    Assert.AreEqual(spec.NoseHeight, nose[0].Z, 1e-12);
                }
            }
        }

        [Test]
        public void Bed_CoversThePlayingFieldAndPocketShelves()
        {
            foreach (var spec in TableSpec.All)
            {
                var shape = new TableShape(new TableGeometry(spec));
                var outline = shape.BedOutline;
                double polygon = 0;
                for (int i = 0; i < outline.Length; i++)
                    polygon += TableShape.Area(Vec3.Zero, outline[i], outline[(i + 1) % outline.Length]);
                double triangles = 0;
                var t = shape.BedTriangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    double area = TableShape.Area(outline[t[i]], outline[t[i + 1]], outline[t[i + 2]]);
                    Assert.Greater(area, 0, spec.Id);
                    triangles += area;
                }
                double field = spec.PlayLength * spec.PlayWidth;
                Assert.AreEqual(polygon, triangles, 1e-9, spec.Id);
                // Сверх поля — полки луз: сукно доходит до конца резины губок (у малого пула до 1,7 %).
                Assert.That(polygon, Is.InRange(field * 0.995, field * 1.02), spec.Id);
            }
        }

        [Test]
        public void PocketCaps_CloseTheRailCornerAroundTheOpening()
        {
            foreach (var spec in TableSpec.All)
            {
                var shape = new TableShape(new TableGeometry(spec));
                for (int p = 0; p < 6; p++)
                {
                    var outline = shape.CapOutline(p);
                    var t = shape.CapTriangles(p);
                    double area = 0;
                    for (int i = 0; i < t.Length; i += 3) area += TableShape.Area(outline[t[i]], outline[t[i + 1]], outline[t[i + 2]]);
                    Assert.Greater(area, 0.002, $"{spec.Id} луза {p}");
                    // Вырез начинается на носу губки и не уже шара; проём лузы — от среза плиты.
                    var rim = shape.CapRim(p);
                    var opening = shape.Opening(p);
                    var drop = shape.Geometry.Drops[p];
                    Assert.GreaterOrEqual((rim[0] - rim[rim.Length - 1]).Length, spec.BallDiameter, spec.Id);
                    for (int jaw = 0; jaw < 2; jaw++)
                    {
                        var line = shape.Geometry.Lines[6 + 2 * p + jaw];
                        var end = (jaw == 0 ? rim[0] : rim[rim.Length - 1]).Horizontal;
                        var mouth = (jaw == 0 ? opening[0] : opening[opening.Length - 1]).Horizontal;
                        Assert.AreEqual(0, Vec3.Dot(end - line.Start, line.Normal), 1e-9, $"{spec.Id} луза {p}: край выреза на носу губки");
                        Assert.AreEqual(0, Vec3.Dot(mouth - line.Start, line.Normal), 1e-9, $"{spec.Id} луза {p}: проём на носу губки");
                        Assert.AreEqual(0, Vec3.Dot(mouth - drop.Start, drop.Normal), 1e-9, $"{spec.Id} луза {p}: проём от среза плиты");
                    }
                }
            }
        }

        [Test]
        public void CapPieces_SplitTheCapOnTheMiterWithoutLosingArea()
        {
            foreach (var spec in TableSpec.All)
            {
                var shape = new TableShape(new TableGeometry(spec));
                for (int p = 0; p < 6; p++)
                {
                    double whole = 0;
                    var t = shape.CapTriangles(p);
                    var outline = shape.CapOutline(p);
                    for (int i = 0; i < t.Length; i += 3) whole += TableShape.Area(outline[t[i]], outline[t[i + 1]], outline[t[i + 2]]);
                    double halves = 0;
                    var pieces = shape.CapPieces(p);
                    Assert.AreEqual(2, pieces.Length);
                    for (int half = 0; half < 2; half++)
                    {
                        var piece = pieces[half];
                        Assert.AreEqual(TableShape.RailOf(2 * p + half), piece.Rail, $"{spec.Id} луза {p}");
                        for (int i = 0; i < piece.Triangles.Length; i += 3)
                        {
                            double area = TableShape.Area(piece.Outline[piece.Triangles[i]], piece.Outline[piece.Triangles[i + 1]],
                                piece.Outline[piece.Triangles[i + 2]]);
                            Assert.Greater(area, 0, $"{spec.Id} луза {p}");
                            halves += area;
                        }
                    }
                    Assert.AreEqual(whole, halves, 1e-9, $"{spec.Id} луза {p}: половины «на ус» складываются в крышку");
                }
            }
        }

        [Test]
        public void AllTables_BuildFiniteShapes()
        {
            foreach (var spec in TableSpec.All)
            {
                var shape = new TableShape(new TableGeometry(spec));
                for (int rail = 0; rail < 6; rail++)
                    foreach (var row in shape.Rail(rail).Concat(shape.Cushion(rail)))
                        foreach (var p in row)
                            Assert.IsFalse(double.IsNaN(p.X + p.Y + p.Z) || double.IsInfinity(p.X + p.Y + p.Z), spec.Id);
            }
        }
    }
}
