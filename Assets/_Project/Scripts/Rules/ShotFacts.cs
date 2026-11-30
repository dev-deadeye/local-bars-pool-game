using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    /// <summary>Что было с шаром после соударения битка: касание борта, шара или пересечение центральной линии.</summary>
    public enum FactKind : byte { Rail, Ball, CenterLine }

    public readonly struct BallFact
    {
        public readonly double Time;
        public readonly FactKind Kind;
        public readonly int Ball;
        /// <summary>Rail — номер борта; Ball — второй шар; CenterLine — −1.</summary>
        public readonly int Other;

        public BallFact(double time, FactKind kind, int ball, int other)
        {
            Time = time;
            Kind = kind;
            Ball = ball;
            Other = other;
        }
    }

    /// <summary>
    /// Факты удара для судейства: первое касание битка, упавшие и вылетевшие шары, касания бортов и центральной линии.
    /// Центральная линия — X = 0; пересечения считаются точно по траекториям.
    /// </summary>
    public sealed class ShotFacts
    {
        public int CueBall { get; }
        /// <summary>Шар, которого биток коснулся первым, или −1.</summary>
        public int FirstContact { get; }
        public double FirstContactTime { get; }
        /// <summary>Упавшие шары (номер, луза) в порядке падения.</summary>
        public IReadOnlyList<(int ball, int pocket)> Pocketed => pocketed;
        public IReadOnlyList<int> OffTable => offTable;
        /// <summary>Касания бортов, шаров и центральной линии после первого касания, по времени.</summary>
        public IReadOnlyList<BallFact> AfterContact => after;

        private readonly List<(int ball, int pocket)> pocketed = new List<(int ball, int pocket)>();
        private readonly List<int> offTable = new List<int>();
        private readonly List<BallFact> after = new List<BallFact>();
        private readonly ShotResult result;
        private readonly TableGeometry geometry;
        private readonly double contact;

        public ShotFacts(ShotResult result, int cueBall, TableGeometry geometry)
        {
            this.result = result;
            this.geometry = geometry;
            CueBall = cueBall;
            var spec = geometry.Spec;
            double R = spec.BallRadius, above = spec.NoseHeight - R;
            contact = Math.Sqrt(R * R - above * above);

            FirstContact = -1;
            FirstContactTime = double.PositiveInfinity;
            foreach (var e in result.Events)
            {
                if (e.Type == ShotEventType.BallBall && FirstContact < 0 && (e.Ball == cueBall || e.Other == cueBall))
                {
                    FirstContact = e.Ball == cueBall ? e.Other : e.Ball;
                    FirstContactTime = e.Time;
                }
                if (e.Type == ShotEventType.Pocketed) pocketed.Add((e.Ball, e.Other));
                if (e.Type == ShotEventType.OffTable) offTable.Add(e.Ball);
            }
            if (FirstContact < 0) return;

            foreach (var e in result.Events)
            {
                if (e.Time < FirstContactTime) continue;
                if (e.Type == ShotEventType.Cushion || e.Type == ShotEventType.Jaw)
                    after.Add(new BallFact(e.Time, FactKind.Rail, e.Ball, e.Rail));
                else if (e.Type == ShotEventType.BallBall)
                {
                    after.Add(new BallFact(e.Time, FactKind.Ball, e.Ball, e.Other));
                    after.Add(new BallFact(e.Time, FactKind.Ball, e.Other, e.Ball));
                }
            }
            for (int ball = 0; ball < result.BallCount; ball++)
                foreach (double t in CenterCrossings(ball))
                    if (t >= FirstContactTime) after.Add(new BallFact(t, FactKind.CenterLine, ball, -1));
            after.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        /// <summary>Сколько разных шаров (кроме exclude) коснулись бортов после первого касания.</summary>
        public int BallsToRail(int exclude)
        {
            var seen = new HashSet<int>();
            foreach (var f in after)
                if (f.Kind == FactKind.Rail && f.Ball != exclude) seen.Add(f.Ball);
            return seen.Count;
        }

        public bool AnyRailAfterContact()
        {
            foreach (var f in after)
                if (f.Kind == FactKind.Rail) return true;
            return false;
        }

        public bool Crossed(int ball)
        {
            foreach (var f in after)
                if (f.Kind == FactKind.CenterLine && f.Ball == ball) return true;
            return false;
        }

        public bool WentOff(int ball) => offTable.Contains(ball);

        public bool WasPocketed(int ball)
        {
            foreach (var p in pocketed)
                if (p.ball == ball) return true;
            return false;
        }

        /// <summary>Положение шара в момент time.</summary>
        public Vec3 PositionAt(int ball, double time) => result.Sample(ball, time).Position;

        /// <summary>Борт, к которому шар стоит вплотную в момент time (неподвижен и касается носа), или −1.</summary>
        public int FrozenRail(int ball, double time)
        {
            var s = result.Sample(ball, time - 1e-9);
            if (s.Translating) return -1;
            for (int rail = 0; rail < 6; rail++)
            {
                var line = geometry.Lines[rail];
                double gap = Vec3.Dot(line.Normal, s.Position - line.Start) - contact;
                double along = Vec3.Dot(line.Direction, s.Position - line.Start);
                if (Math.Abs(gap) < 0.0005 && along >= 0 && along <= line.Length) return rail;
            }
            return -1;
        }

        // Моменты, когда центр шара пересекает X = 0: на каждом участке траектории X — квадратный многочлен.
        private IEnumerable<double> CenterCrossings(int ball)
        {
            var knots = result.Trajectory(ball);
            var model = result.Model;
            for (int k = 0; k < knots.Count; k++)
            {
                var s = knots[k].State;
                if (!s.Translating) continue;
                double start = knots[k].Time;
                double end = k + 1 < knots.Count ? knots[k + 1].Time : result.Duration;
                double a = 0.5 * model.Acceleration(s).X, b = s.Velocity.X, c = s.Position.X;
                foreach (double t in Roots(a, b, c))
                    if (t > 0 && t <= end - start) yield return start + t;
            }
        }

        private static IEnumerable<double> Roots(double a, double b, double c)
        {
            if (a == 0)
            {
                if (b != 0) yield return -c / b;
                yield break;
            }
            double disc = b * b - 4 * a * c;
            if (disc < 0) yield break;
            double q = -0.5 * (b + (b >= 0 ? Math.Sqrt(disc) : -Math.Sqrt(disc)));
            yield return q / a;
            if (q != 0) yield return c / q;
        }
    }
}
