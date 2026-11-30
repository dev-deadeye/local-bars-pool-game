using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Мгновенные взаимодействия: удар кием, шар–шар, борт, отскок от плиты.
    /// </summary>
    internal static class Impacts
    {
        /// <summary>
        /// Минимальная скорость расхождения после контакта, м/с. Без неё касание с нулевой скоростью
        /// сближения повторялось бы бесконечно.
        /// </summary>
        public const double MinSeparation = 1e-3;

        // Трение шар–шар от скорости проскальзывания, μ = A + B·exp(−C·v): Alciatore, TP A.14.
        private const double ThrowA = 9.951e-3, ThrowB = 0.108, ThrowC = 1.088;

        // Удар о борт интегрируется по нормальному импульсу: столько шагов на фазу сжатия.
        private const int CushionSteps = 300;
        private const int CushionStepLimit = 100000;

        /// <summary>
        /// Удар кием. Импульс идёт вдоль кия через точку контакта (наклейка не проскальзывает),
        /// плюс боковой импульс сноса от массы конца кия (Alciatore, TP A.31).
        /// Если трения наклейки не хватает для такого смещения, это кикс: удар по нормали, без винта.
        /// </summary>
        /// <returns>true, если кикс.</returns>
        public static bool CueStrike(ref BallState s, in ShotParams shot, CueSpec cue, BallModel b)
        {
            double R = b.Radius, m = b.Mass;
            double ch = Math.Cos(shot.Heading), sh = Math.Sin(shot.Heading);
            double ce = Math.Cos(shot.Elevation), se = Math.Sin(shot.Elevation);
            var d = new Vec3(ce * ch, ce * sh, -se);
            var right = new Vec3(sh, -ch, 0);
            var up = Vec3.Cross(right, d);
            double side = shot.SideOffset * R, height = shot.HeightOffset * R;
            double depth = Math.Sqrt(R * R - side * side - height * height);
            var r = right * side + up * height - d * depth;

            Vec3 impulse;
            bool miscue = Math.Sqrt(side * side + height * height) > cue.TipFriction * depth;
            if (miscue)
            {
                double approach = shot.Speed * depth / R;
                double j = (1 + cue.TipRestitution) * approach / (1 / cue.Mass + 1 / m);
                impulse = r * (-j / R);
            }
            else
            {
                var arm = Vec3.Cross(r, d);
                double j = (1 + cue.TipRestitution) * shot.Speed / (1 / cue.Mass + 1 / m + arm.LengthSquared / b.Inertia);
                double x = shot.SideOffset;
                double squirt = 2.5 * x * Math.Sqrt(1 - x * x) / (1 + m / cue.EndMass + 2.5 * (1 - x * x));
                impulse = (d - right * squirt) * j;
            }
            s.Velocity += impulse / m;
            s.AngularVelocity += Vec3.Cross(r, impulse) / b.Inertia;
            return miscue;
        }

        /// <summary>
        /// Удар шар–шар: нормальный импульс с восстановлением и трение в точке касания,
        /// ограниченное прекращением проскальзывания. Трение даёт throw.
        /// </summary>
        /// <returns>Скорость сближения по нормали, м/с.</returns>
        public static double BallBall(ref BallState a, ref BallState b, BallModel model)
        {
            double R = model.Radius, mass = model.Mass;
            var n = (b.Position - a.Position).Normalized();
            double approach = Vec3.Dot(a.Velocity - b.Velocity, n);
            double separation = Math.Max(model.Params.BallRestitution * Math.Max(approach, 0), MinSeparation);
            double jn = 0.5 * mass * (approach + separation);
            if (jn <= 0) return 0;

            var impulse = n * jn;
            var g = a.Velocity - b.Velocity + Vec3.Cross(a.AngularVelocity + b.AngularVelocity, n) * R;
            var slip = g - n * Vec3.Dot(g, n);
            double slipSpeed = slip.Length;
            if (slipSpeed > 1e-12)
            {
                double jt = Math.Min(BallFriction(slipSpeed) * jn, mass * slipSpeed / 7);
                impulse += slip * (jt / slipSpeed);
            }
            a.Velocity -= impulse / mass;
            b.Velocity += impulse / mass;
            var spin = Vec3.Cross(n, impulse) * (-R / model.Inertia);
            a.AngularVelocity += spin;
            b.AngularVelocity += spin;
            return Math.Max(approach, 0);
        }

        /// <summary>Трение шар–шар при скорости проскальзывания slip, м/с.</summary>
        public static double BallFriction(double slip) => ThrowA + ThrowB * Math.Exp(-ThrowC * slip);

        /// <summary>
        /// Удар о нос борта по схеме Mathavan et al. 2010: интегрирование по нормальному импульсу
        /// с проскальзыванием в двух точках (нос борта и сукно) и энергетическим восстановлением Стронга.
        /// Нос выше центра шара, поэтому борт прижимает шар к плите, и трение о сукно меняет вращение.
        /// </summary>
        /// <param name="normal">Горизонтальная нормаль от борта к центру шара.</param>
        /// <returns>Скорость сближения по нормали, м/с.</returns>
        public static double Cushion(ref BallState s, Vec3 normal, double noseHeight, BallModel model, double restitution)
        {
            double R = model.Radius, mass = model.Mass, inertia = model.Inertia;
            var p = model.Params;
            double above = noseHeight - s.Position.Z;
            double reach = Math.Sqrt(Math.Max(R * R - above * above, 0));
            var toContact = normal * -reach + new Vec3(0, 0, above);
            var n = toContact * (-1 / R);
            var toCloth = new Vec3(0, 0, -R);
            bool onCloth = s.Motion != BallMotion.Airborne;

            var v = s.Velocity;
            var w = s.AngularVelocity;
            double approach = -Vec3.Dot(v, n);
            if (approach > 0)
            {
                double dp = mass * approach / CushionSteps;
                double e2 = restitution * restitution;
                double stored = 0, released = 0;
                bool restoring = false;
                for (int step = 0; step < CushionStepLimit; step++)
                {
                    double vn = -Vec3.Dot(v, n);
                    if (!restoring && vn <= 0) restoring = true;
                    if (restoring && released >= e2 * stored) break;

                    var contactVelocity = v + Vec3.Cross(w, toContact);
                    var slip = contactVelocity - n * Vec3.Dot(contactVelocity, n);
                    var friction = Friction(slip, p.CushionFriction * dp, mass);
                    var jCushion = n * dp + friction;
                    var dv = jCushion / mass;
                    var dw = Vec3.Cross(toContact, friction) / inertia;

                    if (onCloth && v.Z + dv.Z < 0)
                    {
                        // Плита не даёт шару уйти вниз и тормозит точку касания с сукном.
                        double pCloth = -(v.Z + dv.Z) * mass;
                        var clothVelocity = v + Vec3.Cross(w, toCloth);
                        var clothFriction = Friction(clothVelocity.Horizontal, p.SlidingFriction * pCloth, mass);
                        dv += (new Vec3(0, 0, pCloth) + clothFriction) / mass;
                        dw += Vec3.Cross(toCloth, clothFriction) / inertia;
                    }

                    v += dv;
                    w += dw;
                    double work = 0.5 * (vn - Vec3.Dot(v, n)) * dp;
                    if (restoring) released -= work;
                    else stored += work;
                }
            }

            double away = Vec3.Dot(v, n);
            if (away < MinSeparation) v += n * (MinSeparation - away);
            s.Velocity = v;
            s.AngularVelocity = w;
            return Math.Max(approach, 0);
        }

        /// <summary>
        /// Падение шара на плиту: восстановление по вертикали и трение о сукно.
        /// </summary>
        /// <returns>Скорость падения, м/с.</returns>
        public static double TableBounce(ref BallState s, BallModel model) =>
            TableBounce(ref s, model, model.Params.TableRestitution);

        public static double TableBounce(ref BallState s, BallModel model, double restitution)
        {
            double vz = s.Velocity.Z;
            if (vz >= 0) return 0;
            double jn = -(1 + restitution) * model.Mass * vz;
            var friction = Friction(model.Slip(s), model.Params.SlidingFriction * jn, model.Mass);
            s.Velocity += (new Vec3(0, 0, jn) + friction) / model.Mass;
            s.AngularVelocity += Vec3.Cross(new Vec3(0, 0, -model.Radius), friction) / model.Inertia;
            return -vz;
        }

        // Импульс трения против проскальзывания: не больше limit и не больше того, что остановит
        // проскальзывание точки на поверхности шара (для шара это 2/7 массы на скорость).
        private static Vec3 Friction(Vec3 slip, double limit, double mass)
        {
            double speed = slip.Length;
            if (speed <= 1e-12) return Vec3.Zero;
            return slip * (-Math.Min(limit, 2.0 / 7.0 * mass * speed) / speed);
        }
    }
}
