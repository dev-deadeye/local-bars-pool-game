using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Движение одного шара между событиями. В каждом режиме ускорение постоянно, поэтому положение —
    /// многочлен второй степени от времени, и момент касания ищется точно, без шага интегрирования.
    /// Формулы скольжения и качения — по Alciatore, «Pool and Billiards Physics Principles».
    /// </summary>
    public sealed class BallModel
    {
        /// <summary>Отскок от плиты медленнее этой скорости гасится, шар остаётся на сукне, м/с.</summary>
        public const double SettleSpeed = 0.1;
        private const double Eps = 1e-9;

        public double Radius { get; }
        public double Mass { get; }
        public double Inertia { get; }
        public PhysicsParams Params { get; }

        public BallModel(double radius, double mass, PhysicsParams physics)
        {
            Radius = radius;
            Mass = mass;
            Inertia = 0.4 * mass * radius * radius;
            Params = physics ?? throw new ArgumentNullException(nameof(physics));
        }

        public BallModel(TableSpec spec, PhysicsParams physics) : this(spec.BallRadius, spec.BallMass, physics) { }

        /// <summary>Скорость точки касания шара с сукном.</summary>
        public Vec3 Slip(in BallState s) =>
            new Vec3(s.Velocity.X - Radius * s.AngularVelocity.Y, s.Velocity.Y + Radius * s.AngularVelocity.X, 0);

        public Vec3 Acceleration(in BallState s)
        {
            switch (s.Motion)
            {
                case BallMotion.Sliding: return Slip(s).Normalized() * (-Params.SlidingFriction * Params.Gravity);
                case BallMotion.Rolling: return s.Velocity.Normalized() * (-Params.RollingFriction * Params.Gravity);
                case BallMotion.Airborne: return new Vec3(0, 0, -Params.Gravity);
                default: return Vec3.Zero;
            }
        }

        /// <summary>Состояние через t секунд, если режим движения за это время не меняется.</summary>
        public BallState Evolve(in BallState s, double t)
        {
            var r = s;
            switch (s.Motion)
            {
                case BallMotion.Sliding:
                {
                    // Направление проскальзывания при скольжении не меняется, путь — парабола.
                    var slipDir = Slip(s).Normalized();
                    double decel = Params.SlidingFriction * Params.Gravity;
                    var a = slipDir * -decel;
                    r.Position = s.Position + s.Velocity * t + a * (0.5 * t * t);
                    r.Velocity = s.Velocity + a * t;
                    var spin = Vec3.Cross(Vec3.UnitZ, slipDir) * (2.5 * decel / Radius * t);
                    r.AngularVelocity = new Vec3(s.AngularVelocity.X + spin.X, s.AngularVelocity.Y + spin.Y,
                        DecaySpin(s.AngularVelocity.Z, t));
                    break;
                }
                case BallMotion.Rolling:
                {
                    var a = s.Velocity.Normalized() * (-Params.RollingFriction * Params.Gravity);
                    r.Position = s.Position + s.Velocity * t + a * (0.5 * t * t);
                    r.Velocity = s.Velocity + a * t;
                    r.AngularVelocity = new Vec3(-r.Velocity.Y / Radius, r.Velocity.X / Radius,
                        DecaySpin(s.AngularVelocity.Z, t));
                    break;
                }
                case BallMotion.Spinning:
                    r.AngularVelocity = new Vec3(0, 0, DecaySpin(s.AngularVelocity.Z, t));
                    break;
                case BallMotion.Airborne:
                    r.Position = s.Position + s.Velocity * t + new Vec3(0, 0, -0.5 * Params.Gravity * t * t);
                    r.Velocity = s.Velocity + new Vec3(0, 0, -Params.Gravity * t);
                    break;
            }
            return r;
        }

        /// <summary>Через сколько секунд шар сам сменит режим: покатится, остановится или приземлится.</summary>
        public double TimeToTransition(in BallState s)
        {
            double g = Params.Gravity;
            switch (s.Motion)
            {
                case BallMotion.Sliding: return 2 * Slip(s).Length / (7 * Params.SlidingFriction * g);
                case BallMotion.Rolling: return s.Velocity.Length / (Params.RollingFriction * g);
                case BallMotion.Spinning: return Math.Abs(s.AngularVelocity.Z) / Params.SpinDeceleration;
                case BallMotion.Airborne:
                {
                    double h = Math.Max(s.Position.Z - Radius, 0), vz = s.Velocity.Z;
                    double root = Math.Sqrt(vz * vz + 2 * g * h);
                    // Устойчивая форма корня: при vz < 0 не вычитаем близкие числа.
                    if (vz > 0) return (vz + root) / g;
                    return root - vz > 0 ? 2 * h / (root - vz) : 0;
                }
                default: return double.PositiveInfinity;
            }
        }

        /// <summary>Смена режима в момент из TimeToTransition. Приземление разбирает симулятор.</summary>
        public void Transition(ref BallState s)
        {
            switch (s.Motion)
            {
                case BallMotion.Sliding:
                    s.AngularVelocity = new Vec3(-s.Velocity.Y / Radius, s.Velocity.X / Radius, s.AngularVelocity.Z);
                    Settle(ref s);
                    break;
                case BallMotion.Rolling:
                    s.Velocity = Vec3.Zero;
                    s.AngularVelocity = new Vec3(0, 0, s.AngularVelocity.Z);
                    s.Motion = s.AngularVelocity.Z != 0 ? BallMotion.Spinning : BallMotion.Stationary;
                    break;
                case BallMotion.Spinning:
                    s.AngularVelocity = Vec3.Zero;
                    s.Motion = BallMotion.Stationary;
                    break;
            }
        }

        /// <summary>Определяет режим по скоростям после удара кием, столкновения, борта или отскока.</summary>
        public void Settle(ref BallState s)
        {
            if (!s.InPlay) return;
            if (s.Position.Z > Radius + Eps || s.Velocity.Z > SettleSpeed)
            {
                s.Motion = BallMotion.Airborne;
                return;
            }
            // Медленный отскок гасит сукно, удар вниз принимает плита.
            s.Position = new Vec3(s.Position.X, s.Position.Y, Radius);
            s.Velocity = s.Velocity.Horizontal;
            if (Slip(s).Length > Eps)
            {
                s.Motion = BallMotion.Sliding;
                return;
            }
            if (s.Velocity.Length > Eps)
            {
                s.AngularVelocity = new Vec3(-s.Velocity.Y / Radius, s.Velocity.X / Radius, s.AngularVelocity.Z);
                s.Motion = BallMotion.Rolling;
                return;
            }
            s.Velocity = Vec3.Zero;
            bool spinning = Math.Abs(s.AngularVelocity.Z) > Eps;
            s.AngularVelocity = spinning ? new Vec3(0, 0, s.AngularVelocity.Z) : Vec3.Zero;
            s.Motion = spinning ? BallMotion.Spinning : BallMotion.Stationary;
        }

        private double DecaySpin(double w, double t)
        {
            double left = Math.Abs(w) - Params.SpinDeceleration * t;
            return left <= 0 ? 0 : (w > 0 ? left : -left);
        }
    }
}
