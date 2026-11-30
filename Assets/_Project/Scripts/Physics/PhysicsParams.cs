using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Коэффициенты трения и упругости: сукно, резина бортов, шары.
    /// </summary>
    public sealed class PhysicsParams
    {
        public double Gravity { get; }
        /// <summary>Трение скольжения шара по сукну.</summary>
        public double SlidingFriction { get; }
        /// <summary>Сопротивление качению.</summary>
        public double RollingFriction { get; }
        /// <summary>Затухание вращения вокруг вертикали (боковой винт), рад/с².</summary>
        public double SpinDeceleration { get; }
        /// <summary>Коэффициент восстановления при ударе шар–шар.</summary>
        public double BallRestitution { get; }
        /// <summary>Энергетический коэффициент восстановления борта (по Стронгу).</summary>
        public double CushionRestitution { get; }
        /// <summary>
        /// Энергетический коэффициент восстановления губок луз. Резина на закруглении губки сминается сильнее,
        /// чем на прямом борту, и гасит удар.
        /// </summary>
        public double JawRestitution { get; }
        /// <summary>Трение шара о нос борта.</summary>
        public double CushionFriction { get; }
        /// <summary>Коэффициент восстановления при падении шара на плиту.</summary>
        public double TableRestitution { get; }

        public PhysicsParams(double slidingFriction = 0.2, double rollingFriction = 0.01,
            double spinDeceleration = 10.9, double ballRestitution = 0.95, double cushionRestitution = 0.85,
            double cushionFriction = 0.2, double tableRestitution = 0.5, double gravity = 9.81, double jawRestitution = -1)
        {
            if (!(slidingFriction > 0) || !(rollingFriction > 0) || !(spinDeceleration > 0) || !(gravity > 0))
                throw new ArgumentOutOfRangeException(nameof(slidingFriction), "Трение и тяжесть должны быть положительными.");
            SlidingFriction = slidingFriction;
            RollingFriction = rollingFriction;
            SpinDeceleration = spinDeceleration;
            BallRestitution = ballRestitution;
            CushionRestitution = cushionRestitution;
            JawRestitution = jawRestitution >= 0 ? jawRestitution : cushionRestitution;
            CushionFriction = cushionFriction;
            TableRestitution = tableRestitution;
            Gravity = gravity;
        }

        /// <summary>Типичные значения для пула (Alciatore; Mathavan 2010).</summary>
        public static readonly PhysicsParams Pool = new PhysicsParams();

        /// <summary>
        /// Пирамида: шары тяжелее и катятся медленнее. Резина по ГОСТ 27110 возвращает 55 ± 2 % энергии,
        /// это коэффициент восстановления √0,55 ≈ 0,74.
        /// </summary>
        public static readonly PhysicsParams Pyramid =
            new PhysicsParams(rollingFriction: 0.012, spinDeceleration: 10.0, cushionRestitution: 0.74);
    }
}
