using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Удары в плотной группе шаров: пирамида на разбое, шары вплотную. Удар шаров длится ~0,3 мс, и если
    /// соседи стоят ближе, чем шар проходит за это время, удары перекрываются. Мгновенная модель «по очереди»
    /// тогда гонит весь импульс по одной цепочке. Здесь контакты упругие по Герцу с вязкостью Цудзи
    /// (восстановление не зависит от скорости) и считаются малым шагом, пока группа не разойдётся.
    /// </summary>
    internal sealed class ClusterContact
    {
        /// <summary>Порядок длительности удара шаров, с: соседи ближе v·OverlapWindow попадут в группу.</summary>
        public const double OverlapWindow = 5e-4;

        // Фенольная смола: модуль Юнга и коэффициент Пуассона. Дают удар ~0,3 мс, как в замерах.
        private const double Young = 5.4e9, Poisson = 0.35;
        private const double Step = 2e-6;
        private const int StepLimit = 25000;
        private const double OverlapTolerance = 1e-9;

        private readonly BallModel model;
        private readonly double stiffness;
        private readonly double damping;

        public ClusterContact(BallModel model)
        {
            this.model = model;
            double eStar = Young / (2 * (1 - Poisson * Poisson));
            stiffness = 4.0 / 3.0 * eStar * Math.Sqrt(model.Radius / 2);
            damping = CalibrateDamping(model.Params.BallRestitution) * Math.Sqrt(model.Mass / 2 * stiffness);
        }

        /// <summary>
        /// Считает контакты внутри группы members, меняя states на месте, и пишет в result касания шаров.
        /// </summary>
        /// <returns>Сколько секунд длились удары.</returns>
        public double Resolve(BallState[] states, List<int> members, double start, ShotResult result)
        {
            int n = members.Count;
            double R = model.Radius, mass = model.Mass, inertia = model.Inertia, diameter = 2 * R;
            var p = new Vec3[n];
            var v = new Vec3[n];
            var w = new Vec3[n];
            var force = new Vec3[n];
            var torque = new Vec3[n];
            var touching = new bool[n * n];
            for (int k = 0; k < n; k++)
            {
                p[k] = states[members[k]].Position;
                v[k] = states[members[k]].Velocity.Horizontal;
                w[k] = states[members[k]].AngularVelocity;
            }

            int step = 0;
            for (; step < StepLimit; step++)
            {
                bool compressed = false, closing = false;
                for (int k = 0; k < n; k++)
                {
                    force[k] = Vec3.Zero;
                    torque[k] = Vec3.Zero;
                }
                for (int i = 0; i < n; i++)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        var d = p[j] - p[i];
                        double distance = d.Length;
                        var normal = d / distance;
                        double overlap = diameter - distance;
                        if (overlap <= OverlapTolerance)
                        {
                            touching[i * n + j] = false;
                            double approach = Vec3.Dot(v[i] - v[j], normal);
                            if (approach > 0 && -overlap < approach * OverlapWindow) closing = true;
                            continue;
                        }
                        compressed = true;
                        var g = v[i] - v[j] + Vec3.Cross(w[i] + w[j], normal) * R;
                        double rate = Vec3.Dot(g, normal);
                        if (!touching[i * n + j])
                        {
                            touching[i * n + j] = true;
                            result.AddEvent(new ShotEvent(start + step * Step, ShotEventType.BallBall,
                                members[i], members[j], Math.Max(rate, 0)));
                        }
                        double fn = stiffness * overlap * Math.Sqrt(overlap) + damping * Math.Sqrt(Math.Sqrt(overlap)) * rate;
                        if (fn <= 0) continue;
                        var f = normal * fn;
                        var slip = g - normal * rate;
                        double slipSpeed = slip.Length;
                        if (slipSpeed > 1e-12)
                        {
                            // Трение как в мгновенной модели, но не больше, чем остановит проскальзывание за шаг.
                            double ft = Math.Min(Impacts.BallFriction(slipSpeed) * fn, mass * slipSpeed / (7 * Step));
                            f += slip * (ft / slipSpeed);
                        }
                        force[i] -= f;
                        force[j] += f;
                        var spin = Vec3.Cross(normal, f) * -R;
                        torque[i] += spin;
                        torque[j] += spin;
                    }
                }
                if (!compressed && !closing) break;
                // Вертикальную часть трения принимает плита, она меняет только вращение.
                for (int k = 0; k < n; k++)
                {
                    v[k] += force[k].Horizontal * (Step / mass);
                    w[k] += torque[k] * (Step / inertia);
                    p[k] += v[k] * Step;
                }
            }

            for (int k = 0; k < n; k++)
            {
                ref var s = ref states[members[k]];
                s.Position = new Vec3(p[k].X, p[k].Y, R);
                s.Velocity = v[k];
                s.AngularVelocity = w[k];
            }
            return step * Step;
        }

        // Подбирает вязкость так, чтобы при лобовом ударе тем же шагом вышел нужный коэффициент восстановления.
        private double CalibrateDamping(double restitution)
        {
            double lo = 0, hi = 4;
            for (int i = 0; i < 50; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (HeadOnRestitution(mid) > restitution) lo = mid;
                else hi = mid;
            }
            return 0.5 * (lo + hi);
        }

        private double HeadOnRestitution(double alpha)
        {
            double reduced = model.Mass / 2, eta = alpha * Math.Sqrt(reduced * stiffness);
            double overlap = 0, rate = 1;
            for (int i = 0; i < StepLimit; i++)
            {
                double f = overlap > 0
                    ? Math.Max(stiffness * overlap * Math.Sqrt(overlap) + eta * Math.Sqrt(Math.Sqrt(overlap)) * rate, 0)
                    : 0;
                rate -= f / reduced * Step;
                overlap += rate * Step;
                if (overlap <= 0 && rate < 0) return -rate;
            }
            return 0;
        }
    }
}
