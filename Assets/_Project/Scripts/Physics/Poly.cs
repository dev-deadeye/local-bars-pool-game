using System;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Корни многочленов на отрезке. Отрезок делится критическими точками (корнями производной, рекурсивно)
    /// на участки монотонности, на каждом корень уточняется методом Ньютона с запасным делением пополам.
    /// В отличие от формул Феррари, корни не теряются из-за округлений, и метод один для любой степени.
    /// </summary>
    internal static class Poly
    {
        public const int MaxDegree = 8;
        private const double Tolerance = 1e-13;

        /// <summary>Значение c[0] + c[1]·x + … + c[n]·xⁿ.</summary>
        public static double Eval(ReadOnlySpan<double> c, int n, double x)
        {
            double r = c[n];
            for (int i = n - 1; i >= 0; i--) r = r * x + c[i];
            return r;
        }

        /// <summary>
        /// Моменты на [t0, t1], где многочлен переходит из плюса в ноль или минус, по возрастанию.
        /// Для расстояния между телами это моменты касания при сближении.
        /// </summary>
        public static int DownCrossings(ReadOnlySpan<double> c, int n, double t0, double t1, Span<double> result)
        {
            n = Degree(c, n);
            if (n == 0 || !(t1 > t0)) return 0;
            Span<double> points = stackalloc double[MaxDegree + 1];
            int m = Split(c, n, t0, t1, points);
            int count = 0;
            double fLo = Eval(c, n, points[0]);
            for (int i = 1; i < m; i++)
            {
                double fHi = Eval(c, n, points[i]);
                if (fLo > 0 && fHi <= 0) result[count++] = Root(c, n, points[i - 1], points[i]);
                fLo = fHi;
            }
            return count;
        }

        /// <summary>Произведение многочленов, возвращает степень результата.</summary>
        public static int Multiply(ReadOnlySpan<double> a, int na, ReadOnlySpan<double> b, int nb, Span<double> result)
        {
            for (int k = 0; k <= na + nb; k++) result[k] = 0;
            for (int i = 0; i <= na; i++)
                for (int j = 0; j <= nb; j++)
                    result[i + j] += a[i] * b[j];
            return na + nb;
        }

        private static int Degree(ReadOnlySpan<double> c, int n)
        {
            while (n > 0 && c[n] == 0) n--;
            return n;
        }

        // Делит [t0, t1] критическими точками, возвращает число точек вместе с концами.
        private static int Split(ReadOnlySpan<double> c, int n, double t0, double t1, Span<double> points)
        {
            int m = 0;
            points[m++] = t0;
            if (n >= 2)
            {
                Span<double> derivative = stackalloc double[MaxDegree];
                for (int i = 1; i <= n; i++) derivative[i - 1] = c[i] * i;
                Span<double> critical = stackalloc double[MaxDegree];
                int k = AllRoots(derivative, n - 1, t0, t1, critical);
                for (int i = 0; i < k; i++)
                    if (critical[i] > points[m - 1] && critical[i] < t1) points[m++] = critical[i];
            }
            points[m++] = t1;
            return m;
        }

        private static int AllRoots(ReadOnlySpan<double> c, int n, double t0, double t1, Span<double> result)
        {
            n = Degree(c, n);
            if (n == 0) return 0;
            if (n == 1)
            {
                double x = -c[0] / c[1];
                if (!(x >= t0 && x <= t1)) return 0;
                result[0] = x;
                return 1;
            }
            if (n == 2) return QuadraticRoots(c[2], c[1], c[0], t0, t1, result);

            Span<double> points = stackalloc double[MaxDegree + 1];
            int m = Split(c, n, t0, t1, points);
            int count = 0;
            double fLo = Eval(c, n, points[0]);
            for (int i = 1; i < m; i++)
            {
                double fHi = Eval(c, n, points[i]);
                if ((fLo > 0 && fHi <= 0) || (fLo < 0 && fHi >= 0) || (fLo == 0 && i == 1))
                    result[count++] = Root(c, n, points[i - 1], points[i]);
                fLo = fHi;
            }
            return count;
        }

        private static int QuadraticRoots(double a, double b, double c, double t0, double t1, Span<double> result)
        {
            double disc = b * b - 4 * a * c;
            if (disc < 0) return 0;
            // Устойчивая форма: q и c / q не вычитают близкие числа.
            double q = -0.5 * (b + (b >= 0 ? Math.Sqrt(disc) : -Math.Sqrt(disc)));
            double x1 = q / a, x2 = q != 0 ? c / q : x1;
            if (x1 > x2) (x1, x2) = (x2, x1);
            int count = 0;
            if (x1 >= t0 && x1 <= t1) result[count++] = x1;
            if (x2 >= t0 && x2 <= t1 && x2 != x1) result[count++] = x2;
            return count;
        }

        // Корень на отрезке, где знаки на концах разные (или ноль на конце). Ньютон с откатом к делению пополам.
        private static double Root(ReadOnlySpan<double> c, int n, double lo, double hi)
        {
            double fLo = Eval(c, n, lo);
            if (fLo == 0) return lo;
            double fHi = Eval(c, n, hi);
            if (fHi == 0) return hi;
            double neg = fLo < 0 ? lo : hi, pos = fLo < 0 ? hi : lo;
            double x = 0.5 * (lo + hi), step = Math.Abs(hi - lo), lastStep = step;
            Derivative(c, n, x, out double f, out double df);
            for (int iter = 0; iter < 100; iter++)
            {
                bool outside = ((x - pos) * df - f) * ((x - neg) * df - f) > 0;
                if (outside || Math.Abs(2 * f) > Math.Abs(lastStep * df))
                {
                    lastStep = step;
                    step = 0.5 * (pos - neg);
                    x = neg + step;
                }
                else
                {
                    lastStep = step;
                    step = f / df;
                    x -= step;
                }
                if (Math.Abs(step) < Tolerance) break;
                Derivative(c, n, x, out f, out df);
                if (f < 0) neg = x;
                else pos = x;
            }
            return x;
        }

        private static void Derivative(ReadOnlySpan<double> c, int n, double x, out double f, out double df)
        {
            f = c[n];
            df = 0;
            for (int i = n - 1; i >= 0; i--)
            {
                df = df * x + f;
                f = f * x + c[i];
            }
        }
    }
}
