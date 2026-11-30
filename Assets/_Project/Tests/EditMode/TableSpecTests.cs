using LocalBarsPool.Physics;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class TableSpecTests
    {
        [Test]
        public void PoolTables_KeepTwoToOneRatio()
        {
            Assert.AreEqual(2.0, TableSpec.Pool9Ft.PlayLength / TableSpec.Pool9Ft.PlayWidth, 1e-9);
            Assert.AreEqual(2.0, TableSpec.Pool8Ft.PlayLength / TableSpec.Pool8Ft.PlayWidth, 1e-9);
        }

        [Test]
        public void Pool9Ft_MatchesWpaInMillimetres()
        {
            Assert.AreEqual(2.540, TableSpec.Pool9Ft.PlayLength, 1e-6);
            Assert.AreEqual(0.05715, TableSpec.Pool9Ft.BallDiameter, 1e-6);
        }

        [Test]
        public void Pyramid_PocketsAreBarelyWiderThanBall()
        {
            // Особенность пирамиды: угловая луза шире шара лишь на ~4,5 мм.
            var t = TableSpec.Pyramid12Ft;
            Assert.Greater(t.CornerPocket.Mouth, t.BallDiameter);
            Assert.Less(t.CornerPocket.Mouth - t.BallDiameter, 0.006);
        }
    }
}
