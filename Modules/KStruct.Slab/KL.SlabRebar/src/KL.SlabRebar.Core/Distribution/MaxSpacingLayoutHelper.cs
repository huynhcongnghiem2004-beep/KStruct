using System;

namespace KL.SlabRebar.Core.Distribution
{
    /// <summary>
    /// Guards Revit's RebarShapeDrivenAccessor.SetLayoutAsMaximumSpacing against
    /// floating-point overshoot at exact multiples (e.g. 4000 / 200) and
    /// shortens/nudges array length strictly within tolerance so the realized
    /// bar count matches the planned subgroup count.
    /// </summary>
    public static class MaxSpacingLayoutHelper
    {
        public static double NormalizeArrayLength(
            double arrayLength,
            double maxSpacing,
            int expectedBarCount,
            double tolerance)
        {
            if (expectedBarCount < 2 || arrayLength <= 0 || maxSpacing <= 0)
                return arrayLength;

            int intervals = expectedBarCount - 1;
            double tol = Math.Max(0, tolerance);
            double maxAllowed = intervals * maxSpacing;

            if (arrayLength >= maxAllowed - 1e-12 && arrayLength <= maxAllowed + tol)
                return maxAllowed * (1.0 - 1e-11);

            if (intervals > 1)
            {
                double minBase = (intervals - 1) * maxSpacing;
                double minRequired = minBase * (1.0 + 1e-11);
                if (arrayLength <= minRequired && arrayLength >= minBase - tol)
                    return minRequired;
            }

            return arrayLength;
        }

        /// <summary>
        /// Mirrors Revit's ceil(L / S) + 1 rule when includeFirstBar=true and includeLastBar=true.
        /// </summary>
        public static int PredictMaxSpacingBarCount(double arrayLength, double maxSpacing)
        {
            if (arrayLength <= 0 || maxSpacing <= 0)
                return 1;

            return (int)Math.Ceiling(arrayLength / maxSpacing) + 1;
        }
    }
}
