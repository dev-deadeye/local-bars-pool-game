using System;
using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Нормативные размеры стола и шаров. Все длины в метрах, масса в килограммах.
    /// Игровое поле считается между носами упругих бортов.
    /// </summary>
    public sealed class TableSpec
    {
        public string Id { get; }
        public double PlayLength { get; }
        public double PlayWidth { get; }
        public double BallDiameter { get; }
        public double BallMass { get; }
        /// <summary>Высота носа борта над сукном.</summary>
        public double NoseHeight { get; }
        public PocketShape CornerPocket { get; }
        public PocketShape SidePocket { get; }
        /// <summary>Борт, рельс и плита: нужны модели стола, физике хватает носа борта.</summary>
        public TableFrame Frame { get; }

        public double BallRadius => BallDiameter * 0.5;
        /// <summary>Верх резины у планки: плоскость резины наклонена к полю на 7° (ФБСР).</summary>
        public double CushionTop => NoseHeight + Frame.CushionWidth * Math.Tan(7 * Math.PI / 180);
        /// <summary>Верх деревянного рельса, чуть выше резины.</summary>
        public double RailTop => CushionTop + 0.003;

        public TableSpec(string id, double playLength, double playWidth, double ballDiameter, double ballMass,
            double noseHeight, PocketShape cornerPocket, PocketShape sidePocket, TableFrame frame)
        {
            Frame = frame ?? throw new ArgumentNullException(nameof(frame));
            Id = id;
            PlayLength = playLength;
            PlayWidth = playWidth;
            BallDiameter = ballDiameter;
            BallMass = ballMass;
            NoseHeight = noseHeight;
            CornerPocket = cornerPocket ?? throw new ArgumentNullException(nameof(cornerPocket));
            SidePocket = sidePocket ?? throw new ArgumentNullException(nameof(sidePocket));
        }

        private const double Inch = 0.0254;
        private const double Ounce = 0.028349523125;

        // Статические поля инициализируются по порядку текста: формы луз должны идти раньше столов.

        // ФБСР, приложение №2: створ 72–73 / 82–83 мм, закругление резины R1 = 5 мм / R2 = 11 ± 1 мм,
        // коридор 5–6 мм в угловой лузе и 0 в средней. Угловые губки параллельны диагонали стола
        // (она же ось лузы), срез плиты — поперёк оси через 5–6 мм от створа, у средней лузы — по линии борта
        // («Бильярд от А до Я», гл. 12: линии B, C, D, E).
        private static readonly PocketShape PyramidCorner = new PocketShape(0.0725, 135, 0.005, 0.0055);
        private static readonly PocketShape PyramidSide = new PocketShape(0.0825, 90, 0.011, 0);
        // Любительские (барные) лузы: створ ~76 / 86 мм. По billiard.ru шире 74 мм шар без винта уже заходит «по борту».
        private static readonly PocketShape PyramidCornerAmateur = new PocketShape(0.076, 135, 0.005, 0.0055);
        private static readonly PocketShape PyramidSideAmateur = new PocketShape(0.086, 90, 0.011, 0);

        // WPA: створ 4½–4⅝" / 5–5⅛", подрезка резины 142° / 104°, полка 1–2¼" / 0–⅜".
        // Остроту губки WPA не нормирует, скругляем на 3 мм, чтобы нормаль касания была определена.
        private static readonly PocketShape PoolCorner = new PocketShape(4.5625 * Inch, 142, 0.003, 1.625 * Inch);
        private static readonly PocketShape PoolSide = new PocketShape(5.0625 * Inch, 104, 0.003, 0.1875 * Inch);

        // ФБСР: габариты 12 футов 3840×2060 при поле 3550×1775 — от носа до края 145 мм; плита от 44 мм, высота 800–820 мм.
        private static readonly TableFrame PyramidFrame = new TableFrame(0.050, 0.145, 0.044, 0.810);
        // WPA: борт 1⅞–2", рельс с бортом 4–7½", плита от 1", высота 29¼–31".
        private static readonly TableFrame PoolFrame = new TableFrame(2 * Inch, 6 * Inch, 1 * Inch, 30 * Inch);

        // ФБСР, приложение №1 — игровое поле; шар 68–68,5 мм ~285 г; нос борта 42 мм над плитой.
        public static readonly TableSpec Pyramid12Ft = Pyramid("pyramid-12ft", 3.550, 1.775);
        public static readonly TableSpec Pyramid10Ft = Pyramid("pyramid-10ft", 2.950, 1.470);
        public static readonly TableSpec Pyramid9Ft = Pyramid("pyramid-9ft", 2.540, 1.270);
        public static readonly TableSpec Pyramid8Ft = Pyramid("pyramid-8ft", 2.240, 1.120);

        /// <summary>Те же столы с любительскими (более широкими) лузами: id с суффиксом AmateurSuffix.</summary>
        public const string AmateurSuffix = "-amateur";
        public static readonly TableSpec Pyramid12FtAmateur = Pyramid("pyramid-12ft" + AmateurSuffix, 3.550, 1.775, true);
        public static readonly TableSpec Pyramid10FtAmateur = Pyramid("pyramid-10ft" + AmateurSuffix, 2.950, 1.470, true);
        public static readonly TableSpec Pyramid9FtAmateur = Pyramid("pyramid-9ft" + AmateurSuffix, 2.540, 1.270, true);
        public static readonly TableSpec Pyramid8FtAmateur = Pyramid("pyramid-8ft" + AmateurSuffix, 2.240, 1.120, true);

        // WPA: поле 100×50" и 92×46", шар 2¼" 5½–6 oz, нос борта 63,5 % диаметра шара.
        // 7 футов WPA не нормирует: барный стол 78×39" по BCA.
        public static readonly TableSpec Pool9Ft = Pool("pool-9ft", 100 * Inch, 50 * Inch);
        public static readonly TableSpec Pool8Ft = Pool("pool-8ft", 92 * Inch, 46 * Inch);
        public static readonly TableSpec Pool7Ft = Pool("pool-7ft", 78 * Inch, 39 * Inch);

        public static readonly IReadOnlyList<TableSpec> All = new[]
            { Pyramid12Ft, Pyramid10Ft, Pyramid9Ft, Pyramid8Ft, Pool9Ft, Pool8Ft, Pool7Ft,
              Pyramid12FtAmateur, Pyramid10FtAmateur, Pyramid9FtAmateur, Pyramid8FtAmateur };

        public static TableSpec Find(string id)
        {
            foreach (var spec in All)
                if (spec.Id == id) return spec;
            throw new ArgumentException($"Нет стола {id}.", nameof(id));
        }

        private static TableSpec Pyramid(string id, double length, double width, bool amateur = false) =>
            new TableSpec(id, length, width, 0.068, 0.285, 0.042, amateur ? PyramidCornerAmateur : PyramidCorner,
                amateur ? PyramidSideAmateur : PyramidSide, PyramidFrame);

        private static TableSpec Pool(string id, double length, double width) =>
            new TableSpec(id, length, width, 2.25 * Inch, 5.75 * Ounce, 0.635 * 2.25 * Inch, PoolCorner, PoolSide, PoolFrame);
    }
}
