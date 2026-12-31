using System;

namespace ColumnRebarPro.V3
{
    internal static class V3TagValidationPolicy
    {
        internal const double PaperToleranceMm = 0.1;
        internal static bool Near(double a, double b, double tolerance)
        {
            return !double.IsNaN(a) && !double.IsInfinity(a) &&
                !double.IsNaN(b) && !double.IsInfinity(b) &&
                tolerance > 0 && !double.IsInfinity(tolerance) &&
                Math.Abs(a - b) <= tolerance;
        }
        internal static bool RightAngle(double au, double av, double eu, double ev,
            double hu, double hv, double tolerance)
        {
            return Near(au, eu, tolerance) && Near(ev, hv, tolerance) &&
                Math.Abs(ev - av) > tolerance && Math.Abs(hu - eu) > tolerance;
        }
    }
}
