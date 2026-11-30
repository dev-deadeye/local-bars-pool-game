namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Корпус стола, м: от носа борта считаются ширина резины и рельса, от сукна — плита и высота.
    /// </summary>
    public sealed class TableFrame
    {
        /// <summary>Резина борта: от носа до планки, где начинается дерево.</summary>
        public double CushionWidth { get; }
        /// <summary>От носа борта до внешнего края рельса.</summary>
        public double RailWidth { get; }
        public double SlateThickness { get; }
        /// <summary>Высота сукна над полом.</summary>
        public double BedHeight { get; }

        public TableFrame(double cushionWidth, double railWidth, double slateThickness, double bedHeight)
        {
            CushionWidth = cushionWidth;
            RailWidth = railWidth;
            SlateThickness = slateThickness;
            BedHeight = bedHeight;
        }
    }
}
