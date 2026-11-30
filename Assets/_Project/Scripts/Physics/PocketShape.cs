namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Форма лузы в плане, на высоте носа борта.
    /// </summary>
    public sealed class PocketShape
    {
        /// <summary>
        /// Створ, м: расстояние между точками, где нос борта поворачивает в лузу (так меряет WPA).
        /// У пирамиды губки параллельны, и это же расстояние между губками (ФБСР).
        /// </summary>
        public double Mouth { get; }

        /// <summary>Угол подрезки резины между носом борта и губкой, градусы. 180° — губка продолжает борт.</summary>
        public double CutAngleDeg { get; }

        /// <summary>Радиус закругления резины на входе в лузу, м.</summary>
        public double JawRadius { get; }

        /// <summary>
        /// Полка, м: от линии створа до среза плиты. Срез идёт поперёк оси лузы,
        /// шар падает, когда его центр за ним.
        /// </summary>
        public double Shelf { get; }

        public PocketShape(double mouth, double cutAngleDeg, double jawRadius, double shelf)
        {
            Mouth = mouth;
            CutAngleDeg = cutAngleDeg;
            JawRadius = jawRadius;
            Shelf = shelf;
        }
    }
}
