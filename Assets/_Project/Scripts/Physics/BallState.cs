namespace LocalBarsPool.Physics
{
    public enum BallMotion : byte
    {
        Stationary,
        /// <summary>Крутится на месте вокруг вертикали.</summary>
        Spinning,
        Rolling,
        Sliding,
        Airborne,
        Pocketed,
        OffTable,
    }

    /// <summary>
    /// Кинематика шара. Шар на сукне: центр на высоте радиуса.
    /// </summary>
    public struct BallState
    {
        public Vec3 Position;
        public Vec3 Velocity;
        public Vec3 AngularVelocity;
        public BallMotion Motion;

        /// <summary>Шар ещё на столе: не в лузе и не вылетел.</summary>
        public bool InPlay => Motion < BallMotion.Pocketed;

        /// <summary>Центр шара движется.</summary>
        public bool Translating =>
            Motion == BallMotion.Rolling || Motion == BallMotion.Sliding || Motion == BallMotion.Airborne;

        public static BallState AtRest(double x, double y, double radius) =>
            new BallState { Position = new Vec3(x, y, radius), Motion = BallMotion.Stationary };
    }
}
