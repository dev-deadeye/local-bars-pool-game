using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Событийная симуляция удара. Между событиями шары движутся по точным формулам (BallModel),
    /// следующее событие — столкновение, борт, губка, луза, приземление или смена режима — ищется
    /// как первый корень многочлена. Шага интегрирования нет, поэтому шары не проскакивают друг
    /// сквозь друга, а один и тот же удар всегда даёт один и тот же результат.
    /// Экземпляр не потокобезопасен: каждому потоку нужен свой симулятор.
    /// </summary>
    public sealed class ShotSimulator
    {
        /// <summary>Предохранитель от зацикливания: даже на разбое событий в десятки раз меньше.</summary>
        public const int MaxEvents = 20000;
        public const double MaxDuration = 120;

        private const double HopStart = 10 * Math.PI / 180, HopFull = 30 * Math.PI / 180;
        private const double PinchStart = 60 * Math.PI / 180, PinchFull = 80 * Math.PI / 180;

        private enum EventKind : byte { None, Transition, Line, Arc, Hole, OverLine, OverArc, Ball }

        private readonly TableGeometry geometry;
        private readonly BallModel model;
        private readonly double radius, gravity, nose, contact;

        private readonly ClusterContact clusterContact;
        private readonly List<int> cluster = new List<int>();

        private int count;
        private double latest;
        private BallState[] knots, scratch;
        private double[] knotTimes, transitionAt, tableAt, pairAt;
        private EventKind[] tableKind;
        private int[] tableIndex;
        private ShotResult result;

        public ShotSimulator(TableSpec spec, PhysicsParams physics)
        {
            geometry = new TableGeometry(spec);
            model = new BallModel(spec, physics);
            radius = model.Radius;
            gravity = physics.Gravity;
            nose = spec.NoseHeight;
            double above = nose - radius;
            contact = Math.Sqrt(radius * radius - above * above);
            clusterContact = new ClusterContact(model);
        }

        public TableGeometry Geometry => geometry;
        public BallModel Model => model;
        /// <summary>Расстояние по горизонтали от центра шара на сукне до носа борта в момент касания.</summary>
        public double ContactDistance => contact;

        /// <summary>Удар кием по шару cueBall и всё, что за ним последует.</summary>
        public ShotResult Simulate(IReadOnlyList<BallState> balls, int cueBall, in ShotParams shot, CueSpec cue)
        {
            if (balls == null) throw new ArgumentNullException(nameof(balls));
            if (cue == null) throw new ArgumentNullException(nameof(cue));
            if ((uint)cueBall >= (uint)balls.Count || !balls[cueBall].InPlay)
                throw new ArgumentException("Биток должен быть на столе.", nameof(cueBall));
            Validate(shot);

            Begin(balls);
            var s = knots[cueBall];
            bool miscue = Impacts.CueStrike(ref s, shot, cue, model);
            // Отскок от плиты после удара. При почти горизонтальном кие сукно гасит слабый удар вниз,
            // и биток не скачет на каждом сильном ударе; прыжок начинается с 30°. При крутом кие наклейка
            // прижимает шар к сукну: массе почти не подпрыгивает. Свободный отскок — от 30° до 60°.
            double rise = Math.Min(Math.Max((shot.Elevation - HopStart) / (HopFull - HopStart), 0), 1);
            double pinch = rise * Math.Min(Math.Max((PinchFull - shot.Elevation) / (PinchFull - PinchStart), 0), 1);
            double bounce = Impacts.TableBounce(ref s, model, model.Params.TableRestitution * pinch);
            model.Settle(ref s);
            SetKnot(cueBall, 0, s);
            result.Miscue = miscue;
            result.AddEvent(new ShotEvent(0, ShotEventType.CueStrike, cueBall, -1, s.Velocity.Length));
            if (bounce > 0) result.AddEvent(new ShotEvent(0, ShotEventType.TableBounce, cueBall, -1, bounce));
            return Run();
        }

        /// <summary>Досчитывает движение шаров из заданных скоростей, без удара кием.</summary>
        public ShotResult Simulate(IReadOnlyList<BallState> balls)
        {
            if (balls == null) throw new ArgumentNullException(nameof(balls));
            Begin(balls);
            return Run();
        }

        private static void Validate(in ShotParams shot)
        {
            if (!(shot.Speed > 0) || double.IsInfinity(shot.Speed))
                throw new ArgumentOutOfRangeException(nameof(shot), "Скорость кия должна быть положительной.");
            if (!(shot.Elevation >= 0 && shot.Elevation < Math.PI / 2))
                throw new ArgumentOutOfRangeException(nameof(shot), "Наклон кия должен быть в [0, 90°).");
            if (double.IsNaN(shot.Heading) || double.IsInfinity(shot.Heading))
                throw new ArgumentOutOfRangeException(nameof(shot), "Направление кия не задано.");
            if (!(shot.SideOffset * shot.SideOffset + shot.HeightOffset * shot.HeightOffset < 1))
                throw new ArgumentOutOfRangeException(nameof(shot), "Точка удара должна быть на шаре.");
        }

        private void Begin(IReadOnlyList<BallState> balls)
        {
            count = balls.Count;
            knots = new BallState[count];
            scratch = new BallState[count];
            latest = 0;
            knotTimes = new double[count];
            transitionAt = new double[count];
            tableAt = new double[count];
            tableKind = new EventKind[count];
            tableIndex = new int[count];
            pairAt = new double[count * count];
            result = new ShotResult(model, count);
            for (int i = 0; i < count; i++)
            {
                var s = balls[i];
                model.Settle(ref s);
                SetKnot(i, 0, s);
            }
        }

        private ShotResult Run()
        {
            for (int i = 0; i < count; i++) RefreshBall(i, 0);
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                    pairAt[i * count + j] = PairTime(i, j, 0);

            double now = 0;
            int events = 0;
            while (true)
            {
                double best = double.PositiveInfinity;
                var kind = EventKind.None;
                int a = -1, b = -1;
                for (int i = 0; i < count; i++)
                {
                    if (transitionAt[i] < best) { best = transitionAt[i]; kind = EventKind.Transition; a = i; }
                    if (tableAt[i] < best) { best = tableAt[i]; kind = tableKind[i]; a = i; }
                    for (int j = i + 1; j < count; j++)
                    {
                        double t = pairAt[i * count + j];
                        if (t < best) { best = t; kind = EventKind.Ball; a = i; b = j; }
                    }
                }
                if (kind == EventKind.None) break;
                if (++events > MaxEvents || best > MaxDuration)
                {
                    result.Truncated = true;
                    break;
                }
                now = best;
                latest = Math.Max(latest, now);
                Handle(kind, a, b, now);
            }

            var final = new BallState[count];
            for (int i = 0; i < count; i++) final[i] = StateAt(i, latest);
            result.Finish(latest, final);
            return result;
        }

        private void Handle(EventKind kind, int a, int b, double now)
        {
            switch (kind)
            {
                case EventKind.Transition:
                {
                    var s = StateAt(a, now);
                    if (s.Motion == BallMotion.Airborne)
                    {
                        s.Position = new Vec3(s.Position.X, s.Position.Y, radius);
                        double speed = Impacts.TableBounce(ref s, model);
                        model.Settle(ref s);
                        result.AddEvent(new ShotEvent(now, ShotEventType.TableBounce, a, -1, speed));
                    }
                    else model.Transition(ref s);
                    SetKnot(a, now, s);
                    Refresh(a, now);
                    break;
                }
                case EventKind.Line:
                case EventKind.Arc:
                {
                    var s = StateAt(a, now);
                    int index = tableIndex[a];
                    Vec3 normal;
                    ShotEventType type;
                    int other, rail;
                    if (kind == EventKind.Line)
                    {
                        var line = geometry.lines[index];
                        normal = line.Normal;
                        type = line.Pocket < 0 ? ShotEventType.Cushion : ShotEventType.Jaw;
                        other = line.Pocket < 0 ? index : line.Pocket;
                        rail = line.Pocket < 0 ? index : TableGeometry.RailOfJaw(index - 6);
                    }
                    else
                    {
                        var arc = geometry.arcs[index];
                        normal = (s.Position - arc.Center).Horizontal.Normalized();
                        type = ShotEventType.Jaw;
                        other = arc.Pocket;
                        rail = TableGeometry.RailOfJaw(index);
                    }
                    double speed = Impacts.Cushion(ref s, normal, nose, model,
                        type == ShotEventType.Jaw ? model.Params.JawRestitution : model.Params.CushionRestitution);
                    model.Settle(ref s);
                    result.AddEvent(new ShotEvent(now, type, a, other, speed, rail));
                    SetKnot(a, now, s);
                    Refresh(a, now);
                    break;
                }
                case EventKind.Hole:
                case EventKind.OverLine:
                case EventKind.OverArc:
                {
                    var s = StateAt(a, now);
                    bool pocketed = kind == EventKind.Hole;
                    s.Motion = pocketed ? BallMotion.Pocketed : BallMotion.OffTable;
                    result.AddEvent(new ShotEvent(now, pocketed ? ShotEventType.Pocketed : ShotEventType.OffTable,
                        a, pocketed ? tableIndex[a] : -1, s.Velocity.Length));
                    SetKnot(a, now, s);
                    Refresh(a, now);
                    break;
                }
                case EventKind.Ball:
                {
                    var sa = StateAt(a, now);
                    var sb = StateAt(b, now);
                    if (GatherCluster(a, b, sa, sb, now))
                    {
                        ResolveCluster(now);
                        break;
                    }
                    double speed = Impacts.BallBall(ref sa, ref sb, model);
                    model.Settle(ref sa);
                    model.Settle(ref sb);
                    result.AddEvent(new ShotEvent(now, ShotEventType.BallBall, a, b, speed));
                    SetKnot(a, now, sa);
                    SetKnot(b, now, sb);
                    RefreshBall(a, now);
                    RefreshBall(b, now);
                    RefreshPairs(a, now);
                    RefreshPairs(b, now);
                    break;
                }
            }
        }

        // Соседи ближе, чем шар пройдёт за время удара, ударятся одновременно: собираем такую группу.
        private bool GatherCluster(int a, int b, in BallState sa, in BallState sb, double now)
        {
            if (sa.Motion == BallMotion.Airborne || sb.Motion == BallMotion.Airborne) return false;
            double approach = Vec3.Dot(sa.Velocity - sb.Velocity, (sb.Position - sa.Position).Normalized());
            double reach = Math.Max(approach, 0) * ClusterContact.OverlapWindow;
            cluster.Clear();
            cluster.Add(a);
            cluster.Add(b);
            for (int k = 0; k < cluster.Count; k++)
            {
                var centre = StateAt(cluster[k], now).Position;
                for (int j = 0; j < count; j++)
                {
                    if (cluster.Contains(j)) continue;
                    var sj = StateAt(j, now);
                    if (sj.InPlay && sj.Motion != BallMotion.Airborne && (sj.Position - centre).Length - 2 * radius < reach)
                        cluster.Add(j);
                }
            }
            return cluster.Count > 2;
        }

        private void ResolveCluster(double now)
        {
            foreach (int m in cluster) scratch[m] = StateAt(m, now);
            double end = now + clusterContact.Resolve(scratch, cluster, now, result);
            latest = Math.Max(latest, end);
            foreach (int m in cluster)
            {
                var s = scratch[m];
                model.Settle(ref s);
                SetKnot(m, end, s);
            }
            foreach (int m in cluster) RefreshBall(m, end);
            foreach (int m in cluster) RefreshPairs(m, end);
        }

        private BallState StateAt(int i, double time) => model.Evolve(knots[i], time - knotTimes[i]);

        private void SetKnot(int i, double time, in BallState s)
        {
            knots[i] = s;
            knotTimes[i] = time;
            result.AddKnot(i, time, s);
        }

        private void Refresh(int i, double now)
        {
            RefreshBall(i, now);
            RefreshPairs(i, now);
        }

        private void RefreshBall(int i, double now)
        {
            var s = StateAt(i, now);
            tableAt[i] = double.PositiveInfinity;
            tableKind[i] = EventKind.None;
            transitionAt[i] = s.InPlay ? now + model.TimeToTransition(s) : double.PositiveInfinity;
            if (!s.Translating) return;
            FindTableEvent(s, transitionAt[i] - now, out double tau, out var kind, out int index);
            if (kind == EventKind.None) return;
            tableAt[i] = now + tau;
            tableKind[i] = kind;
            tableIndex[i] = index;
        }

        private void RefreshPairs(int i, double now)
        {
            for (int j = 0; j < count; j++)
            {
                if (j == i) continue;
                int lo = Math.Min(i, j), hi = Math.Max(i, j);
                pairAt[lo * count + hi] = PairTime(lo, hi, now);
            }
        }

        // ---------- Поиск событий. Все времена ниже — от текущего момента. ----------

        private double PairTime(int i, int j, double now)
        {
            // После группового удара узлы шаров группы позже now: отсчёт ведём от самого позднего узла.
            now = Math.Max(now, Math.Max(knotTimes[i], knotTimes[j]));
            var a = StateAt(i, now);
            var b = StateAt(j, now);
            if (!a.InPlay || !b.InPlay || (!a.Translating && !b.Translating)) return double.PositiveInfinity;
            double horizon = Math.Min(a.Translating ? transitionAt[i] : double.PositiveInfinity,
                b.Translating ? transitionAt[j] : double.PositiveInfinity) - now;

            var d0 = b.Position - a.Position;
            var d1 = b.Velocity - a.Velocity;
            var d2 = (model.Acceleration(b) - model.Acceleration(a)) * 0.5;
            double diameter = 2 * radius;
            Span<double> c = stackalloc double[5];
            c[0] = d0.LengthSquared - diameter * diameter;
            c[1] = 2 * Vec3.Dot(d0, d1);
            c[2] = d1.LengthSquared + 2 * Vec3.Dot(d0, d2);
            c[3] = 2 * Vec3.Dot(d1, d2);
            c[4] = d2.LengthSquared;
            if (c[0] <= 0 && Approaching(c)) return now;
            return now + FirstCrossing(c, 4, horizon);
        }

        private void FindTableEvent(in BallState s, double horizon, out double best, out EventKind kind, out int index)
        {
            best = double.PositiveInfinity;
            kind = EventKind.None;
            index = -1;
            bool air = s.Motion == BallMotion.Airborne;
            var acc = model.Acceleration(s);

            var lines = geometry.lines;
            for (int k = 0; k < lines.Length; k++)
            {
                double t = air ? LineHitInAir(s, lines[k], horizon) : LineHit(s, acc, lines[k], horizon);
                if (t < best) { best = t; kind = EventKind.Line; index = k; }
                if (!air) continue;
                t = CenterCrossing(s, acc, lines[k], horizon, false);
                if (t < best) { best = t; kind = EventKind.OverLine; index = k; }
            }

            var arcs = geometry.arcs;
            for (int k = 0; k < arcs.Length; k++)
            {
                var q0 = (s.Position - arcs[k].Center).Horizontal;
                double t = air
                    ? ArcHitInAir(s, q0, arcs[k].Radius, horizon)
                    : CircleEntry(q0, s.Velocity.Horizontal, acc.Horizontal * 0.5, arcs[k].Radius + contact, horizon, false);
                if (t < best) { best = t; kind = EventKind.Arc; index = k; }
                if (!air) continue;
                t = CircleEntry(q0, s.Velocity.Horizontal, Vec3.Zero, arcs[k].Radius, horizon, true);
                if (t < best) { best = t; kind = EventKind.OverArc; index = k; }
            }

            var drops = geometry.drops;
            for (int k = 0; k < drops.Length; k++)
            {
                double t = CenterCrossing(s, acc, drops[k], horizon, true);
                if (t < best) { best = t; kind = EventKind.Hole; index = k; }
            }
        }

        // Шар на сукне и прямой нос: центр подходит к линии на расстояние contact.
        private double LineHit(in BallState s, Vec3 acc, in CushionLine line, double horizon)
        {
            Span<double> c = stackalloc double[3];
            c[0] = Vec3.Dot(line.Normal, s.Position - line.Start) - contact;
            c[1] = Vec3.Dot(line.Normal, s.Velocity);
            c[2] = 0.5 * Vec3.Dot(line.Normal, acc);
            if (c[0] <= 0 && Approaching(c) && Within(line, s.Position)) return 0;
            Span<double> roots = stackalloc double[Poly.MaxDegree];
            int k = Poly.DownCrossings(c, 2, 0, horizon, roots);
            for (int r = 0; r < k; r++)
                if (Within(line, s.Position + s.Velocity * roots[r] + acc * (0.5 * roots[r] * roots[r])))
                    return roots[r];
            return double.PositiveInfinity;
        }

        // Шар в полёте и прямой нос: расстояние от центра до линии носа в пространстве равно радиусу.
        private double LineHitInAir(in BallState s, in CushionLine line, double horizon)
        {
            double s0 = Vec3.Dot(line.Normal, s.Position - line.Start), s1 = Vec3.Dot(line.Normal, s.Velocity);
            double z0 = s.Position.Z - nose, z1 = s.Velocity.Z, z2 = -0.5 * gravity;
            Span<double> c = stackalloc double[5];
            c[0] = s0 * s0 + z0 * z0 - radius * radius;
            c[1] = 2 * (s0 * s1 + z0 * z1);
            c[2] = s1 * s1 + z1 * z1 + 2 * z0 * z2;
            c[3] = 2 * z1 * z2;
            c[4] = z2 * z2;
            if (c[0] <= 0 && Approaching(c) && s0 > 0 && Within(line, s.Position)) return 0;
            Span<double> roots = stackalloc double[Poly.MaxDegree];
            int k = Poly.DownCrossings(c, 4, 0, horizon, roots);
            for (int r = 0; r < k; r++)
                if (s0 + s1 * roots[r] > 0 && Within(line, s.Position + s.Velocity * roots[r]))
                    return roots[r];
            return double.PositiveInfinity;
        }

        // Шар в полёте и закругление губки: ((ρ − r)² + Z² − R²)·((ρ + r)² + Z² − R²) — многочлен 8-й степени,
        // первый его переход через ноль — касание ближней стороны дуги.
        private double ArcHitInAir(in BallState s, Vec3 q0, double arcRadius, double horizon)
        {
            var q1 = s.Velocity.Horizontal;
            Span<double> rho2 = stackalloc double[3];
            rho2[0] = q0.LengthSquared;
            rho2[1] = 2 * Vec3.Dot(q0, q1);
            rho2[2] = q1.LengthSquared;
            Span<double> z = stackalloc double[3];
            z[0] = s.Position.Z - nose;
            z[1] = s.Velocity.Z;
            z[2] = -0.5 * gravity;
            Span<double> e = stackalloc double[5];
            Poly.Multiply(z, 2, z, 2, e);
            for (int k = 0; k <= 2; k++) e[k] += rho2[k];
            e[0] += arcRadius * arcRadius - radius * radius;
            Span<double> c = stackalloc double[9];
            Poly.Multiply(e, 4, e, 4, c);
            for (int k = 0; k <= 2; k++) c[k] -= 4 * arcRadius * arcRadius * rho2[k];
            if (c[0] <= 0 && Approaching(c)) return 0;
            return FirstCrossing(c, 8, horizon);
        }

        // Центр шара пересекает линию в сторону от поля: за срезом плиты шар падает в лузу,
        // а над носом борта (в полёте, не задев его) улетает со стола.
        private static double CenterCrossing(in BallState s, Vec3 acc, in CushionLine line, double horizon, bool beyondCounts)
        {
            Span<double> c = stackalloc double[3];
            c[0] = Vec3.Dot(line.Normal, s.Position - line.Start);
            c[1] = Vec3.Dot(line.Normal, s.Velocity);
            c[2] = 0.5 * Vec3.Dot(line.Normal, acc);
            if (beyondCounts && c[0] <= 0 && Within(line, s.Position)) return 0;
            Span<double> roots = stackalloc double[Poly.MaxDegree];
            int k = Poly.DownCrossings(c, 2, 0, horizon, roots);
            for (int r = 0; r < k; r++)
                if (Within(line, s.Position + s.Velocity * roots[r] + acc * (0.5 * roots[r] * roots[r])))
                    return roots[r];
            return double.PositiveInfinity;
        }

        // Точка q(t) = q0 + q1·t + q2·t² входит в круг радиуса r.
        private static double CircleEntry(Vec3 q0, Vec3 q1, Vec3 q2, double r, double horizon, bool insideCounts)
        {
            Span<double> c = stackalloc double[5];
            c[0] = q0.LengthSquared - r * r;
            c[1] = 2 * Vec3.Dot(q0, q1);
            c[2] = q1.LengthSquared + 2 * Vec3.Dot(q0, q2);
            c[3] = 2 * Vec3.Dot(q1, q2);
            c[4] = q2.LengthSquared;
            if (c[0] <= 0 && (insideCounts || Approaching(c))) return 0;
            return FirstCrossing(c, 4, horizon);
        }

        private static double FirstCrossing(ReadOnlySpan<double> c, int degree, double horizon)
        {
            Span<double> roots = stackalloc double[Poly.MaxDegree];
            return Poly.DownCrossings(c, degree, 0, horizon, roots) > 0 ? roots[0] : double.PositiveInfinity;
        }

        // Расстояние сейчас на касании и уменьшается: по скорости или, при нулевой скорости, по ускорению.
        private static bool Approaching(ReadOnlySpan<double> c) => c[1] < 0 || (c[1] == 0 && c[2] < 0);

        private static bool Within(in CushionLine line, Vec3 p)
        {
            double along = Vec3.Dot(line.Direction, p - line.Start);
            return along >= 0 && along <= line.Length;
        }
    }
}
