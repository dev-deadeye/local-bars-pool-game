using LocalBarsPool.Rules;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class MatchStatsTests
    {
        private static Verdict Shot(int scored, bool foul = false)
        {
            var v = new Verdict { Foul = foul };
            for (int i = 0; i < scored; i++) v.Scored.Add(i + 1);
            return v;
        }

        [Test]
        public void RunCountsBallsWithinOneVisit()
        {
            var stats = new MatchStats();
            stats.Record(0, Shot(1), 0);
            stats.Record(0, Shot(2), 0);
            stats.Record(0, Shot(0), 1);   // промах — подход окончен
            stats.Record(1, Shot(1), 1);
            stats.Record(1, Shot(0), 0);
            stats.Record(0, Shot(1), 0);   // новый подход начинается с нуля
            var me = stats.Of(0);
            Assert.AreEqual(4, me.Shots);
            Assert.AreEqual(3, me.ScoringShots);
            Assert.AreEqual(4, me.Balls);
            Assert.AreEqual(3, me.BestRun);
            Assert.AreEqual(1, stats.Of(1).BestRun);
        }

        [Test]
        public void FoulCountsNoBallsAndEndsTheRun()
        {
            var stats = new MatchStats();
            stats.Record(0, Shot(2), 0);
            stats.Record(0, Shot(1, foul: true), 1);
            stats.Record(1, Shot(0), 0);
            stats.Record(0, Shot(1), 0);
            var me = stats.Of(0);
            Assert.AreEqual(1, me.Fouls);
            Assert.AreEqual(3, me.Balls);
            Assert.AreEqual(2, me.BestRun);
            Assert.AreEqual(2.0 / 3, me.Accuracy, 1e-9);
        }
    }
}
