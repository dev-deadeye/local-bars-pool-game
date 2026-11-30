using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Удар кием по битку.
    /// </summary>
    public readonly struct ShotParams
    {
        /// <summary>Направление кия в плоскости стола, рад. 0 — вдоль +X, π/2 — вдоль +Y.</summary>
        public readonly double Heading;
        /// <summary>Наклон кия, рад: 0 — кий горизонтален, больше — турняк выше.</summary>
        public readonly double Elevation;
        /// <summary>Точка контакта на битке правее центра, в радиусах шара (вид вдоль кия).</summary>
        public readonly double SideOffset;
        /// <summary>Точка контакта выше центра, в радиусах: больше нуля — накат, меньше — оттяжка.</summary>
        public readonly double HeightOffset;
        /// <summary>Скорость кия в момент удара, м/с.</summary>
        public readonly double Speed;

        /// <summary>Мостик: расстояние от битка до руки, вокруг которой поворачивается кий при боковом винте, м.</summary>
        public const double Bridge = 0.3;

        /// <summary>
        /// Направление кия, когда боковой винт берут поворотом кия вокруг мостика (back-hand english), а не сдвигом.
        /// Мостик стоит на линии прицела aimHeading, наклейка уходит вбок на side радиусов. Поворот почти гасит снос битка
        /// (у кия с точкой разворота около мостика — полностью), поэтому с винтом биток идёт почти по линии прицела.
        /// </summary>
        public static double PivotHeading(double aimHeading, double side, double ballRadius) =>
            aimHeading - Math.Asin(side * ballRadius / Bridge);

        public ShotParams(double heading, double elevation, double sideOffset, double heightOffset, double speed)
        {
            Heading = heading;
            Elevation = elevation;
            SideOffset = sideOffset;
            HeightOffset = heightOffset;
            Speed = speed;
        }
    }
}
