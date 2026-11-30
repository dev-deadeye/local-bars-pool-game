using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;

namespace LocalBarsPool.Bots
{
    /// <summary>Прямой удар в лузу: каким шаром, какой шар, в какую лузу и насколько он лёгкий.</summary>
    public readonly struct PotLine
    {
        public readonly int Cue, Ball, Pocket;
        /// <summary>Курс кия на призрак битка, рад.</summary>
        public readonly double Heading;
        /// <summary>Угол резки, рад: 0 — шар в шар.</summary>
        public readonly double Cut;
        /// <summary>Расстояние битка до призрака, м.</summary>
        public readonly double Distance;
        /// <summary>Допуск курса кия, рад: на столько можно ошибиться и всё равно забить.</summary>
        public readonly double Tolerance;
        /// <summary>Шанс забить при данной ошибке прицела, 0–1.</summary>
        public readonly double Chance;
        /// <summary>Куда должен уйти прицельный шар (точка в лузе).</summary>
        public readonly Vec3 Target;

        public PotLine(int cue, int ball, int pocket, double heading, double cut, double distance, double tolerance, double chance,
                       Vec3 target)
        {
            Cue = cue;
            Ball = ball;
            Pocket = pocket;
            Heading = heading;
            Cut = cut;
            Distance = distance;
            Tolerance = tolerance;
            Chance = chance;
            Target = target;
        }
    }

    /// <summary>
    /// Быстрая геометрия без симуляции: прямые удары в лузы и шанс их забить. Бот по ней выбирает, какие удары
    /// проверять симуляцией, и оценивает позицию после удара — свою и соперника.
    /// </summary>
    public static class Pots
    {
        /// <summary>Самая резкая резка, которую ещё рассматриваем.</summary>
        public const double MaxCut = 80 * Math.PI / 180;
        /// <summary>Где игрок ставит биток с руки: прямо за призраком на таком расстоянии, м.</summary>
        public const double HandDistance = 0.35;

        /// <summary>Точка прицеливания в лузе: середина среза плиты на оси лузы.</summary>
        public static Vec3 Target(FrameRules frame, int pocket)
        {
            var drop = frame.Geometry.Drops[pocket];
            var mid = (drop.Start + drop.End) * 0.5;
            return new Vec3(mid.X, mid.Y, frame.Spec.BallRadius);
        }

        /// <summary>Можно ли игроку player забивать шар ball (8-ball: заказать; пирамида: любой).</summary>
        public static bool Legal(FrameRules frame, int player, int ball) =>
            frame is EightBall eight ? eight.Callable(player, ball) : frame.Balls[ball].InPlay;

        /// <summary>Шары, которыми можно бить: в свободной пирамиде после разбоя любой, иначе один.</summary>
        public static IEnumerable<int> CueBalls(FrameRules frame)
        {
            if (!frame.AnyCueBall)
            {
                yield return frame.DefaultCueBall;
                yield break;
            }
            for (int i = 0; i < frame.Balls.Length; i++)
                if (frame.Balls[i].InPlay) yield return i;
        }

        /// <summary>Все прямые удары в лузу для игрока player в позиции balls, σ — ошибка прицела, рад.</summary>
        public static void Find(FrameRules frame, IReadOnlyList<BallState> balls, int player, double sigma, List<PotLine> into)
        {
            double R = frame.Spec.BallRadius;
            foreach (int c in CueBalls(frame))
            {
                if (!balls[c].InPlay) continue;
                var cue = balls[c].Position;
                for (int o = 0; o < balls.Count; o++)
                {
                    if (o == c || !balls[o].InPlay || !Legal(frame, player, o)) continue;
                    var ball = balls[o].Position;
                    for (int p = 0; p < 6; p++)
                    {
                        var target = Target(frame, p);
                        var dir = Flat(target - ball);
                        double d2 = dir.Length;
                        if (d2 < 1e-6) continue;
                        dir /= d2;
                        var ghost = ball - dir * (2 * R);
                        var path = Flat(ghost - cue);
                        double d1 = path.Length;
                        if (d1 < 1e-6) continue;
                        double cut = Angle(path, dir);
                        if (cut > MaxCut) continue;
                        double margin = Margin(frame, p, dir);
                        if (margin <= 0 || !Clear(balls, cue, ghost, c, o, R) || !Clear(balls, ball, target, o, c, R)) continue;
                        double tolerance = Tolerance(margin, R, cut, d1, d2);
                        into.Add(new PotLine(c, o, p, Math.Atan2(path.Y, path.X), cut, d1, tolerance, Chance(tolerance, sigma), target));
                    }
                }
            }
        }

        /// <summary>Лучший шанс забить для игрока, который сейчас бьёт.</summary>
        public static double Best(FrameRules frame, int player, double sigma)
        {
            if (frame.Placement != CueBallPlacement.None) return BestInHand(frame, player, sigma);
            var lines = new List<PotLine>();
            Find(frame, frame.Balls, player, sigma, lines);
            double best = 0;
            foreach (var line in lines) best = Math.Max(best, line.Chance);
            return best;
        }

        /// <summary>Биток в руке: лучший прямой удар, если поставить биток за призраком (в разрешённой зоне).</summary>
        public static double BestInHand(FrameRules frame, int player, double sigma)
        {
            double R = frame.Spec.BallRadius, best = 0;
            int c = frame.DefaultCueBall;
            for (int o = 0; o < frame.Balls.Length; o++)
            {
                if (o == c || !frame.Balls[o].InPlay || !Legal(frame, player, o)) continue;
                var ball = frame.Balls[o].Position;
                for (int p = 0; p < 6; p++)
                {
                    var target = Target(frame, p);
                    var dir = Flat(target - ball);
                    double d2 = dir.Length;
                    dir /= d2;
                    var ghost = ball - dir * (2 * R);
                    var spot = ghost - dir * HandDistance;
                    double margin = Margin(frame, p, dir);
                    if (margin <= 0 || !frame.CanPlace(c, spot.X, spot.Y)) continue;
                    if (!Clear(frame.Balls, spot, ghost, c, o, R) || !Clear(frame.Balls, ball, target, o, c, R)) continue;
                    best = Math.Max(best, Chance(Tolerance(margin, R, 0, HandDistance, d2), sigma));
                }
            }
            return best;
        }

        /// <summary>
        /// Допуск курса кия: допуск прицельного шара в лузе margin пересчитываем в угол кия.
        /// Ошибка курса ε сдвигает призрак на d1·ε, а прицельный шар уходит на d1·ε / (2R·cos резки).
        /// </summary>
        public static double Tolerance(double margin, double R, double cut, double d1, double d2) =>
            margin * 2 * R * Math.Cos(cut) / (Math.Max(d1, R) * Math.Max(d2, R));

        /// <summary>Шанс уложиться в допуск при нормальной ошибке курса σ.</summary>
        public static double Chance(double tolerance, double sigma) => Erf(tolerance / (sigma * Math.Sqrt(2)));

        /// <summary>
        /// На сколько прицельный шар может уйти вбок от центра лузы и всё равно упасть, м.
        /// Створ, видимый под углом подхода, минус шар; плюс немного за счёт губок, которые подправляют шар.
        /// </summary>
        public static double Margin(FrameRules frame, int pocket, Vec3 direction)
        {
            var shape = pocket == 1 || pocket == 4 ? frame.Spec.SidePocket : frame.Spec.CornerPocket;
            var axis = -frame.Geometry.Drops[pocket].Normal;
            double cos = Vec3.Dot(direction, axis);
            if (cos < Math.Cos(70 * Math.PI / 180)) return 0;
            double ball = frame.Spec.BallDiameter;
            return 0.5 * (shape.Mouth * cos - ball) + 0.25 * (shape.Mouth - ball) * cos;
        }

        /// <summary>Отрезок from→to свободен для шара: никакой другой шар (кроме a и b) не ближе 2R к нему.</summary>
        public static bool Clear(IReadOnlyList<BallState> balls, Vec3 from, Vec3 to, int a, int b, double R)
        {
            var seg = Flat(to - from);
            double length2 = seg.LengthSquared;
            for (int i = 0; i < balls.Count; i++)
            {
                if (i == a || i == b || !balls[i].InPlay) continue;
                var rel = Flat(balls[i].Position - from);
                double t = length2 > 0 ? Math.Min(Math.Max(Vec3.Dot(rel, seg) / length2, 0), 1) : 0;
                if ((rel - seg * t).LengthSquared < (2 * R - 1e-4) * (2 * R - 1e-4)) return false;
            }
            return true;
        }

        public static Vec3 Flat(Vec3 v) => new Vec3(v.X, v.Y, 0);

        public static double Angle(Vec3 a, Vec3 b) =>
            Math.Acos(Math.Max(-1, Math.Min(1, Vec3.Dot(a, b) / (a.Length * b.Length))));

        /// <summary>Функция ошибок (Абрамовиц — Стиган 7.1.26, точность 1,5e-7).</summary>
        public static double Erf(double x)
        {
            double sign = Math.Sign(x);
            x = Math.Abs(x);
            double t = 1 / (1 + 0.3275911 * x);
            double y = 1 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
            return sign * y;
        }
    }
}
