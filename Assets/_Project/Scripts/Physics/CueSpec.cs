using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Физические свойства кия.
    /// </summary>
    public sealed class CueSpec
    {
        public double Mass { get; }
        /// <summary>
        /// Эффективная масса конца кия, кг. Чем она меньше, тем меньше снос битка (squirt) при боковом винте.
        /// </summary>
        public double EndMass { get; }
        public double TipRestitution { get; }
        /// <summary>Трение наклейки с мелом. Если для выбранной точки удара его не хватает, будет кикс.</summary>
        public double TipFriction { get; }

        public CueSpec(double mass, double endMass, double tipRestitution = 0.75, double tipFriction = 0.6)
        {
            if (!(mass > 0) || !(endMass > 0))
                throw new ArgumentOutOfRangeException(nameof(mass), "Масса кия должна быть положительной.");
            Mass = mass;
            EndMass = endMass;
            TipRestitution = tipRestitution;
            TipFriction = tipFriction;
        }

        /// <summary>19 унций, обычный клееный шафт.</summary>
        public static readonly CueSpec Pool = new CueSpec(0.54, 0.010);

        /// <summary>Кий для пирамиды тяжелее, шафт толще.</summary>
        public static readonly CueSpec Pyramid = new CueSpec(0.70, 0.015);
    }
}
