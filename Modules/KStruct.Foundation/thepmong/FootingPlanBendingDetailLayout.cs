using System;

namespace SDK_HD.KStruct.NativeDocumentation
{
    /// <summary>
    /// Pure geometry helper for placing Revit 2024 RebarBendingDetail elements inside a footing plan view
    /// without overlapping the center or colliding between X and Y principal bar sets.
    /// </summary>
    internal static class FootingPlanBendingDetailLayout
    {
        internal struct Placement
        {
            public double LocalOffsetX;
            public double LocalOffsetY;
            public double RotationRad;
        }

        internal static double NormalizeAngleRad(double angleRad)
        {
            if (double.IsNaN(angleRad) || double.IsInfinity(angleRad)) return 0.0;
            const double twoPi = 2.0 * Math.PI;
            double wrapped = angleRad % twoPi;
            if (wrapped <= -Math.PI) wrapped += twoPi;
            else if (wrapped > Math.PI) wrapped -= twoPi;
            return wrapped;
        }

        /// <summary>
        /// Computes local (offsetX, offsetY) relative to the footing center (in same units as spanX/spanY)
        /// and rotation in radians for a bar group running along local X or local Y.
        /// </summary>
        internal static Placement Compute(
            bool alongX,
            int indexInDirection,
            int countInDirection,
            double spanX,
            double spanY,
            double hostPlanAngleRad)
        {
            if (spanX <= 0 || double.IsNaN(spanX) || double.IsInfinity(spanX))
                throw new ArgumentOutOfRangeException(nameof(spanX));
            if (spanY <= 0 || double.IsNaN(spanY) || double.IsInfinity(spanY))
                throw new ArgumentOutOfRangeException(nameof(spanY));
            if (countInDirection < 1) countInDirection = 1;
            if (indexInDirection < 0) indexInDirection = 0;
            if (indexInDirection >= countInDirection) indexInDirection = countInDirection - 1;

            double offsetX = 0.0;
            double offsetY = 0.0;

            if (alongX)
            {
                // Bars along X are centered in X and offset along Y away from the footing center.
                if (countInDirection == 1)
                    offsetY = -spanY * 0.16;
                else
                {
                    double band = spanY * 0.44;
                    double t = (double)indexInDirection / (countInDirection - 1);
                    offsetY = -band * 0.5 + t * band;
                }
            }
            else
            {
                // Bars along Y are centered in Y and offset along X away from the footing center.
                if (countInDirection == 1)
                    offsetX = spanX * 0.16;
                else
                {
                    double band = spanX * 0.44;
                    double t = (double)indexInDirection / (countInDirection - 1);
                    offsetX = -band * 0.5 + t * band;
                }
            }

            double rotation = alongX
                ? NormalizeAngleRad(hostPlanAngleRad)
                : NormalizeAngleRad(hostPlanAngleRad + Math.PI * 0.5);

            return new Placement
            {
                LocalOffsetX = offsetX,
                LocalOffsetY = offsetY,
                RotationRad = rotation
            };
        }
    }
}
